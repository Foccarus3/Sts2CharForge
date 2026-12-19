# V0.3.242 — 触发时机出口的多条执行线全部生效；说明「消耗卡牌」链与升级后旧图的区别

## 用户报告

> 为什么这样串联的后接的效果无论是什么都会变成抽一张牌，并且当前一个效果为消耗卡牌时，
> 若本身卡牌自带消耗，即使没有消耗其他卡牌，也会触发第二个效果，怀疑可能是只检测行为，未检测对象

附件：`DebtorMod (3).json`。

## 查到的两件事

### 1. 生成器 bug：触发时机出口只认第一条线

`DebtorMod (3).json` 的「锻造卡 4」（`SevenCard14`，自带 `Exhausts = true`）升级后的旧图里：

```text
触发时机：这张牌被消耗时
  ├─ 效果：抽 1 张牌
  └─ 效果：从弃牌堆拿 1 张牌
```

两条线都从触发时机同一个出口编号 `FromPort=0` 发出。`ForgeGraphGen` 以前在
`triggerOut = g.Outgoing(plan.Trigger.Id, 0).FirstOrDefault()` 只取第一条：
所以生成代码只有「抽 1 张牌」，第二条「从弃牌堆拿 1 张」被静默丢掉。
在触发时机出口再接任何新效果时，只要旧的「抽牌」线还在第一位，新效果同样不会被生成——
看起来就是「后面接什么都会变成抽一张牌」。

**V0.3.242 改法**：触发时机出口的所有执行线按顺序全部走（和普通效果节点一致）——
`foreach (var triggerOut in g.Outgoing(...)) EmitChain(...)`。
升级后的旧图现在会生成「抽 1 张牌」+「从弃牌堆拿 1 张牌」；再接的效果也会依次执行。

### 2. 升级后的旧图还在；截图改的是未升级图

存档里同时有：

- `ForgeGraph`（未升级）：`CardPlayed → 消耗诅咒 6 张 → 获得最大生命 8`（截图）
- `UpgradedForgeGraph`（升级后）：旧的两条独立链
  - `CardPlayed → 消耗诅咒 6 张`（没有接到 GainMaxHp）
  - `CardExhausted（这张牌被消耗时）→ 抽 1 张 + 从弃牌堆拿 1 张`

卡牌本身 `Exhausts=true`。升级后的卡走 `ForgeGraphOnPlayUpgraded`，打完牌后自己因为
「消耗」关键词被消耗，触发旧的 `AfterCardExhausted` 分支：

```csharp
if (card != this || base.CombatState is null) return;   // 只认「被消耗的卡就是本卡」
await CardPileCmd.Draw(...);                            // 旧图的抽 1
```

所以即使「消耗诅咒 6 张」一张都没选到，旧图里的抽牌仍会响。
**这不是「只检测行为、不检测对象」**：`AfterCardExhausted` 检查的正是对象（`card != this`），
「这张牌被消耗时」本来就会在本卡被「消耗」关键词消耗时触发——它不区分是自己打出的
`ExhaustCard` 效果消耗了别张牌，还是本卡被关键词消耗。

而未升级图（截图）的链是**基于实际消耗结果的**：

```csharp
bool __fgDid... = false;
foreach (var c in 选中的诅咒) { await CardCmd.Exhaust(...); __fgDid... = true; }
if (__fgDid...) { /* 获得最大生命 8 */ }
```

选到 0 张时 `__fgDid...` 保持 false，后面的最大生命不会执行；本卡自带「消耗」也不会走
未升级图的链（未升级图没有 `AfterCardExhausted`）。这一部分生成逻辑本来就是对的，本次未改。

## 你需要做什么

1. 更新到 **V0.3.242**；
2. 打开「锻造卡 4」→ 把上方切到 **「升级后」** 图；
3. 那里还留着旧的 `这张牌被消耗时 → 抽 1 / 从弃牌堆拿 1` 链，按需要删除或重建成
   `CardPlayed → 消耗牌 → 获得最大生命`（可以直接用「把升级前复制到升级后」覆盖）；
4. 重新生成工程 → 构建 + 安装。

注意：如果你**想保留**「这张牌被消耗时抽 1 张」这个效果，本卡自带「消耗」时它触发是正常的；
不想要它就把这条触发链从升级后图里删掉。

## 验证

- 新增断言：一个触发时机出口同时接「抽 1 张」和「获得 5 格挡」两个效果，
  生成代码里两者都要有且按顺序执行（修改前只生成第一张抽牌）；
- 开发版 `--uicheck`：**5355 PASS / 0 FAIL**；
- 用 `DebtorMod (3).json` 的 `SevenCard14` 源码检查：
  - 未升级 `ForgeGraphOnPlay` 的 `__fgDid...` 只在真正执行 `CardCmd.Exhaust` 的循环里置 true，
    `GainMaxHp` 位于 `if (__fgDid...)` 内；
  - 升级后 `AfterCardExhausted` 现在同时生成 Draw 1 和 TakeFromDiscard 1；
- 未在游戏内实际开局验证。

## 版本

```text
V0.3.242
```

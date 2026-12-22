# V0.3.268 — 修「残害」每 2 张牌提前 1 张触发（结算后计数把施加它的牌算成第 1 张）

## 用户反馈

> 残害这张卡效果应为每打出2张牌造成8点伤害，然而回合开始后先打出一张别的卡，然后打它，立刻就触发伤害了

对应存档：`TheDemon (8).json` 的 `TheDemonCard57`（残害）→ 施加 `TheDemonPower6`。
`TheDemonPower6` 的唯一触发时机：`CardResolved`（一张牌结算完毕时）、`TriggerAmount = 2`、
`TriggerScope = Combat`（本场战斗累计）；效果为造成 8 点伤害，`TimesIsStack = true`。

## 根因

`CustomPowerGen` 给自定义状态生成「每累计 N 次触发一次」的基准计数，原来只有一行：

```csharp
int __cnt = CombatManager.Instance.History.CardPlaysFinished.Count(…); // 已含正在结算的这张牌
if (__cntCardResolvedCombat == int.MinValue || __cnt <= __cntCardResolvedCombat)
    __cntCardResolvedCombat = __cnt - 1;
```

`CardResolved` 的钩子是 `AfterCardPlayedLate`，它在 `OnPlay` 之后才调用 ——
**残害自己的 OnPlay 已经把 `TheDemonPower6` 挂上去了**，所以新状态的这个钩子会立刻在残害自己
这次结算上跑一遍。此时：

- `__cnt` 已经包含刚结算的残害；
- 旧代码把基准设成 `__cnt - 1`，等于把**施加状态的那张牌算成了第 1 张**（只是用 `__cnt > field`
  挡住了当场触发）；
- 下一次再打 1 张牌，`__cnt - field == 2`，就立刻凑够 2 张触发伤害。

所以问题不是「统计范围选成了本回合」：用户的配置本来就是 `Combat`（本场战斗累计），
即使只按本场战斗算，也应该是施加牌之后的第 2 张才触发，而不是再打 1 张就触发。

这个 off-by-one 影响所有「在自定义状态里选 `一张牌结算完毕时`、设置了累计次数、
且由一张牌的效果把该状态施加给自己」的情况；此前 V0.2.173 的 `__cnt > field` 只是让
施加牌不当场触发，仍把它当作第 1 张推进了计数。

## 改法

只针对「计数时机是 `CardResolved`」的状态实例：

1. 生成类增加：
   ```csharp
   private CardModel? __cntAppliedByCard;
   public override Task AfterApplied(Creature? applier, CardModel? cardSource)
   { if (cardSource is not null) __cntAppliedByCard = cardSource;
     return base.AfterApplied(applier, cardSource); }
   ```
2. `AfterCardPlayedLate` 里的基准初始化改为：
   ```csharp
   if (field == int.MinValue)
       field = cardPlay.Card == __cntAppliedByCard ? __cnt : __cnt - 1; // 施加那张牌不算；其他情况当前牌从1数
   else if (__cnt <= field)
       field = __cnt - 1;                                               // 换了新回合：第一张从1数
   ```

效果：

- 残害刚刚把自己状态挂上去时，这一次同一张牌的结算只负责把基准设成 `__cnt`（当前牌**不计数**），
  不触发伤害；
- 之后再打第 1 张 → 计数 1；第 2 张 → 计数 2 才触发。按 2 张一个周期继续；
- 状态本来就在场上（例如战斗开始就带的状态，或上回合留下的状态）时，第一次 hook 不是施加牌，
  仍按 `__cnt - 1`，当前牌照常算第 1 张；
- 换回合的复位仍沿用 V0.2.341 的 `else if (__cnt <= field) field = __cnt - 1`，
  不破坏「每回合第一张要计数，每 2 张在本回合第 2、4、6 张触发」；
- `CardPlayed` / `CardExhausted` / `CardDrawn` / `EnemyDeath` 等其他计数时机生成文本不变。

以这次报告的序列为例：第 1 张是别的牌 A、第 2 张是残害（施加状态）。
旧逻辑会在总第 3 张就造成伤害（残害后只再打 1 张）；修复后是总第 4、6、8… 张才触发
（残害之后要再打 2 张）。

> 注：`TheDemonPower6` 的 `TriggerScope` 在文件里是 `Combat`，所以修复后仍然是**本场战斗跨回合累计**。
> 如果实际想要「每回合重置计数」，在自定义状态触发时机里把统计范围改选「本回合」即可；本次不替你改存档。

## 验证

- `--uicheck`：**5420 PASS / 0 FAIL**（V0.3.267 为 5417，新增 V0.3.268 3 条：
  AfterApplied/新基准生成、2 张牌的基准模拟（旧版 3/5/7 → 修复后 4/6/8）、其他计数时机不误加）。
- 用同样配置（`CardResolved`、`TriggerAmount=2`、`TriggerScope=Combat`、`TimesIsStack=true` 的
  残害类状态）生成探针工程：`dotnet build` **0 错误**；生成的 `AfterApplied` / `AfterCardPlayedLate`
  方法已编译通过。
- 对 `TheDemon (8).json` 的 `TheDemonPower6` 单独生成源码确认：出现 `__cntAppliedByCard` 与
  `cardPlay.Card == __cntAppliedByCard ? __cnt : __cnt - 1` 的新基准判断。
- **未在游戏内实际打一次牌验证**：本次是从用户存档 + 生成源码定位并用生成探针编译、自检验证。
  更新并重新生成安装后，请再打一局确认实际触发时机。

## 生效方式

更新到 V0.3.268 → 打开 `TheDemon (8).json` → **重新生成工程 → 构建 + 安装**（改的是生成的
`Powers\TheDemonPower6.cs`，不用改 JSON 配置）。

## 版本

```text
V0.3.268
```

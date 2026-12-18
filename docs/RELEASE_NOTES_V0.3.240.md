# V0.3.240 — 牌堆计数公式在同一张牌的效果之间没有刷新

## 用户报告

> 牌堆卡牌数会出现与实际卡牌数不同的情况

附件：`godot (100).log`、`TheDemon (6).json`。

## 真因

`TheDemon (6).json` 的「自定义参数」：

```text
A = ExhaustCurseCount（自己消耗牌堆里的诅咒牌数）
```

生成端把 A 换算成 `__pA`，但 `ForgeGraphGen.EmitCardFormulaPrologue` 只在 **OnPlay 开头算一次**。
同一张牌后面的效果又改变了消耗牌堆时，后面的公式仍然使用开头的旧 `__pA`。

最明显的是「燃尽诅咒」（`TheDemonCard65`）：

1. 依次消耗手牌 / 抽牌堆 / 弃牌堆里的**所有诅咒和状态牌**（共 6 条 ExhaustCard 效果）；
2. 再造成 6 点伤害，`次数 = A`（消耗牌堆的诅咒牌数）。

生成出来的旧代码：

```csharp
Player __fgPlayer = base.Owner;
decimal __pA = ExhaustPile.Cards.Where(c => c.Type == Curse).Count();   // 开头就固定了
await CardCmd.Exhaust(...); // ×6，刚往消耗牌堆里塞了更多诅咒
...
.WithHitCount((int)System.Math.Max(0m, __pA))   // 用的是旧值
```

所以伤害次数等于「打这张牌**之前**」消耗牌堆里的诅咒数，不是这张牌把诅咒消耗完之后
「实际消耗牌堆的诅咒牌数」。玩家看到的就是牌堆数量与实际结算不一致。

## 改法

新增 `CSharpCodeGen.EmitCardFormulaParamRefresh`：

- 同一张牌进入第 2 条及之后的效果前，如果这条效果的「数值公式 / 次数公式」引用了自定义参数，
  就在这个效果执行前重新生成一条：

  ```csharp
  __pA = (decimal)(__fgPlayer?.PlayerCombatState?.ExhaustPile?.Cards.Where(
      __fgC => __fgC.Type == CardType.Curse).Count() ?? 0);   // 该效果执行前重读（A= …）
  ```

- 这样「燃尽诅咒」的 `.WithHitCount(... __pA)` 使用的是 6 条 ExhaustCard 执行完后的值；
- 后面效果的**条件守卫**（条件里也用公式 / `__pA`）也在重读之后判断；
- 只读刷新**自定义参数**（A / B / …）；`__X` / `__Y` 等打出时一次性读数不重算；
- 第 1 条效果仍直接用 OnPlay 开头算的值；只有一个公式效果的老牌（如「咒恶拳」）不额外多写重读行；
- 卡牌时机钩子（保留 / 被消耗等）本次不涉及；`TheDemonCard65` 走的是 OnPlay 链。

## 验证

- 开发版 `--uicheck`：**5345 PASS / 0 FAIL**；
- 新增断言：
  - 构造「先 2 条消耗牌效果 → 再用 A 作伤害次数公式」的卡：生成源码里
    `CardCmd.Exhaust` < `该效果执行前重读` < `.WithHitCount(... __pA)` 的先后顺序正确；
  - 单效果「咒恶拳式」公式卡不会多写重读行；
- 用同结构探针工程完整生成并 `dotnet build`：**0 错误**；
- 未在游戏内实际开一局验证。`TheDemon (6).json` 依赖的 `PlayPile` / `PluginCardGrowthCost` 等
  插件效果与 `E:` 美术在本机不完整，未做整份工程构建验证。

## 你需要做什么

1. 更新到 **V0.3.240**；
2. 重新 **生成工程 → 构建 + 安装**；
3. 用「燃尽诅咒」验证：消耗完牌后伤害次数应等于当前消耗牌堆里的诅咒牌数（含这张牌刚消耗进去的诅咒）；
4. 如果看到的不是这条牌 / 不是「消耗牌堆里的诅咒牌数」，请把具体牌名和截图发来，我再按那条公式查。

## 版本

```text
V0.3.240
```

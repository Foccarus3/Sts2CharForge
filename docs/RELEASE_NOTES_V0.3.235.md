# V0.3.235 — 修复状态触发代码大量 `choiceContext` 编译错误

## 用户日志

`构建日志_20261218_003626.txt`（生成器 V0.3.234）里出现大量同两类编译错误：

```text
error CS0019: 运算符“??=”无法应用于“HookPlayerChoiceContext”和
             “BlockingPlayerChoiceContext”类型的操作数
error CS0103: 当前上下文中不存在名称“choiceContext”
```

涉及 `CardPlayed`、`CombatEnd`、`EnemyTurnStart`、`DamageReceived` 等很多自定义状态。

## 真因

V0.3.232 在 `CustomPowerGen.EmitItemsWithAmountGate` 里加了两行上下文守卫，但 `if` 没有加大括号：

```csharp
if ((有选牌) && (可能在敌人回合))
    w.Line("if (base.Owner.CombatState?.CurrentSide == CombatSide.Enemy) choiceContext = new BlockingPlayerChoiceContext();");
    w.Line("choiceContext ??= new BlockingPlayerChoiceContext();");   // ← 实际在 if 外面！
```

C# 的 `if` 只管**紧跟其后的第一条语句**。于是：

- 第二行 `choiceContext ??= ...` 对所有触发时机都无条件生成；
- `CardPlayed`、`CombatEnd`、`EnemyTurnStart` 等没有 `choiceContext` 参数的钩子直接 **CS0103**；
- 一些钩子在自己 bootstrap 的变量是 `var choiceContext = new HookPlayerChoiceContext(...)`，和 `BlockingPlayerChoiceContext` 做 `??=` 就 **CS0019**；
- 即使效果里根本没有选牌，也会被塞这一句。

## 改法

- 给守卫补上大括号：**只有真的包含选牌效果时才生成 `choiceContext ??= ...`**；
- 「敌人回合改用阻塞式」这一句只对**可能在敌人回合触发**的时机生成；
- 战斗结束（`CombatEnd`）这类没有 `choiceContext` 的钩子不再生成上下文守卫；
- 保留 V0.3.192 的规则：有选牌的状态钩子仍然优先使用引擎给的上下文，只有没有引擎上下文时才用阻塞式；
- V0.3.232 的敌人回合防卡死守卫继续保留。

## 验证

- 开发版 `--uicheck`：**5332 PASS / 0 FAIL**；
- 新增断言：
  - 没有选牌效果的 `CardPlayed / EnemyTurnStart` 钩子不再生成任何 `choiceContext`；
  - `CombatEnd` 的全局删牌（自己选牌但不使用 `choiceContext`）不生成上下文守卫；
  - 原有 V0.3.192「状态钩子选牌仍保留引擎上下文」断言继续通过；
- 用 `EdrsGooglePig (9).json` 重新生成工程（本机缺少用户本地的部分召唤物图片，且没有用户机器上的插件注册，生成时只在本地校验/清空这些环境相关项）：
  - 生成出的 C# 工程构建：**0 错误**（与用户日志里 fix 前的大量错误对比）。
- 未在游戏内实测；本次验证的是生成源码、工程构建与自检。

## 版本

```text
V0.3.235
```

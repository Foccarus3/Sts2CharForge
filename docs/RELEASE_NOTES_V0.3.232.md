# V0.3.232 — 修复：敌方回合「状态层数变化 → 变化卡牌」卡死

## 复现来源

用户存档 `DebtorMod (2).json` 里的链路：

1. 遗物 `DebtorRelic4` 的「自己失去生命时」（`HpLost`）在敌人攻击时触发，
   给玩家施加 `SevenPower1`（血债）+10；
2. 隐藏状态 `SevenPower2` 监听「某个状态层数变化后」，盯 `SevenPower1`；
3. 当 `SevenPower1 >= 20`，锻造图执行「变化卡牌」：
   `Pick=Chosen`、`SelectPile=Hand`、`SelectCount=6`、目标 `SevenCard13` → `DebtorCard18`。

生成的 `SevenPower2.AfterPowerAmountChanged` 直接拿引擎传来的 `choiceContext` 调用：

```csharp
await CardSelectCmd.FromHand(context: choiceContext, ...)
```

## 真因

`DebtorRelic4` 的「失去生命时」钩子本身没有 `choiceContext`，生成端按常规给它造的是
`HookPlayerChoiceContext`。敌人攻击时，这个上下文被一路传进 `SevenPower1` 的层数变化钩子，
再传给 `SevenPower2`。

`HookPlayerChoiceContext` 在发起选牌时会新建并排队一个 hook action，然后等它开始。
但当前敌方动作（以及遗物钩子）还在等这次选牌结束 —— **新动作等旧动作结束，旧动作等选牌结果**，
于是在敌人回合卡死。日志里最后只有 Toadpole 行动、`seven_power1.png` 资源加载，随后直接退出，没有异常栈，
也符合这种“互相等待”的卡死。

## 改法

`CustomPowerGen` 在生成**状态触发时机里的选牌类效果**时，补一段上下文守卫：

```csharp
if (base.Owner.CombatState?.CurrentSide == CombatSide.Enemy)
    choiceContext = new BlockingPlayerChoiceContext();
choiceContext ??= new BlockingPlayerChoiceContext();
```

- **敌人回合**：改用 `BlockingPlayerChoiceContext` —— 这是本体注释里点名的
  「敌人回合里要等玩家选完再继续敌方动作」的场景；选牌当场结算，不再排队等一个不会开始的 hook action。
- **玩家回合**：继续优先使用引擎给的上下文（联机要靠它同步选牌）。
- 只有该触发时机**可能发生在敌人回合**、且确实包含选牌时才会生成这几行；
  「玩家回合开始」等纯玩家时机保持原来的 `choiceContext ??=`，不破坏 V0.3.192 的联机同步行为。
- 锻造图（图上正文含 `CardSelectCmd`）和传统效果列表两条路都覆盖。

用你的存档重新生成后，`SevenPower2` 里现在会先出现这段守卫，再执行：

```csharp
var __fgSel… = (await CardSelectCmd.FromHand(context: choiceContext, ...)).ToList();
```

## 验证

- 开发版 / 部署版 `--uicheck`：**5327 PASS / 0 FAIL**；
- 新增断言：
  - 状态「某个状态层数变化后」里选牌 → 生成敌人回合阻塞上下文守卫；
  - 锻造状态图里的选牌 → 同样生成守卫；
  - 原有 V0.3.192「玩家回合状态钩子不换掉引擎上下文」断言仍然通过。
- 用用户存档 `DebtorMod (2).json` 在本地生成工程：
  - 因本机没有用户本地的图标 / 动画路径，生成时在内存里临时清空这些路径；
  - 生成的 `SevenPower2.cs` 已含敌人回合守卫；
  - 工程构建：**0 错误**。
- 未在游戏里实际打一场验证；本次验证的是生成源码、用户存档生成、工程构建与自检。

## 使用

用 **V0.3.232** 重新「生成工程」→「构建 + 安装」后，在敌方回合再触发「血债层数变化 → 变化卡牌」。

## 版本

```text
V0.3.232
```

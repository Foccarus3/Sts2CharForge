# V0.3.220 — 修复锻造图状态在无 choiceContext 钩子上生成 CS0103

用户提供 JSON 与构建日志：自定义状态「雷霆之印」（`PigThunderSignPower`）构建失败：

```text
PigThunderSignPower.cs(88,41): error CS0103: 当前上下文中不存在名称「choiceContext」
PigThunderSignPower.cs(110,26): error CS0103: 当前上下文中不存在名称「choiceContext」
```

触发时机是「敌人回合开始时」，效果由锻造节点图生成（施加「感电」+ 造成伤害）。

## 真因

「敌人回合开始时」的本体钩子是：

```csharp
AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
```

它**本身没有 `choiceContext` 参数**。对于普通自定义状态效果，生成端会调用
`EmitChoiceContextBootstrap` 自己造一个 `HookPlayerChoiceContext`。

但锻造图的**效果正文**是已经渲染好的字符串（`_graphBody`），属于这只状态的触发时机 `Effects` 列表在
图上模式下是空的。`EmitChoiceContextBootstrap` 以前只检查：

```csharp
items.Any(t => t.Effects.Any(x => NeedsChoiceContext(x)))
```

所以它认为「这条时机不需要上下文」，没有生成：

```csharp
var choiceContext = new HookPlayerChoiceContext(...);
```

图正文里却直接用了：

```csharp
PowerCmd.Apply<...>(choiceContext, ...)
CreatureCmd.Damage(choiceContext, ...)
```

→ 两条 CS0103，构建失败。

## 改法

`CustomPowerGen.EmitChoiceContextBootstrap` 增加对图正文的识别：

```csharp
bool graphNeedsContext = _graphBody is not null
    && _graphBody.Contains("choiceContext", StringComparison.Ordinal);

if (!graphPicks && !graphNeedsContext
    && !items.Any(...))
    return;
```

只要锻造图正文引用了 `choiceContext`，且这个钩子本体不提供，就生成 bootstrap（有选牌时仍按原有逻辑用 `BlockingPlayerChoiceContext`）。

## 验证

- 用用户提供的 `EdrsGooglePig (7).json` 中的 `PigThunderSignPower` 复现：
  - 修复前：`AfterSideTurnStart` 方法里没有 `choiceContext` 声明，但正文里有 `PowerCmd.Apply<...>(choiceContext, ...)` 和 `CreatureCmd.Damage(choiceContext, ...)`；
  - 修复后：方法开头生成 `HookPlayerChoiceContext` 初始化，两处引用都有定义。
- 另外生成一个最小工程（目标状态 + 锻造图「敌人回合开始时 → 造成伤害 + 施加虚弱」）并构建：**0 错误**。
- 开发版自检：**5302 PASS / 0 FAIL**。
- 新增断言：锻造图状态在「没有 choiceContext 的钩子」上会自动补 `choiceContext`。

## 使用提示

- 构建日志里的生成器版本是 **V0.3.211**；此修复在 **V0.3.220** 中，请用新版本重新「生成工程」→「构建 + 安装」。
- 日志里还有一批**警告**（不是本次失败的原因）：例如状态描述里 `{=Amount}` 被本体当成占位符、`FinalDamageBeforeBlock` 触发器需要对应插件、缺少部分图片、状态提示等；它们不影响本次两条 `choiceContext` 错误的修复，但建议按警告逐项处理。

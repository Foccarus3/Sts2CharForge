# V0.3.272 — 修复图鉴查看带「数值公式」的遗物 / 药水时详情弹窗关不掉

## 问题

「解锁全部」之后到图鉴里查看带**数值公式**的自定义遗物，遗物详情显示出来后关不掉；
退回上级菜单后仍然残留。日志里的典型栈：

```text
Canonical model of type ... used in incorrect place.
  at RelicModel.get_Owner()
  at <Mod>.<Relic>.__RefreshFormulaPreview()
  at <Mod>.<Relic>.ExtraHoverTips()
  at NInspectRelicScreen.UpdateRelicDisplay()
```

## 原因

- 生成器给带「数值公式」的遗物 / 药水生成了 `__RefreshFormulaPreview()`，
  由 `ExtraHoverTips` 调用，在显示悬停说明时用 `base.Owner` 现算预览值。
- 图鉴 / 卡池 / 奖励预览看的是游戏里的**规范实例（canonical）**，它的 `IsMutable == false`。
  本体 `RelicModel.Owner` / `PotionModel.Owner` getter 会先 `AssertMutable()`，于是抛
  `CanonicalModelException`。
- 异常打断了图鉴详情 UI 的刷新流程，导致详情弹窗无法正常关闭。

## 修复

- `CSharpCodeGen.FormulaPreviewRefreshMethod` 生成的 `__RefreshFormulaPreview()` 开头加：

  ```csharp
  if (!IsMutable) return;
  ```

- 规范实例没有真实玩家上下文，不能现算遗物 / 药水的悬停预览值；直接跳过刷新即可。
  战斗里真正的可变实例仍照旧刷新公式数字。
- 同一条生成方法同时用于遗物和药水，两边的 `ExtraHoverTips` 调用都受到保护。
- 新增 `--uicheck` 断言：确认遗物 / 药水的 `__RefreshFormulaPreview()` 中，
  `if (!IsMutable) return;` 位于任何 `base.DynamicVars[...]` / `base.Owner` 之前。

## 验证

- `dotnet build src/Sts2CharForge.App/Sts2CharForge.App.csproj -c Release`：0 错误。
- `--uicheck`：**5445 PASS / 0 FAIL**。
- 对照本体的 `AbstractModel.IsMutable` / `IsCanonical`、`RelicModel.Owner` 与 `PotionModel.Owner` 定义确认：
  `Owner` getter 会断言 mutable，`IsMutable` 在子类可读。
- 未在本机游戏图鉴中重新逐次点开验证（本轮以生成源码断言和编译验证为准）。

# V0.3.226 — 修复状态链「变化卡牌」张数类型导致 CS1503

用户提供的构建日志：

```text
cs\Powers\PigPower85.cs(39,189): error CS1503: 参数 2: 无法从“decimal”转换为“int”
```

对应存档：`EdrsGooglePig (8).json`。`PigPower85` 的触发时机是
`PlayerTurnStartLate`，效果是 `TransformCard`（自己从手牌选 1 张变化）。

## 真因（生成器）

本体 `CardSelectorPrefs` 的构造函数第二个参数是 `int`：

```csharp
public CardSelectorPrefs(LocString prompt, int selectCount)
```

但状态链把「张数」字符串 `amt`（固定值由 `Lit.Dec` 生成，例如 `1m`）直接当成
`countExpr` 传给了卡牌链发射器：

```csharp
EmitTransformCardPublic(w, e, p, "null", amt, ...)
```

于是生成了：

```csharp
new CardSelectorPrefs(CardSelectorPrefs.TransformSelectionPrompt, 1m)
```

→ `CS1503: 参数 2: 无法从 decimal 转换为 int`。

注意：日志开头的「游戏 v0.115 / 工具按 v0.114」是版本提示，**不是这条错误的原因**；
`CardSelectorPrefs` 的第二个参数本来就不是 decimal。

## 改法（生成器）

状态链在传「张数」给选牌 / 循环之前统一转成 int 表达式：

- 固定值：`Math.Max(1, (int)e.Amount)` → `1`；
- 「= 本状态的层数」：`((int)base.Amount)`；
- 公式：`((int)(公式))`。

已覆盖：

- `TransformCard`（本次报错点）；
- `PlaceCard`（同一类选牌张数）；
- `GainPotion` 的「瓶数 = 本状态层数」。

卡牌 / 遗物 / 节点图链路的旧生成文本不变。

用户 `PigPower85` 现在生成：

```csharp
new CardSelectorPrefs(CardSelectorPrefs.TransformSelectionPrompt, 1)
```

## 验证

- 开发版 / 部署版 `--uicheck`：**5313 PASS / 0 FAIL**；
- 新增断言：状态链 `TransformCard` 不再生成 `CardSelectorPrefs(…, 1m)`，而是 int `1`；
- 另生成「状态触发 → 变化卡牌」的最小工程并构建：**0 错误**；
- 用 `EdrsGooglePig (8).json` 检查 `PigPower85` 生成源码已变成 `(…, 1)`；
- 本机无法全量构建用户工程（缺少用户 `C:\Users\27756\...` 下的图片和插件），因此全量构建以你本机重新生成为准。

## 使用提示

用 **V0.3.226** 重新「生成工程」→「构建 + 安装」。日志里其余 30 个警告（`__fgTarget` 未使用、
插件 CA2255 等）不影响编译。

## 版本

```text
V0.3.226
```

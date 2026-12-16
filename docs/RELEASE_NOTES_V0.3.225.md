# V0.3.225 — 隐藏状态不再出现在卡牌 / 遗物 / 药水的悬停说明里

用户反馈：自定义状态 `DebtorPower4`（「新状态4」）已经勾了「隐藏状态」，状态栏图标也确实不显示，
但鼠标停在「锻造卡 3」上时仍弹出：

```text
新状态4
玩家回合开始时：获得 3 点格挡。
```

## 真因

V0.3.216 的隐藏状态只做了：

```csharp
protected override bool IsVisibleInternal => false;
```

这能让**状态栏**不显示图标，`ForgePowerHoverPatch` 也会按 `IsVisible` 跳过状态自身悬停。
但卡牌 / 遗物 / 药水 / 自定义状态的 `ExtraHoverTips` 是生成端按效果自动生成的：

```csharp
HoverTipFactory.FromPower<...>()
```

这部分生成时**没有查**该状态有没有勾 `HideInGame`。`DebtorPower4` 正是被
「锻造卡 3」的 ForgeGraph `ApplyPower` 施加的，所以卡牌仍会挂上它的悬停说明。

## 改法（生成器）

在 `CSharpCodeGen.HoverTipsOf` 生成悬停说明时：

- `ApplyPower` / `TempPower` 指向的自定义状态如果勾了 `HideInGame`，**跳过**该条悬停；
- 条件 `HasPowerAtLeast` 盯着的状态如果勾了 `HideInGame`，同样跳过；
- 没有被隐藏的状态照旧生成悬停说明；
- 效果本身的 `PowerCmd.Apply` 等机制代码不变，隐藏状态的效果照常生效。

用用户提供的 `DebtorMod (1).json` 检查：

- `SevenCard13`（锻造卡 3）生成代码里已没有 `FromPower<DebtorPower4>`；
- 仍然保留 `PowerCmd.Apply<DebtorPower4>`；
- 状态类仍有 `IsVisibleInternal => false`。

## 验证

- 开发版 / 部署版 `--uicheck`：**5312 PASS / 0 FAIL**；
- 新增断言：隐藏状态的卡牌不再生成 `FromPower<隐藏状态>`，显示状态的卡牌仍保留；
- 另生成含「隐藏状态 + 卡牌施加它」的最小工程并构建：**0 错误**；
- 未在游戏内实际悬停截图验证，本次验证的是生成源码、工程构建和自检。

## 使用提示

请用 **V0.3.225** 重新「生成工程」→「构建 + 安装」；已有 mod 不会自动更新。

## 版本

```text
V0.3.225
```

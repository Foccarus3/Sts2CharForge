# V0.3.193 — 状态「到达 N 层」的公式被降级成 1（1 层就触发）；图上配了触发时机却显示「还没配」

用户报的两个问题（同一张图）：

1. 状态「新状态2」的触发时机是「某个状态层数到达 N 层」，`N = MyMaxHp`（最大生命），
   但游戏里**第 1 层就触发了即死**；
2. 图上明明有【触发时机】，左侧状态列表却显示「还没配触发时机」。

## 一、到达 N 层的公式在生成时丢了 → 退化成 1

### 真因

锻造图的触发时机转成 `PowerTriggerSpec` 时，只读了数字：

```csharp
TriggerAmount = (decimal)trigger.GetNumber("PowerAmount", 1)
```

`PowerAmount` 这一栏填的是公式文本 `MyMaxHp`，`GetNumber` 解析不成数字就返回 **fallback 1**；
而且原文没有交给 `TriggerFormula`，所以生成守卫时 `TriggerAmountFormulaExpr` 认为「没写公式」，
直接用常数 1：

```csharp
if (power.Owner == base.Owner && power is SevenPower2
    && power.Amount >= 1m && power.Amount - amount < 1m)   // ← 1，不是 MaxHp
```

卡「新卡」每次施加 1 层 → 第一次从 0 跨到 1 就算「到达 1 层」→ 立刻即死。

### 改法

按和图上正文同一套 `ForgeNumbers.Resolve` 解析「到达 N 层」：

- 纯数字 / 生成期能折叠的公式 → 仍然写常数；
- 运行时公式（`MyMaxHp` / `X` / 自定义参数…）→ 原文存进 `PowerTriggerSpec.TriggerFormula`，
  生成守卫时由 `TriggerAmountFormulaExpr` 内联展开。

生成结果：

```csharp
if (power.Owner == base.Owner && power is SevenPower2
    && power.Amount >= (decimal)(((decimal)base.Owner.MaxHp))
    && power.Amount - amount < (decimal)(((decimal)base.Owner.MaxHp)))
```

现在只有层数真正跨过最大生命（80）那一下才会触发。

## 二、图上配了触发时机，列表却显示「还没配触发时机」

### 真因

`CustomPowerSpec.Display`（左侧列表那行字）和校验器只数**旧的 `Triggers` 列表**：

```csharp
string tg = Triggers.Count == 0 ? "还没配触发时机" : ...;
```

而锻造图的【触发时机】不会写回 `Triggers`（生成时是 `graphTriggers ?? power.Triggers`，图优先）。
于是纯图做的状态永远被标成「还没配触发时机」，校验器也误报「这个状态挂上去不会做事」。

### 改法

- 新增 `ForgeTriggerCount` / `HasAnyTrigger`（旧列表或图上任意一处触发时机都算）；
- 左侧列表显示：`图上已配 N 块触发时机`（图优先，旧列表兜底）；
- 状态页下面的实时汇总：纯图状态显示「图上已配 N 块触发时机（到锻造页那块布上改；生成时以图为准）」；
- 校验器不再对纯图状态误报「没配任何触发时机」；
- 不会再提示你去「添加」一条旧触发时机（加了也会被图覆盖）。

## 验证

`--uicheck` 新增 3 条断言：

| 断言 | 结果 |
|---|---|
| 图里「到达 N 层」填 `MyMaxHp` 时，生成的是 `MaxHp` 表达式，不再是 fallback 1 | 通过 |
| 图上配了触发时机时，列表显示「图上已配 1 块触发时机」，不再显示「还没配」 | 通过 |
| 校验器不再对纯图状态误报「没配任何触发时机」 | 通过 |

```text
V0.3.193 开发版 --uicheck：5232 PASS / 0 FAIL
```

另真生成一份「图触发 + 到达 N 层 = MyMaxHp + 即死」的工程并 `dotnet build`：**0 错误**。

## 更新后

1. 换 V0.3.193 → **重新生成** → **重新构建 / 安装**；
2. `SevenPower2.cs` 的守卫会变成 `base.Owner.MaxHp`，1 层不再触发；
3. 左侧状态列表会显示「图上已配 1 块触发时机」，不再误导。

## 版本

```text
V0.3.193
```

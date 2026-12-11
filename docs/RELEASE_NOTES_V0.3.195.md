# V0.3.195 — 待修清单：延迟体「丢弃这张牌自己」二义；界面切换种类漏通知（顺带 v115 兼容验证）

用户要求把 `docs/待修清单_2026-12-11.md` 里的两项一起处理，同时验证 v115 反编译版本。

## ① 延迟体「丢弃这张牌自己」→ `CardCmd.Discard(choiceContext, null)` CS0121

### 真因

「下回合生效」的效果体复用卡牌那套发射器，生成后统一把 `this` / `cardPlay` 替换成 `null`。
`EmitDiscardCard` 在「数值 0 = 这张牌自己」时硬写 `this`，替换后变成：

```csharp
await CardCmd.Discard(choiceContext, null);   // 同时匹配 CardModel / IEnumerable<CardModel> → CS0121
```

### 改法

`EmitDiscardCard` 与 `EmitExhaustCard` 完全同构，新增 `selfExpr` 参数：

- 卡牌链（非延迟）传 `"this"` → 仍然生成 `CardCmd.Discard(choiceContext, this);`（老行为不变）；
- 延迟体 / 遗物 / 药水 / 状态传 `null` → 写一行说明并**整条跳过**：

```text
// 该触发时机不支持「丢弃卡牌（数值 0 = 丢弃这张牌自己）」
// （数值 0 = 这张牌自己：延迟生效（下回合）/ 遗物 / 药水 / 状态里没有「这张牌」—— 请把数值填 ≥ 1），已忽略。
```

顺带审计了同一类「这张牌自己」的发射器：

| 效果 | 延迟体里的处理 |
|---|---|
| `DiscardCard` | 本次修复：跳过 |
| `ExhaustCard` | 卡牌链传 `this`；延迟 / 遗物 / 药水 / 状态传 `null` → 跳过（以前会退化成「随机消耗 1 张」） |
| `CopyCard` | 延迟体传 `sourceExpr = "null"` → 已有 Warn + 跳过 |
| `TransformCard` | 延迟体传 `sourceExpr/cardSource = "null"` → 已有 Warn + 跳过 |
| `PlaceCard` | V0.3.67 已处理 |
| `TurnEndPlay` | 延迟体传 `selfExpr = null` → Warn + 跳过 |

用户存档 `ExampleMod (4)` 的 `DelayedPowers.cs` 里 `CardCmd.Discard` 出现次数 = **0**，构建不再报 CS0121。

## ② 界面「放置卡牌」不显示「放到哪一摞」、标题停在「从哪里丢弃」

### 真因

`EffectSpec.Kind` setter 漏了两项通知：

- `UsesPlaceTo` → 「放到哪一摞」整行不出现；
- `SelectPileLabel` → 标题停在「从哪里丢弃」。

### 改法

在 `Kind` setter 里补齐，并机械核对 `App.xaml` 的效果级绑定，一并补上同类漏通知：

```csharp
Raise(nameof(UsesPlaceTo));
Raise(nameof(SelectPileLabel));
Raise(nameof(IsCostDown));           // 「费用降低」那一行
Raise(nameof(ShowAmountBoxNormal));  // 「数值」固定框的 Normal 变体
Raise(nameof(ShowSpawnChosen));      // 「生成卡牌」的「指定哪一张」/提示
```

现在：新建效果 → 选「放置卡牌」→ 立刻出现「放到哪一摞」，标题「从哪里选牌」；
切回「丢弃卡牌」→ 行收起，标题「从哪里丢弃」。

## ③ v115 反编译兼容验证

- `D:\download\slay\4` 已确认是 v115（`release_info v0.115.0 / 5b7e59a8`，`gdre_export.log` 读当前 PCK）；
- 生成器扫描 v115 解包工程：**280 个状态 / 717 张卡 / 68 个药水**，读取正常；
- v115 改了 `CreatureCmd.GetDamageResultsPreview` / `AbstractModel.ModifyHpLost*` 的签名（新增 `DamagePreviewTiming`），
  生成器模板不调用这些签名；
- 用 v115 的 `sts2.dll` 重新生成用户真实存档 `ExampleMod (4)` 并构建：**0 错误**；
- 补丁目标（`CreatureCmd.Kill`、`ProgressSaveManager.*`、`NCardLibrary.UpdateCardPoolFilter`、`NRunHistory.GetDeathQuote`）
  在 v115 里都存在；
- 仍需实机回归 v115 的行为变化（回合结束流程 / 伤害重定向 / `Sly`/`Retain` 单回合判定）。

> 反编译工程自身的 3 个 GDRE 伪影错误（`SYSLIB1050` ×2、`ModStorage.cs` CS1061）与生成器无关；
> 生成器只读源码/资源，不需要该工程编译通过。

## 验证

`--uicheck` 新增 4 条断言：

| 断言 | 结果 |
|---|---|
| 延迟体「丢弃这张牌自己」整条跳过，不再生成 `Discard(choiceContext, null)` | 通过 |
| （红线）不勾「下回合生效」时仍生成 `CardCmd.Discard(choiceContext, this);` | 通过 |
| 换成「放置卡牌」时通知 `UsesPlaceTo` + `SelectPileLabel` | 通过 |
| 两种种类的 `UsesPlaceTo` / `SelectPileLabel` 取值正确 | 通过 |

```text
V0.3.195 开发版 --uicheck：5238 PASS / 0 FAIL
```

另：用 v115 DLL 生成用户真实存档并 `dotnet build`：**0 错误**，`DelayedPowers.cs` 无 `null` 丢弃。

## 更新后

1. 换 V0.3.195 → 把「解包工程目录」改成 `D:\download\slay\4`（旧的 `D:\download\slay\2` 已不存在）；
2. **重新生成 + 重新构建 / 安装**（v115 DLL）；
3. `DelayedPowers.cs` 的 CS0121 消失；界面上「放置卡牌」的「放到哪一摞」会立刻出现。

## 版本

```text
V0.3.195
```

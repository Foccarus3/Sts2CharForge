# V0.3.165 — 「全部敌人的某个状态层数」只算了一个敌人（暗星只给第一个敌人的消亡层数）

用户报（附 `DarkVinci (3).json` + `godot (92).log`）：

> 暗星，效果应该是每回合获得所有敌人消亡层数的格挡。但实际效果却是只按一个敌人消亡层数给的

## 一、真因：参数「从谁身上取 = 全部敌人」被折成了「第一个敌人」

暗星是一只自定义状态，触发「玩家回合开始时」→ 获得格挡，数值公式用自定义参数 `Z`：

```text
Z = 状态层数（Power）· 从「全部敌人」取 · 状态 = DemisePower（消亡）
```

而参数目标的翻译表里，`全部敌人` 一直是这么写的：

```csharp
ParamTargets.AllEnemies => "ForgeFormulaRuntime.FirstEnemy(__fgPlayer)",   // ← 只取第一个敌人
```

于是 `Z` 等于「第一个敌人的消亡层数」，格挡自然只按一个敌人给。
同一个坑还有锻造图里的【状态】/【状态列表】模块：它们的「归属」选「全体敌人」时，
取值走的也是 `UnitExpr(...).Single` = `FirstEnemy(...)`。

## 二、改法：取「合计」

运行时助手新增一组「全员合计」读数（只用于**取值**，不影响「对全体敌人造成伤害」那种群体命令）：

```text
PowerAmountAll(player, powerId)      全部活着的敌人的该状态层数合计
PowerCountAll(player, filter, id)     【状态列表】个数合计
PowerLayersAll(player, filter, id)    【状态列表】层数合计
CurrentHpAll(player)                 全部敌人当前生命合计
MaxHpAll(player)                     全部敌人最大生命合计
DebuffCountAll(player)               全部敌人身上减益个数合计
```

然后：

| 取值来源 | 「全部敌人」时 |
|---|---|
| 状态层数（Power） | `PowerAmountAll(__fgPlayer, "DemisePower")` |
| 当前生命 / 最大生命 | `CurrentHpAll` / `MaxHpAll` |
| 减益个数 | `DebuffCountAll` |
| 锻造图【状态】/【状态列表】+「全体敌人」 | 同上（`PowerAmountAll` / `PowerLayersAll` / `PowerCountAll`） |

**红线**：「指定敌人 / 自己 / 随机敌人 / 召唤物」这几档的取值写法**一个字都没变**。

## 三、验证

`--uicheck` 新增 4 条断言：

| 断言 | 结果 |
|---|---|
| 参数「从全部敌人取状态层数」→ `PowerAmountAll`（不是 `FirstEnemy`） | 通过 |
| 全部敌人的「当前生命 / 最大生命 / 减益个数」都走合计 | 通过 |
| 锻造图【状态】选「全体敌人」→ `PowerAmountAll` | 通过 |
| （红线）「指定敌人 / 自己」那几档写法没变 | 通过 |

```text
V0.3.165 开发版 --uicheck：5118 PASS / 0 FAIL
```

另外拿你这份 `DarkVinci (3).json` 真生成了暗星那只状态：

```csharp
await CreatureCmd.GainBlock(base.Owner, ForgeFormulaRuntime.PowerAmountAll(base.Owner.Player, "DemisePower"), ValueProp.Unpowered, null);
```

并用一份最小存档（参数 Z = 全部敌人的易伤层数；锻造图【状态】+全体敌人）生成工程并 `dotnet build`：**0 错误**。

## 四、注意

- 这是**取值的语义修正**：同一个参数如果以前在别的卡里被当成「第一个敌人」用，现在会变成合计。你配置时选的就是「全部敌人」，所以这才是本意。
- 日志里没有异常，只有 `demise_power.png` 图标缺失的警告（不影响数值）。

## 版本

```text
V0.3.165
```

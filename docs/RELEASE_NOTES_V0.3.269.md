# V0.3.269 — 修「重放卡牌」无法对已有重放的牌再次叠加

## 用户反馈

> 重放的效果好像有bug，无法对已经有重放的卡牌再次施加重放

对应当前存档 `tiezhanbo.json` 的 `QwddqPower4`（斩圣）：`PlayerTurnStart` 时执行
`ReplayCard`，`ReplayTimes = 1`、`CardPick = All`、`SelectPile = All`、范围 = `Keyword:KEYWORD_1`。

## 根因

`CSharpCodeGen.EmitReplayCard` 生成候选池时，沿用了本体隐藏宝石 HiddenGem 的过滤条件：

```csharp
string replayCond = CombineCond(
    "!c.Keywords.Contains(CardKeyword.Unplayable) && c.GetEnchantedReplayCount() < 1",
    scopeCond);
```

`c.GetEnchantedReplayCount() < 1` 会把 **已经有重放次数的牌整个排除**。所以斩圣第一次触发后，
符合条件的牌 `BaseReplayCount` 已经为 1；下回合再触发时它们全部被排除出候选池，`All` 分支
也遍历不到，表现为「无法再次施加重放」。

但「重放卡牌」的赋值本来就是 `BaseReplayCount += N`，是**叠加**而不是覆盖；
排除已有重放的牌不是本体机制要求（HiddenGem 只是自己用这个过滤，避免它一次性选到已经重放过的牌）。

## 改法

- `EmitReplayCard` 的 `replayCond` 改为只保留 `!c.Keywords.Contains(CardKeyword.Unplayable)`，
  再和原有的范围条件（`CardScopeCond`）用 `&&` 合并：

  ```csharp
  string replayCond = CombineCond("!c.Keywords.Contains(CardKeyword.Unplayable)", scopeCond);
  ```
- 仍然排除 Unplayable / 打不出去的牌；仍然保留范围筛选和「池空就整条跳过」的防卡死保护。
- 自己选 / 随机 / 全部三条分支共用同一份 `replayCond`，并且原本就是
  `__replayCard.BaseReplayCount += timesExpr;`，所以第一次已有重放后再触发会继续增加次数。
- 更新生成注释，并同步修改 4 条旧自检的断言（不再要求出现 `GetEnchantedReplayCount() < 1`）。

以 `tiezhanbo.json` 的 `QwddqPower4` 为例，修复后生成池为：

```csharp
base.Owner.Player.PlayerCombatState.AllCards
    .Where(c => (!c.Keywords.Contains(CardKeyword.Unplayable)) && (… KEYWORD_1 的牌 …))
```

触发时对池里每张牌执行 `__replayCard.BaseReplayCount += 1;`，已有重放的牌也会继续增加。

## 验证

- 用 `tiezhanbo.json` 的 `QwddqPower4` 重新生成 `QwddqPower4.cs`：
  候选池已没有 `GetEnchantedReplayCount() < 1`，只剩 `!Unplayable` + 牌范围条件；
  赋值仍为 `BaseReplayCount += 1`；整套生成工程 `dotnet build` **0 错误**。
- 开发版 `--uicheck`：**5420 PASS / 0 FAIL**（修改的 4 条重放断言 + 其他全量自检均通过）。
- **未在游戏内实际跑一轮验证这次重放叠加**；本次是源码定位、生成源码确认和工程编译验证。

## 生效方式

更新到 V0.3.269 → 打开 `tiezhanbo.json` → **重新生成工程 → 构建 + 安装**。
改的是生成的 `cs/Powers/QwddqPower4.cs`，不用改 JSON 配置。

## 版本

```text
V0.3.269
```

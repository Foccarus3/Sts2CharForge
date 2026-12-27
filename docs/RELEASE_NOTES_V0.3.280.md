# V0.3.280 — 卡牌页新增「衍生卡」勾选：无色 + 衍生改放角色卡池，不注入无色池

## 新选项

「卡牌」页在「无色卡」下面新增勾选框：

> **衍生卡（与无色卡同时勾选时：不注入无色池，改放角色卡池）**

对应 `CardSpec.IsDerivedCard`（旧存档默认 false，不影响旧 profile）。

### 归属规则

| 无色卡 | 衍生卡 | 实际归属 | 卡框 / 卡面目录 |
|---|---|---|---|
| 否 | 否 | 本角色卡池 | 角色池 |
| 是 | 否 | 本体公共 `ColorlessCardPool`（`ModHelper.AddModelToPool`） | `colorless/` |
| 否 | 是 | 本角色卡池（单独勾衍生没有额外效果） | 角色池 |
| **是** | **是** | **本角色卡池，不登记进公共无色池** | **角色池** |

「衍生卡」只改**卡池归属 / 外观归属**，不抢「加入卡池」的原意：

- `InCardPool=true`：仍按角色卡池的 `GetUnlockedCards` 参与奖励 / 商店抽取；
- `InCardPool=false`：从角色卡池的 `FilterThroughEpochs` 排除，不参与奖励 / 商店；
  适合只由卡牌效果生成的衍生牌。
- 无色 + 衍生 + `InCardPool=false` 不再走 `ColorlessPoolFilter`（因为不在无色池），
  而是作为普通角色池排除项；同时仍会生成 `ForgeCompendium` 解锁补丁，百科可查看。

## 实现

- `CardSpec` 新增 `IsDerivedCard`，并新增 `[JsonIgnore] UsesColorlessPool => IsColorless && !IsDerivedCard`；
  `IsColorless` / `IsDerivedCard` 变更时会通知 `Display` / `UsesColorlessPool`。
- `CSharpCodeGen.CardPoolSource` 改用 `UsesColorlessPool`：
  无色 + 衍生卡会进入角色 `GenerateAllCards()`，并且 `InCardPool=false` 时正确进入
  `FilterThroughEpochs` 的排除列表。
- `PatchesGen.ModEntrySource` 只给 `UsesColorlessPool` 的卡写无色池登记；无色 + 衍生不会调用
  `AddModelToPool(__colorlessPool, ...)`。
- `ColorlessPoolFilterGen` 的无色过滤只针对真正的无色池卡，衍生改池的卡不再影响无色池过滤。
- `ArtGenerator` 的卡面 / atlas 目录改用 `UsesColorlessPool`：
  无色 + 衍生写进本角色池目录（如 `images/packed/card_portraits/<角色>/`），不再写入 `colorless/`，
  与 `CardModel.Pool.Title` 一致。
- `ProfileValidator`：无色 + 衍生的卡不再套用“无色卡框 / 无色池”的提示和稀有度限制，
  改为说明已改走角色池；普通无色卡原校验不变。
- `ProjectRecovery`：这类无色 + 衍生不在 `ModEntry` 的无色池登记里可认，所以卡类顶部发两个稳定标记
  `// CET:DerivedCard=1`、`// CET:ColorlessCard=1`，打开已有工程时两个勾都能还原；
  `InCardPool` 仍按角色池的排除列表恢复。

## 验证

- `--uicheck`：**5485 PASS / 0 FAIL**。
  - 新增断言：无色 + 衍生进角色 `GenerateAllCards()`、不进 `ModEntry` 的无色池登记；
  - `InCardPool=true` 不被角色池排除 / `false` 被排除；`ColorlessPoolFilterGen.Needs` 对衍生无色为 false；
  - 仍生成百科补丁；校验器提示新语义；生成 → 恢复后 `IsColorless / IsDerivedCard / InCardPool` 都保留；
  - 生成工程里的卡面写角色池目录，不写 `colorless/`。
- 实际用 `IsColorless=true, IsDerivedCard=true, InCardPool=false` 的测试卡生成工程，确认：
  - `ModEntry.cs` 无该卡的无色池登记；
  - 角色 CardPool 的 `GenerateAllCards()` 有该卡，`FilterThroughEpochs` 里也排除它；
  - 卡面在 `images/packed/card_portraits/seven/seven_derived_probe280.png`；
  - `ProjectRecovery.FromProject` 还原 `IsColorless=True / IsDerivedCard=True / InCardPool=False`；
  - `dotnet build` 通过（0 error）。
- 未在游戏里实际切页点击新勾选框 / 未运行实际战斗，本轮验证为 uicheck、生成源码与测试工程编译。

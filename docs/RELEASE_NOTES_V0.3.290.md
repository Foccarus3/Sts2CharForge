# V0.3.290 — 更正「衍生卡」：登记进本体衍生池 TokenCardPool，使用无色牌样式

## 这次更正

V0.3.280 按当时的口径，把同时勾选「无色卡」+「衍生卡」的牌放进了角色自己的卡池。
现在按更正后的需求改为：

- **衍生卡一律登记进本体的衍生池 `TokenCardPool`**（通过 `ModHelper.AddModelToPool`，
  在游戏初始化之前登记）；
- 该池自带 `card_frame_colorless` 卡框、`colorless` 能量图标、白色牌堆底色，
  所以衍生牌**自动是无色牌样式**；
- 衍生牌**不进入**角色卡池，也**不进入**本体的公共无色池。

## 归属规则

| 无色卡 | 衍生卡 | 实际归属 | 卡框 / 能量图标 | 卡面 / atlas 目录 |
|---|---|---|---|---|
| 否 | 否 | 本角色卡池 | 角色卡池那套（可自定义） | 本角色池目录 |
| 是 | 否 | 本体 `ColorlessCardPool` | 本体无色样式 | `colorless/` |
| 否 | 是 | **本体 `TokenCardPool`** | **本体无色样式** | **`token/`** |
| 是 | 是 | **本体 `TokenCardPool`（衍生优先，不再登记无色池）** | **本体无色样式** | **`token/`** |

说明：

- `IsColorless` 这个勾仍会保存 / 恢复（同时勾选时），但它不再改变衍生卡的归属。
- 衍生卡的「加入卡池」勾也会保存 / 恢复，但**不再影响角色奖励 / 商店**：
  衍生牌不在角色卡池里，不会出现在角色的战斗奖励或商店货架上。
- 稀有度保持用户原来的设置，**不会自动改成 `Token`**。
  本体的卡牌图鉴没有单独的 Token 筛选：角色筛选只认角色池、无色筛选只认
  `ColorlessCardPool`、杂项筛选按稀有度。因此衍生牌移出角色池后，不会出现在
  角色筛选里；若没有把稀有度设为 `Token` 等特殊档，也不会出现在杂项筛选里。
  这不影响它由卡牌效果 / 初始牌组生成或加入。

## 生成器实现

- `CardSpec` 新增只读判定 `UsesDerivedPool => IsDerivedCard`；
  `UsesColorlessPool` 继续是 `IsColorless && !IsDerivedCard`，所以两者互斥、衍生优先。
- `PatchesGen.ModEntrySource` 生成 `TokenCardPool` 的 `AddModelToPool` 登记块：
  ```csharp
  var __tokenPool = typeof(MegaCrit.Sts2.Core.Models.CardPools.TokenCardPool);
  ...
  ModHelper.AddModelToPool(__tokenPool, __t<卡类>);
  ```
  不再把这类卡写进 `ColorlessCardPool`。普通无色卡仍按原逻辑登记。
- `CSharpCodeGen`：
  - `CardPoolSource` 的角色池成员表、`FilterThroughEpochs` 都不再包含衍生卡；
  - 卡牌源码显式写
    `VisualCardPool => ModelDb.CardPool<TokenCardPool>()`。
    即使它同时是诅咒或先古卡、且设了自定义特殊卡框，也固定为衍生池的无色样式。
- `ArtGenerator` 把衍生卡的 PNG / atlas `.tres` 写到 `token/` 目录，供本体按
  `CardModel.Pool.Title == "token"` 加载。
- 奖励 / 商店统计改为只统计真正留在角色池且可获得的牌：
  无色卡、衍生卡、诅咒 / 先古 / 状态都不再计入「奖励至少 3 张」或角色货架检查。
  这同时修正了以前无色卡被误算进角色奖励池的问题。
- 卡牌页文案：
  - 「无色卡」说明同时勾选衍生卡时以衍生卡为准；
  - 「衍生卡」改为“登记进本体衍生池；使用无色牌样式，不进角色卡池”；
  - 「加入卡池」补充说明它不影响无色卡 / 衍生卡的归属。
- 校验器提示改为新语义；工程恢复：
  - 继续用卡类顶部标记恢复 `IsDerivedCard` / `IsColorless`；
  - 新增 `CET:InCardPool=0` 标记，保证衍生卡移出角色池排除表后，
    `InCardPool=false` 的勾状态仍能往返；
  - 额外扫描 `ModEntry.cs` 的 `__tokenPool` 登记作为恢复 `IsDerivedCard` 的第二层保险。

## 验证

- `--uicheck`：**5529 PASS / 0 FAIL**（上一版基线 5521）。
  新增 / 更新断言覆盖：
  - 衍生卡不进角色池，`ModEntry` 登记进 `TokenCardPool`，不登记进无色池；
  - 单勾衍生与「无色 + 衍生」都固定 `VisualCardPool = TokenCardPool`；
  - `加入卡池=true/false` 都不影响角色奖励 / 商店统计；
  - 卡面与 atlas 写入 `token/`，不写进角色池或 `colorless/`；
  - `CET:InCardPool=0` 标记及工程恢复后两个勾与 `InCardPool` 都在；
  - 无色卡、衍生卡不帮角色奖励池凑「至少 3 张」，衍生 Basic 攻击不再误报商店缺 Attack。
- 用示例配置生成含「纯衍生」和「无色 + 衍生」两张牌的测试工程：
  - 角色 `CardPool` 的成员表与 `FilterThroughEpochs` 都没有这两张衍生卡；
  - `ModEntry.cs` 只有 `TokenCardPool` 登记，没有 `ColorlessCardPool` 登记；
  - 两张卡的源码都有 `VisualCardPool => ModelDb.CardPool<TokenCardPool>()`；
  - 素材位于 `images/packed/card_portraits/token/`；
  - 生成的工程 `dotnet build` **0 警告 / 0 错误**。
- 未在游戏内实机复测（本机没有带衍生牌的用户存档）；本轮验证为全量自检、
  生成工程源码检查与生成工程编译。

## 更新后

1. 关闭并重新打开 Sts2CharForge，确认版本 **V0.3.290**。
2. 打开原存档，到「卡牌」页确认需要作衍生牌的卡勾着「衍生卡」。
3. 「① 生成工程」→「② 一键构建 + 安装」→ 重启游戏。
4. 之前由 V0.3.280 生成的旧工程不用手改：打开工程恢复时标记会把衍生卡识别回来，
   重新生成即会改为 `TokenCardPool` 登记，并把卡面移动到 `token/` 目录。

不需要修改 JSON；插件目录未改动、未上传。

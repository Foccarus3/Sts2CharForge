# V0.3.271 — 选牌来源 / 筛选 / 目的地 / 稀有度 改为勾选多选（含锻造同步）

按用户确认的规则：

- 只多选 **选牌来源、筛选、目的地**；选牌方式、取卡方式仍保持单选（自己选 / 随机 / 全选、指定卡 / 按范围随机 互斥）。
- 目的地多选：**每个勾选的牌堆各放一份**（总数量按勾选数倍增）。
- 筛选拆成 **筛选范围** + **筛选类型** 两条，各可多选；同组内 OR，两组之间 AND。
- 卡牌、遗物、药水、自定义状态触发器和锻造共享这些字段与编辑器。

## 一、选牌来源 `SelectPile` 改为多选

覆盖 **9 个选牌类效果**：

`ExhaustCard`（消耗卡牌）、`DiscardCard`（丢弃卡牌）、`TransformCard`（变化卡牌）、
`UpgradeCard`（升级卡牌）、`GiveKeyword`（给予卡牌关键词）、`CopyCard`（复制卡牌）、
`ReplayCard`（重放卡牌）、`TurnEndPlay`（回合结束时自动打出）、`PlaceCard`（放置卡牌）。

- UI：原来的单选下拉改为 `CheckListComboBox`；选项：所有牌堆（互斥）/ 抽牌堆 / 手牌 / 弃牌堆 / 消耗牌堆 / 抽牌堆顶。
- `SelectPile` 用逗号存多个来源（沿用「打出指定牌」的格式）。多个来源做并集、去重（OR），可同时含「抽牌堆顶」。
- 自己选：单普通牌堆仍走原来的 `FromHand` / `FromCombatPile`（旧输出逐字不变）；
  多来源或「所有牌堆 / 抽牌堆顶」走 `CardSelectCmd.FromSimpleGrid`，显示合并后的候选。
- 随机 / 全部 / 牌顶分支使用同一个并集候选池。
- 原先校验器拦下的「全部牌堆 + 自己选」改为合法（FromSimpleGrid）。
- `PlayDesignatedCard` 原来就是多选，本次不动。

## 二、拆成「筛选范围」+「筛选类型」两条多选

底层仍使用原来的 `SpawnFilter` 字段（换行分隔多个 Id），并新增 UI 映射
`SpawnFilterScopes` / `SpawnFilterTypes`，两者改一边不会覆盖另一边：

- **筛选范围**：本体关键词（保留 / 消耗 / 虚无等）、自定义关键词、标签、卡牌组。
- **筛选类型**：攻击 / 技能 / 能力 / 诅咒 / 状态 / 任务。
- 规则：筛选范围组内 OR；筛选类型组内 OR；两组都选了则 AND。

覆盖所有使用「范围限定 / 范围界定」的效果：

- 选出「变成什么」的池：`GenerateCard`、`TransformCard`、`AddCardGlobal`、`TransformCardGlobal`。
- 选牌时筛来源牌：`ExhaustCard`、`DiscardCard`、`UpgradeCard`、`GiveKeyword`、`CopyCard`、`ReplayCard`、
  `TurnEndPlay`、`PlaceCard`、`TakeFromDraw`、`TakeFromDiscard`、`TakeFromExhaust`、`Scry`、`CostDown`。

另外，「变化哪些牌」自己的 `TransformPick` 也拆为 `TransformPickScopes` / `TransformPickTypes`
（同样组内 OR、两组 AND），覆盖 `TransformCard`。

- 生成池（`SpawnPoolExpr`）多选时：先并集各单项候选池，再套组合谓词；
  自定义组 / 标签 / 关键词仍按生成期名单展开。
- `CostDownPower` 的 Matches 现在保存多个类型、多个 ModelId 和多个本体关键词，按两组 AND 匹配。
- 旧存档的单值 `SpawnFilter` / `TransformPick` 兼容。
- CET 标记里的换行过滤串改为 URL 编码；`CET:ChangePick=` 同样处理，注释行不会被换行拆坏。

## 三、目的地多选（每个目的地一份）

- **生成卡牌** `SpawnTo`：手牌 / 抽牌堆 / 弃牌堆 / 消耗牌堆 可多选。每个勾选牌堆各按数值生成一份（总生成数 = 数值 × 勾选数）。
- **放置卡牌** `PlaceTo`：手牌 / 抽牌堆底 / 弃牌堆 / 消耗牌堆 / 牌顶 可多选。
  原牌移到第一个勾选的目的地；其余目的地用 `CreateClone()` 各复制同一张牌再入堆。
- **复制卡牌** `PlaceTo`：同上；每个勾选牌堆各得完整的复制份数（总份数 = 份数 × 勾选数）。
- 数值 0 的「这张牌自己」同理：第一份移动原牌，额外目的地用 `CreateClone()`。
- `SpawnTo` / `PlaceTo` 用逗号存多个 Id。

## 四、稀有度 `SpawnRarity` 改为多选

- 选项：不限（互斥）/ 普通 / 罕见 / 稀有，可多选。
- 组内 OR：`Common` 或 `Rare` 都保留；仍与筛选范围 / 筛选类型 AND。
- 影响 `GenerateCard`、`TransformCard`、`AddCardGlobal`、`TransformCardGlobal` 的随机池。

## 五、仍保持单选（按确认的规则）

- **选牌方式** `CardPick`：自己选 / 随机 / 全选。
- **取卡方式** `SpawnPick`：指定卡 / 按范围随机。
- 其它数值 / 张数 / 选取范围数字 / 刮削条件等不在此次多选范围。

## 六、锻造同步

- 锻造【效果】模块复用 `EffectCommon`，因此新的多选来源 / 筛选范围 / 筛选类型 / 目的地 / 稀有度都会出现在锻造页。
- `ForgeEffectBridge` 的 `SelectPile` / `PlaceTo` / `SpawnTo` 改为按逗号串读回，`SpawnFilter` 保留换行串；
  侧栏修改仍写回 `ForgeNodeSpec.Fields`。
- `ForgeGraphGen.EmitCardPick` 的 Exhaust / Discard / Upgrade：多来源自己选走 `FromSimpleGrid`，
  `GraphAllPickExpr` / `GraphRandomPickExpr` 支持并集和 All。
- 锻造的变化 / 复制：多来源自己选走 `FromSimpleGrid`；复制多目的地改走卡牌链同一份 `EmitCopyCardPublic`（带 choice context）。
- 锻造 GenerateCard 多目的地走同一份 `EmitGenerateCard`；固定卡 / 随机卡均按目的地各生成一份。
- 锻造 CostDown / PlaceCard / GiveKeyword / ReplayCard 复用更新后的同一份发射器。

## 七、改了哪些文件

- `src/Sts2CharForge.App/App.xaml`：来源、目的地、筛选范围/筛选类型、稀有度改 `CheckListComboBox`；保留选牌方式/取卡方式的原生单选 ComboBox；更新文案提示。
- `src/Sts2CharForge.App/MainWindow.xaml.cs`：新多选候选属性；更新及新增自检（含锻造字段、多来源/筛选/目的地断言）。
- `src/Sts2CharForge.Core/Profile/Profile.cs`：`SpawnFilterScopes/Types`、`TransformPickScopes/Types` 映射；`SelectPile` / `SpawnTo` / `PlaceTo` / `SpawnRarity` 多值规范化。
- `src/Sts2CharForge.Core/Effects/EffectCatalog.cs`：多值拆分 / 合并 helper、多选候选、多语言显示（来源、目的地、范围、稀有度）。
- `src/Sts2CharForge.Core/Generation/CSharpCodeGen.cs`：并集来源与 FromSimpleGrid、组合筛选谓词与生成池、多目的地（Generate / Place / Copy / 复制自己）、CostDown 多筛选、CET 标记与 Pile 标记。
- `src/Sts2CharForge.Core/Generation/CustomPowerGen.cs`：自定义状态触发器里的升级 / 消耗 / 丢弃来源和筛选同步多选。
- `src/Sts2CharForge.Core/Generation/ForgeGraphGen.cs`：锻造选牌、变化、复制、生成、随机池的来源/目的地多选。
- `src/Sts2CharForge.Core/Generation/ForgeEffectBridge.cs`：节点字段多值读回 / 写回。
- `src/Sts2CharForge.Core/Generation/ProfileValidator.cs`：多来源校验、组合筛选校验、多目的地提示、稀有度多值、移除过时的 All+Chosen 错误。
- `src/Sts2CharForge.Core/Generation/LocalizationGen.cs`：目的地 / 范围 / 来源的多值文案。
- `src/Sts2CharForge.Core/Generation/ProjectRecovery.cs`：接收新 Pile / SpawnFilter / SpawnTo / PlaceTo / SpawnRarity 标记并 URL 解码筛选串。
- `src/Sts2CharForge.Core/Effects/PowerTriggerCatalog.cs`：多来源显示。

## 八、验证

- `dotnet build src/Sts2CharForge.App/Sts2CharForge.App.csproj -c Release`：0 错误。
- `--uicheck`：**5444 PASS / 0 FAIL**，新增了来源 / 范围 / 类型 / 目的地 / 稀有度 / 锻造字段和界面纵序的多选自检。
- 用合成角色卡实际生成并 `dotnet build`：多来源消耗/丢弃/升级/重放/给词、复制/放置/变化/生成多目的地/多稀有度等 12 张探针卡全部编译通过。
- 用合成锻造图 11 个多选场景生成并 `dotnet build`：全部通过。
- 用合成自定义状态触发的升级 / 消耗 / 丢弃 / 重放多选场景生成并 `dotnet build`：通过。
- 未在游戏内实际逐张点选验证本轮所有多选组合；以上为界面自检、源码检查与生成编译验证。

## 已知限制（如实记录）

- 从**生成出来的工程源码**做「灾难恢复」时，`GenerateCard` 多目的地会被回读成一条多目的地效果 + 一条额外的单目的地效果（多出一份）；多选来源 / 筛选 / 目标在大多数其它路径可恢复。正常的保存 JSON → 生成 → 构建 → 安装不受影响。
- `CostDown` 的新多筛选运行时逻辑生效，但现有从源码回读仍会把筛选留空 / 该行列入 Unparsed（原本的源码恢复就不完整）。

## 版本

```text
V0.3.271
```

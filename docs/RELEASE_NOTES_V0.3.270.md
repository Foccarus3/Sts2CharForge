# V0.3.270 — 放置卡牌加「范围限定」（含锻造同步）+ 效果种类可搜索

## 用户要求

1. 「放置卡牌」增加范围限定，位置在选牌方式下面、从哪里选牌上面：

   ```text
   选牌方式    [下拉]
   范围限定    [下拉]
   从哪里选牌  [下拉]
   ```

2. 给「效果种类」加搜索功能。
3. 同步锻造页的【效果】模块（不是只改卡牌页）。

## 放置卡牌的范围限定

- 新增 `EffectSpec.ShowPlaceCardScopeFilter`（仅 `PlaceCard` 为真），并让
  `EffectFieldPolicy.UsesCardScopeFilter("PlaceCard")` 为真。
- 共用原有的 `SpawnFilter` 字段和同一个范围候选表：不限 / 攻击 / 技能 / 能力 /
  诅咒 / 状态 / 任务 / 自定义关键词组 / 卡牌组。
- `App.xaml` 的 `EffectCommon` 里，把原来 `Grid.Row=13` 的「选牌方式」包进一个竖排
  StackPanel，并在它下面、原 `Grid.Row=14`「从哪里选牌」之前插入新的「范围限定」行。
  通用「范围界定（哪些牌能选）」在 `PlaceCard` 时收起，避免重复两行。
- 生成端其实早就在 `EmitPlaceCard` 里套了 `CardScopeFiltered` / `CardScopePredicate`，
  但 `UsesCardScopeFilter` 没把 `PlaceCard` 算进去，导致 `HasCardScope` 永远为 false、范围永远不生效；
  现在真正接通，自己选 / 随机 / 全部 / 牌顶四条路都按范围筛：

  ```csharp
  // 自己选 → CardSelectCmd 的 filter
  c => c.Type == CardType.Attack
  // 随机 / 牌顶 → 从过滤后的池子取
  ...PileType.Draw.GetPile(base.Owner).Cards.Where(c => c.Type == CardType.Attack)
  ```

- `CardScopeSelfOnly` / 校验提示同步：`PlaceCard` 数值 0（放这张牌自己）时不挑牌，
  填了范围限定会明确提示不生效，要填数值 1 以上。
- 生成 → 工程恢复：`EmitPlaceCard` 在 `SelfContainedMarker` 之前补写 `CardScopeMarker` 的
  `CET:SpawnFilter=...`（带 `CET:Kind=PlaceCard`），所以从生成工程恢复不会丢范围限定。
- `UsesScopeCardId` 暂不对 `PlaceCard` 开放，避免把通用的「只对这张卡（指定）」那一行
  也意外带出来；本轮只加用户要的「范围限定」。

## 同步锻造

- 锻造【效果】模块本来就复用卡牌页的 `EffectEditorForge` → `EffectCommon`（同一个 EffectSpec），
  所以新位置的范围限定和搜索框会一起出现。
- `ForgeCanvas.EffectFieldVisibleForCheck` 的 `SpawnFilter` 走同一份
  `EffectFieldPolicy.UsesCardScopeFilter`，现在对 `PlaceCard` 也是可显示。
- 节点字段 ↔ `EffectSpec`：`ForgeEffectBridge` 的 `SpawnFilter` 读取 / 写回本来就通用；
  新增测试确认在锻造图【效果】模块选范围限定会写回节点的 `SpawnFilter`，也能从节点字段读回。
- 锻造生成端 `ForgeGraphGen` 的 `PlaceCard` 走同一个 `CSharpCodeGen.EmitPlaceCardPublic`。
  实测生成（范围=攻击、从抽牌堆随机拿 2 张放到手牌）：

  ```csharp
  __fgPlayer.RunState.Rng.CombatCardSelection.NextItem(
      PileType.Draw.GetPile(__fgPlayer).Cards.Where(c => c.Type == CardType.Attack))
  ```

## 效果种类搜索

- 卡牌 / 遗物 / 药水 / 锻造共用的 `EffectCommon` 里，效果种类 `ComboBox` 改为
  `SearchComboBox`（与目标卡 / 增益减益同一件已用的自绘控件）。
- 自定义状态页外层的 `PowerKinds` 收窄下拉同样改为 `SearchComboBox`。
- `SearchPath="Display"`、`SelectedValuePath="Kind"`、`SelectedValue="{Binding Kind}"`：
  点击后直接打字（如「重放」「抽牌」「治疗」）会按包含忽略大小写过滤，回车或点选项才写回。
- 相关旧自检里的 `ComboBox` 查找 / Items.Count 断言随之改为 `SearchComboBox`
  （包括「卡牌页效果种类全量 Kinds」「状态页全量下拉要收起」两条旧的可见性测试）。

## 验证

- `dotnet build src/Sts2CharForge.App/Sts2CharForge.App.csproj -c Release`：0 错误。
- `--uicheck`：**5432 PASS / 0 FAIL**。其中新增 / 覆盖：
  - 放置卡牌范围限定在生成中的 filter（自己选 / 随机）与 `PlaceCard` 专属显隐；
  - UI 纵序「选牌方式 → 范围限定 → 从哪里选牌」；
  - 生成 → 工程恢复后 `SpawnFilter` 仍在；
  - 数值 0 自放时范围限定提示；
  - 锻造显隐、节点字段读写、锻造生成源码带 `.Where(攻击)`；
  - 效果种类搜索框全量 Kinds、输入「重放」过滤后数量减少且提示文字都含关键词、清空恢复全量。
- **未在游戏内实际放牌 / 锻造过一遍**；上述是工程编译、自检和生成源码验证。

## 版本

```text
V0.3.270
```

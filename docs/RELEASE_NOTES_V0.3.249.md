# V0.3.249 — 先古遗物「海玻璃」补上模组角色专属标题本地化

## 用户报告

> 先古遗物海玻璃有注入对应模组角色吗？

## 真因

生成器原来的 `ModelDb.AllCharacters` 后缀补丁会把模组角色追加进角色总表，所以本体
`Orobas` 的 `SeaGlassOptions` 会枚举到模组角色，`GenerateInitialOptions` 里选的
`characterModel` 也可能落到模组角色，`SeaGlass` 随后读取该角色自己的 `Character.CardPool`。
**角色总表和卡池是通的。**

但 `SeaGlass.Title` 在 `CharacterId` 有值时会找
`SEA_GLASS.<Character.Id.Entry>.title`（`SeaGlass.cs`）；官方只提供了六个官方角色的标题，
生成器的 `relics.json` 里没有任何 `SEA_GLASS.*` 键。
这个键缺失时 `LocTable.GetRawText` 会抛 `LocException`，所以模组角色的海玻璃选项虽然会被枚举到，
显示标题时却会报缺键。

## 改法

`LocalizationGen.RelicsJson` 固定为当前模组角色补一条：

```json
"SEA_GLASS.<模组角色 CharEntry>.title": "海玻璃·<角色显示名>"
```

例如示例角色「七」生成的是：

```json
"SEA_GLASS.SEVEN.title": "海玻璃·七",
```

只影响生成工程自己的 `relics.json`，不改本体的六个官方角色标题。角色的
`CardPool` 早就通过 `CharacterModel.CardPool` 指向模组卡池，所以海玻璃抽牌也会走模组卡池。

## 验证

- 开发版 `--uicheck`：**5366 PASS / 0 FAIL**；
- 新增 `V0.3.249` 自检：生成的角色 `relics.json` 包含对应 `SEA_GLASS.<角色>.title`；
- 单独探针：`SEA_GLASS.SEVEN.title` → `海玻璃·七`；
- 未在游戏内实际进入欧洛巴斯事件验证。

## 生效方式

更新到 V0.3.249 后需要**重新生成工程 → 构建 + 安装**；
只更新生成器不会改旧工程里的本地化文件。

## 版本

```text
V0.3.249
```

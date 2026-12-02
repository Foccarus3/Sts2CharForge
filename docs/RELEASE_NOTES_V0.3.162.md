# V0.3.162 — 先古之牙换牌：原本的卡没了、替换的卡也没给

用户报（附 `godot2026-12-01T22.41.01.log` + `TenshiMod.json`）：

> 先古牙齿替换卡牌：原本的卡没了，也没给替换的卡

## 一、真因：局外牌组换牌用了**战斗内**那套 `CardCmd.Transform`

「古老牙齿 ArchaicTooth」那条补丁（V0.2.263 起）在 `AfterObtained` 里这么做：

```csharp
CardModel ancient = tooth.Owner.RunState.CreateCard<TenshiAncient2>(tooth.Owner);
if (starter.IsUpgraded) CardCmd.Upgrade(ancient);
await CardCmd.Transform(starter, ancient);   // ← 问题在这
```

`CardCmd.Transform(旧牌, 新牌)` 是**战斗内**换牌用的：它按「旧牌所在的那一摞」把新牌塞回去。
而先古之牙是在**局外牌组**上换牌 —— 旧牌那一摞不是战斗牌堆，`Transform` 把旧牌摘掉之后，
新牌没能落进牌组：**原来的卡消失、替换的卡也没出现**（正好是用户看到的现象）。

## 二、改法

改用牌组那套明确的 API，而且**先加新卡、再删旧卡**：

```csharp
CardModel ancient = tooth.Owner.RunState.CreateCard<TenshiAncient2>(tooth.Owner);
if (starter.IsUpgraded) CardCmd.Upgrade(ancient);
await CardPileCmd.Add(ancient, PileType.Deck);      // 先把先古卡加进牌组
await CardPileCmd.RemoveFromDeck(starter);           // 再把原来那张初始卡移出牌组
```

顺序不能反：先删再加时，加牌那一步一旦失败就是「旧的没了新的也没给」—— 正是这次遇到的情况；
现在的顺序即使在极端情况下最坏也只是「多一张」，不会少一张。

（`PileType.Deck` + `CardPileCmd.Add` / `RemoveFromDeck` 就是「加卡进牌组 / 删除卡牌（全局）」那两个效果用的同一套 API，生成的工程里已验证。）

## 三、验证

`--uicheck` 新增 2 条断言（另 1 条旧断言跟着新代码更新）：

| 断言 | 结果 |
|---|---|
| 古老牙齿换牌改用牌组 API（`CardPileCmd.Add(ancient, PileType.Deck)` + `RemoveFromDeck(starter)`），不再用战斗内的 `CardCmd.Transform` | 通过 |
| 顺序是「先加新卡、再删旧卡」 | 通过 |

```text
V0.3.162 开发版 --uicheck：5102 PASS / 0 FAIL
```

另外用一份最小存档（初始卡「打击」+ 先古卡勾「替换古老牙齿所替换的初始卡牌」）真生成并 `dotnet build`：
**0 错误**，生成出来的就是上面那段。

## 四、影响范围

- 只改「古老牙齿」这条补丁；「尘封魔典」「欧洛巴斯之触」两条没动（它们分别用 `AncientCard` 赋值 / `RelicCmd.Replace`，本来就是对的）。
- 已经拿到过牙齿、牌没了的存档：那张卡已经不在牌组里了，这版补丁只在**拿到牙齿那一刻**生效 —— 想找回那张卡需要读档到拿牙齿之前，或者用「添加卡牌（全局）」手动补回来。

## 版本

```text
V0.3.162
```

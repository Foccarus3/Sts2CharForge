# V0.3.146 — 「生成卡牌 → 生成到弃牌堆」打出来却留在手牌里

## 一、问题（用户报）

> 这里填 3 张生成粘液放入弃牌堆，但是他游玩的时候只会出现在手牌里。

卡「SevenCrush」：效果「生成卡牌」数值 3、目标卡 = 粘液、**生成到 = 弃牌堆**，
存档摘要也写着「放入弃牌堆」——但游戏里打出来那 3 张**全在手牌**，弃牌堆里没有。

## 二、真因

「生成到」不是手牌时，生成端走的还是**带预览**的那条 API：

```csharp
await CardPileCmd.AddToCombatAndPreview<粘液>(base.Owner.Creature, PileType.Discard, 3, base.Owner);
```

`AddToCombatAndPreview` 是「**加进战斗 + 播一次加牌预览**」。它内部把牌加进指定牌堆之后，
还会走一遍 `CardCmd.PreviewCardPileAdd`（预览动画）—— 我们这样调用（target = 玩家自己的 Creature、
creator = 玩家）时，预览那一步把牌**摆到手牌上并且留在了那里**，于是「生成到弃牌堆」实际变成「生成到手牌」。

本体怪物往弃牌堆塞状态牌时（例如 `LeafSlimeM` 的粘液射击，IL 里就是
`AddToCombatAndPreview(targets, PileType.Discard, 2, creator: null, position: 1)`）creator 传的是 `null`，
所以它没踩到这个坑。

## 三、改法

**手牌（默认档）一个字都不改**，仍然走 `AddToCombatAndPreview`（那里正需要预览动画）。
**其它三摞**改成明确落堆的那条路（和「附加处理」分支、复制 / 变化 / 拿牌那些效果用的是同一个 API）：

```csharp
// 非手牌：先建实例、再直接放进弃牌堆（不走带预览的 AddToCombatAndPreview —— 那会让牌留在手牌里）
for (int __genIdx = 0; __genIdx < 3; __genIdx++) {
    CardModel __gen = base.Owner.Creature.CombatState.CreateCard(ModelDb.Card<HakuyaTiraCard11>(), base.Owner);
    await CardPileCmd.AddGeneratedCardToCombat(__gen, PileType.Discard, base.Owner);
}
```

- 抽牌堆 / 弃牌堆 / 消耗牌堆三档全部改成这个写法（`PileType.Draw / Discard / Exhaust`）；
- 状态（自定义状态触发器）那条链里 `base.Owner` 是 **Creature**，所以建实例 / 落堆用的是
  `base.Owner.Player`（否则 `CreateCard` 收到 Creature 会 CS1503，生成端已按链分开传）；
- 走了这条路就没有「加牌预览动画」了 —— 换来的是**牌真的在指定牌堆里**。

## 四、验证

`--uicheck` 新增 / 改写了 5 条断言：

| 断言 | 结果 |
|---|---|
| 生成到弃牌堆 → `CreateCard` + `AddGeneratedCardToCombat(PileType.Discard)`，不再用带预览的 API | 通过 |
| 生成到抽牌堆 → `PileType.Draw` 同理 | 通过 |
| 生成到消耗牌堆（原来那条断言）→ 同样改成明确落堆 | 通过 |
| （红线）生成到 = 手牌（默认档）还是原来的 `AddToCombatAndPreview`，一个字都没变 | 通过 |
| 状态链里「生成到弃牌堆」用 `base.Owner.Player`（不会把 Creature 传给 `CreateCard`） | 通过 |

```text
V0.3.146 开发版 --uicheck：5035 PASS / 0 FAIL
```

另外真生成了一份工程（卡牌链：弃牌堆 / 抽牌堆 / 手牌各一条 + 状态链：弃牌堆），
`dotnet build`：**0 错误**。

## 五、用户这边

更新到 V0.3.146 → **重新「生成工程」并重新构建 mod**（改「生成到」这类选项必须重新生成，旧 DLL 里还是老代码）。

- 「生成卡牌 → 生成到 = 弃牌堆 / 抽牌堆 / 消耗牌堆」现在会直接落在那一摞；
- 只选「手牌」的卡不受影响（生成文本和以前完全一样）。

## 版本

```text
V0.3.146
```

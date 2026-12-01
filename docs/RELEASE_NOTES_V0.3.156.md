# V0.3.156 — 自定义状态里补上「重放卡牌」

用户问：

> 自定义状态的效果种类中没有重放卡牌的选项吗

## 一、以前为什么没有（而且那条理由是错的）

「重放卡牌」之前被列在 `NeedsCardPlayContext`（= 「要打出这张牌那一刻的上下文」）里，
所以状态编辑器的效果下拉（`PowerKinds`）把它筛掉了，生成端也只会写一行「用不了」。

查了一遍本体自己的写法 —— **这个理由不成立**：重放做的事就是

```csharp
card.BaseReplayCount += N;   // 本体：重放 N 次 = 打出去时连着打 N+1 次
```

选牌 + 改这个字段，只要 `choiceContext` + 玩家。本体自己就在状态钩子里这么干
（HiddenGem 附魔、剑圣 SwordSagePower 的 AfterPlayerTurnStart）。状态链两样都有
（没有 choiceContext 的钩子由 `EmitChoiceContextBootstrap` 造一个，玩家 = `base.Owner.Player`）。

## 二、改法

1. `PowerTriggerCatalog`：`ReplayCard` 从 `NeedsCardPlayContext` 挪进 `SupportedEffectKinds`
   → 状态编辑器的「效果种类」下拉里出现了（现在 66 种可用）。
2. `CustomPowerGen.EmitEffect` 补上 `case "ReplayCard"`：复用卡牌链的同一个发射器
   （`CardSelectCmd.FromHand / FromCombatPile` → `BaseReplayCount += N`），
   玩家取 `base.Owner.Player`、来源取状态自己。
3. **「取几张 = 全部」+ 数值 0 现在也生效**：以前 `IsInertZero` 把「数值 0」当「没力度」整条丢掉，
   而「全部」那一档根本不用张数。现在这一档照常生成（和 V0.3.155 的「给予卡牌关键词」同一套口径）。
4. 校验器：删掉「重放卡牌在自定义状态里用不了」那条（已经能用了），
   把 `ReplayCard` 补进「玩家侧效果」清单（挂在敌人身上的状态会读不到玩家 → 会照旧提示）。
5. 「复制卡牌 / 回合结束自动打出」**仍然不支持**（这两个真的要「打出的那张牌」本身），
   校验器照旧拦住，示例也从「重放」换成了「复制」。

生成出来的样子（状态触发时机里放「重放卡牌」）：

```csharp
List<CardModel> __replayPool = PileType.Hand.GetPile(base.Owner.Player).Cards
    .Where(c => !c.Keywords.Contains(CardKeyword.Unplayable) && c.GetEnchantedReplayCount() < 1).ToList();
if (__replayPool.Count > 0) {
    int __replayWant = Math.Min(1, __replayPool.Count);
    var __replayFrom = (await CardSelectCmd.FromHand(context: choiceContext, player: base.Owner.Player,
        prefs: new CardSelectorPrefs(base.SelectionScreenPrompt, __replayWant),
        filter: c => !c.Keywords.Contains(CardKeyword.Unplayable) && c.GetEnchantedReplayCount() < 1, source: this)).ToList();
    foreach (CardModel __replayCard in __replayFrom)
        __replayCard.BaseReplayCount += 1;
    if (__replayFrom.Count > 0) CardCmd.Preview(__replayFrom);
}
```

## 三、验证

`--uicheck` 新增 4 条断言（另外改了 5 条受影响的旧断言：可用种类数 65→66、
「需要上下文」的示例从重放换成复制、玩家侧清单补 ReplayCard 等）：

| 断言 | 结果 |
|---|---|
| 状态触发器支持「重放卡牌」，下拉里有它（不再在 `NeedsCardPlayContext` 里） | 通过 |
| 状态里「重放卡牌」真的生成（FromHand + `BaseReplayCount +=`，玩家取 `base.Owner.Player`） | 通过 |
| 「取几张 = 全部」+ 数值 0 照常生成（不再「张数 = 0 什么都不做」） | 通过 |
| 校验器不再说「重放卡牌在自定义状态里用不了」 | 通过 |

```text
V0.3.156 开发版 --uicheck：5082 PASS / 0 FAIL
```

另外真生成并 `dotnet build` 编译了一个「状态里两条重放（自己选 / 全部）」的工程：**0 错误**。

## 四、限制（照旧说清）

- 重放只能给**别的牌**加：自己这张牌的重放次数在本体里是 OnPlay 之前就算好的，改它没有作用（校验器有提示）。
- 候选池和本体一样先筛掉「打不出去的牌」和「已经有重放的牌」（`GetEnchantedReplayCount() < 1`）——
  不然会一次次累乘。
- 挂在**敌人身上**的状态用重放会读不到玩家（本体 `Creature.Player` = null）→ 校验器会给「玩家侧」警告。

## 版本

```text
V0.3.156
```

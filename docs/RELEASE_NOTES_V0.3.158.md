# V0.3.158 — 「生成卡牌时」填 0 没用，生成几张抽几张

用户报（触发时机 = 生成卡牌时，每累计几次触发 = 0，统计范围 = 本回合）：

> 填 0 好像没用，还是会生成几张抽几张

## 一、真因：我们自己的生成效果是**逐张**调单数入口，补丁根本收不到

「生成卡牌时 数值 0 = 一次生成行为只触发一次」的实现是：

1. 给 `CardPileCmd.AddGeneratedCardsToCombat`（**复数**入口）打前缀补丁，记下这一批的第一张；
2. 触发守卫：`if (!(GenBatch.IsFirstOfBatch(card) && GenBatch.FirstInBatch())) return;`

问题在**我们自己这条「生成卡牌」效果**：V0.3.146 为了让「生成到弃牌堆」真的落在弃牌堆，
改成「先 `CreateCard` 建实例，再**一张一张** `AddGeneratedCardToCombat`（**单数**入口）」：

```csharp
for (int __genIdx = 0; __genIdx < 3; __genIdx++) {
    CardModel __gen = ...CreateCard(...);
    await CardPileCmd.AddGeneratedCardToCombat(__gen, PileType.Discard, base.Owner);   // ← 单数
}
```

单数入口不进那个补丁 → 补丁的「这一批第一张」表里**一张都没记** →
`IsFirstOfBatch(card)` 对每张都返回 true（查不到就当「是第一次」，这是给「单张生成」留的默认）→
**每生成一张就触发一次**，于是「生成 3 张 = 触发 3 次 = 抽 3 张」。

## 二、改法

生成卡牌这一段现在也走 V0.3.151 那套**手动批**（`BeginBatch()` / `EndBatch()`）：

```csharp
SevenForgeGenBatch.BeginBatch();   // 这一批多张只算一次 // CET:BatchBegin=1
for (int __genIdx = 0; __genIdx < 3; __genIdx++) {
    ...
    await CardPileCmd.AddGeneratedCardToCombat(__gen, PileType.Discard, base.Owner);
}
SevenForgeGenBatch.EndBatch();     // CET:BatchEnd=1
```

- 「生成到**手牌**」那一档是 `AddToCombatAndPreview(…, 3, …)` **一次传 N 张**，也包在同一段批里；
- 「逐张循环」（非手牌 / 带附加处理 / 指定卡 / 随机范围）同样包住；
- **只在存档里真的有「生成卡牌时 数值 0」时才包** —— 没有这种触发时机的存档，生成文本一个字都不多（红线）。

这样批里第一张触发一次、其余被 `FirstInBatch()` 挡掉；批外（别的来源生成一张）照旧每次都触发。

## 三、验证

`--uicheck` 新增 3 条断言：

| 断言 | 结果 |
|---|---|
| 有「生成卡牌时 数值 0」时，逐张生成那段被 `BeginBatch/EndBatch` 包住 | 通过 |
| 「一次 N 张进手牌」那一档也包在同一段批里 | 通过 |
| （红线）没有这种触发时机的存档，生成卡牌那段没有 `BeginBatch` | 通过 |

```text
V0.3.158 开发版 --uicheck：5088 PASS / 0 FAIL
```

另外真生成了一份工程（遗物「生成卡牌时 0 → 抽 1 张」+ 两张各生成 3 张的卡：进弃牌堆 / 进手牌），
`dotnet build`：**0 错误**。

## 四、限制（说清楚）

- 这套「批」是我们**自己**的效果开的。**别的 mod / 本体**自己一张一张调单数入口生成多张时，
  我们无从知道它们属于「一次行为」→ 那种情况仍按「每张一次」触发。
  要覆盖得给单数入口也打补丁、再靠时间窗去猜分组 —— 猜错会把两次独立生成合并，所以没做。
- 如果生成是**复数入口一次传 N 张**（本体很多效果就是这样），原本就能正确只触发一次，不受影响。

## 版本

```text
V0.3.158
```

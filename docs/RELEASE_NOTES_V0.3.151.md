# V0.3.151 — 「打出一张牌时 / 消耗一张牌后」的数值 0 也改成「一次行为只触发一次」

接 V0.3.150（「生成卡牌时」的数值 0 = 一次生成行为只触发一次）。用户要求：
**打出一张牌**、**消耗 / 变化牌** 也按同样的口径改。

## 一、三档分别怎么判「一次行为」

| 触发时机 | 数值 0 = 一次行为 | 怎么判 |
|---|---|---|
| **打出一张牌时** | 同一张牌因「重放 N 次」连着打多次，只算**第一次** | 本体给的 `cardPlay.PlayIndex`（实测 `CardModel.OnPlayWrapper` 里从 `ldc.i4.0` 开始递增 = **0 基**）：`PlayIndex == 0` 才算 |
| **消耗一张牌后** | 一次效果同时消耗好几张，只算**一次** | 工具自己开一段「批」：效果里 `BeginBatch()` → 首张触发后置标记 → `EndBatch()`；触发那边问 `FirstInBatch()` |
| **生成卡牌时** | 一次生成 / **一次变化多张**，只算一次 | `IsFirstOfBatch(card)`（补丁记的「这一批第一张」，V0.3.150）**且** `FirstInBatch()`（变化出来的新牌走不了补丁那条路，靠效果自己开批） |

数值 **N ≥ 1** 全部保持原样（每累计 N 张 / 每打出 N 张）。

## 二、生成出来的代码

```csharp
// 打出一张牌时（数值 0）
if (!(cardPlay.PlayIndex == 0)) return;   // 数值 0 = 一次行为只触发一次 // CET:BatchZero=1

// 消耗一张牌后（数值 0）
if (!(SevenForgeGenBatch.FirstInBatch())) return;   // CET:BatchZero=1

// 生成卡牌时（数值 0）：补丁 + 自己开的批都满足才算
if (!(SevenForgeGenBatch.IsFirstOfBatch(card) && SevenForgeGenBatch.FirstInBatch())) return;

// 效果那边：一次消耗 / 变化多张 → 开一段批
SevenForgeGenBatch.BeginBatch();   // 这一批多张只算一次 // CET:BatchBegin=1
foreach (...) await CardCmd.Exhaust(choiceContext, c);
SevenForgeGenBatch.EndBatch();     // CET:BatchEnd=1
```

`BeginBatch/EndBatch` 只会加在**真的有用到这种触发时机**的存档里（消耗全部 / 自己选 / 随机 N、变化全部 / 自己选 / 随机 N）；
没有的话生成文本一个字都不多（老存档红线）。

## 三、验证

`--uicheck` 新增 6 条断言（另 2 条 V0.3.150 的断言跟着新文本更新）：

| 断言 | 结果 |
|---|---|
| 「打出一张牌时」数值 0 → `cardPlay.PlayIndex == 0` 守卫 + 回读标记 | 通过 |
| （红线）「打出一张牌时」数值 2 → 还是 `% 2` 计数，没有 PlayIndex 守卫 | 通过 |
| 「消耗一张牌后」数值 0 → `FirstInBatch()` 守卫 | 通过 |
| 有「消耗 0 / 生成 0」的触发时机时，卡上「消耗全部 / 变化全部」各开一段批（Begin/End 各 2 次） | 通过 |
| （红线）没有这种触发时机的存档 → 「消耗全部」那段没有 BeginBatch | 通过 |
| 界面说明改成「一次打出只触发一次 / 一次消耗行为只触发一次」 | 通过 |

```text
V0.3.151 开发版 --uicheck：5061 PASS / 0 FAIL
```

另外真生成了一份工程（遗物：打出 0 / 消耗 0 / 生成 0 + 一张卡带「消耗全部」「变化全部」），
`dotnet build`：**0 错误**。

## 四、限制（说清楚）

- **本体 / 别的模组**一次消耗多张（不是我们生成的代码开的批）时，`FirstInBatch()` 恒为 true →
  还是「每张触发一次」。要覆盖那种情况得再打一个 `CardCmd.Exhaust` 的前缀补丁，这一版没做。
- **一只遗物配了 ≥2 条触发时机**的那条路径还是没接（和 V0.3.150 同一个限制：守卫会被改写成
  `if (A && B)`，会让「从工程反推存档」的解析变脆）。单条时机 + 自定义状态都已经按新语义走。
- 「批」用的是进程内静态标记，正常流程会走 `EndBatch()` 收尾；万一某条效果中途抛异常，
  这一批会一直开着（之后的消耗触发会被吞掉），直到下一次 `BeginBatch()`。

## 版本

```text
V0.3.151
```

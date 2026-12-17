# V0.3.230 — 锻造图效果串联：前一条没生效就跳过后续效果

## 需求

用户截图：

```text
触发时机：打出时
  → 效果：消耗卡牌（从手牌选 1 张）
  → 效果：抽牌 1 张
```

当手里没有可消耗的牌 / 没有真正消耗到牌时，后面的**抽牌仍然会执行**。
用户希望效果模块前后连接时按串联处理：前一条没有生效，就不执行后面连着的效果。

## 改法

`ForgeGraphGen` 的 `EmitChain` 对**选牌类效果**增加串联门控：

- 当该【效果】模块还有后续连接时，先生成一个局部标记：

```csharp
bool __fgDid… = false;
```

- 效果真正选到 / 处理到牌时才置为 `true`：
  - `ExhaustCard`（消耗卡牌）
  - `DiscardCard`（丢弃卡牌）
  - `UpgradeCard`（升级卡牌）
  - `TakeFromDraw` / `TakeFromDiscard` / `TakeFromExhaust`（从三摞拿牌）
- 后续效果包在：

```csharp
if (__fgDid…)
{
    // 后面连着的效果
}
```

- 没有选到牌（卡堆空 / 选择界面取消 / 随机没抽到 / 「全部」没有符合条件的牌）时标记保持 `false`，后续效果不执行。
- 只有一条效果、后面没接东西时**不会**生成门控代码，老图生成文本不变。
- 其他效果类型（伤害、抽牌本身等）没有统一的「没生效」判据，本轮不改变它们的串联行为。

生成的「消耗卡牌 → 抽牌」结构大致为：

```csharp
bool __fgDid… = false;
var __fgPick… = (await CardSelectCmd.FromHand(...)).ToList();
foreach (CardModel __fgCard in __fgPick…)
{
    await CardCmd.Exhaust(choiceContext, __fgCard);
    __fgDid… = true;
}
if (__fgDid…)
{
    await CardPileCmd.Draw(choiceContext, (1m), __fgPlayer);
}
```

## 验证

- 开发版 / 部署版 `--uicheck`：**5320 PASS / 0 FAIL**；
- 新增断言：锻造图「消耗卡牌 → 抽牌」生成门控变量、消耗到牌才置 true，抽牌在 `if` 内；
- 另生成「消耗卡牌 → 抽牌」串联工程并构建：**0 错误**；
- 未在游戏内实际用手牌为空/有手牌两种情况触发验证，本次验证的是生成源码、工程构建和自检。

如果希望「造成伤害没有目标」「抽牌没抽到牌」等也阻断后续效果，需要给更多效果类型补统一的生效判据；目前先覆盖这次截图里的选牌类串联。

## 版本

```text
V0.3.230
```

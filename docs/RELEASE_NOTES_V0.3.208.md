# V0.3.208 — 「本回合还没打出过这张牌 + 回手」永远不生效

用户报：`ReturnSelfToHand` 勾「本回合还没打出过这张牌」后，回手不执行。

## 真因

回手效果不在 `OnPlay` 里，而是在 `AfterCardPlayedLate` 钩子里生成：

```csharp
public override async Task AfterCardPlayedLate(PlayerChoiceContext choiceContext, CardPlay cardPlay)
{
    if (base.CombatState is not null
        && !CombatManager.Instance.History.CardPlaysFinished
            .Any(e => e.CardPlay.Card == this && e.HappenedThisTurn(base.CombatState)))
    {
        if (cardPlay is not null && cardPlay.Card == this && ...)
            await CardPileCmd.Add(this, PileType.Hand);
    }
}
```

本体顺序：

1. `CardPlayFinished(...)` 先把**当前这一手**写进 `CardPlaysFinished`；
2. 之后才广播 `Hook.AfterCardPlayed(...)`，最终调到 `AfterCardPlayedLate`。

所以到这个钩子时，当前这张牌已经在历史里；`Any(...)` 必为真 → 条件取反后恒为假 → 整段回手永远不执行。

同一个条件表达式在 `OnPlay` 阶段是正确的（那时当前牌还没记 Finished），所以以前没暴露。

## 改法

只对**回手钩子**里的这两个条件加「排除当前这一手」：

```csharp
!History.CardPlaysFinished.Any(e =>
    e.CardPlay.Card == this
    && e.CardPlay != cardPlay          // 排除正在结算的这一手
    && e.HappenedThisTurn(...))
```

- `EmitSelfReturnHook` 调 `EffectConditionGuard(..., excludeCurrentPlay: true)`；
- `ConditionExpr` 新增可选参数 `excludeCurrentPlay`；
- `NotPlayedThisTurn` / `NotPlayedThisCombat` 在 `excludeCurrentPlay=true` 时加 `e.CardPlay != cardPlay`；
- 其它效果 / `IsPlayable` / `OnPlay` 里的同名条件**保持原语义**（不排除当前牌），只有回手钩子用新语义。

这样：

- 第一次打出：历史里只有当前这一手（被排除）→ 条件成立 → 回手；
- 第二次打出：历史里还有上一手 → 条件不成立 → 不回手。

## 验证

```text
开发版 --uicheck：5275 PASS / 0 FAIL
部署版 --uicheck：5275 PASS / 0 FAIL
```

新增断言：

- `AfterCardPlayedLate` 里的「本回合还没打出过这张牌」包含 `e.CardPlay != cardPlay`；
- 普通 `ConditionExpr` 仍不排除当前牌（OnPlay / IsPlayable 语义不变）。

另生成一张带「回手 + 本回合还没打出过」的卡牌完整工程并构建：**0 错误**。

## 版本

```text
V0.3.208
```

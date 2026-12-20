# V0.3.255 — 修「上一张打出的牌」在卡牌后置钩子里把当前牌自己算进去

## 反馈（截图：`回旋` 的生成代码）

`上一张打出的牌是技能牌` 的生成判据是：

```csharp
CombatManager.Instance.History.CardPlaysFinished
    .LastOrDefault(e => e.CardPlay.Player == base.Owner)
    ?.CardPlay.Card.Type == CardType.Skill
```

在 `AfterCardPlayedLate`（「回手」`ReturnSelfToHand` 挂的钩子）里，最后一条就是当前这张牌自己
（攻击牌），条件恒为 false → 回手永远不触发。

## 真因（本体顺序）

`CardModel.Play`（`Core/Models/CardModel.cs`）：

```text
Hook.BeforeCardPlayed
→ History.CardPlayStarted
→ OnPlay
→ History.CardPlayFinished        ← 当前这一手在这里进入历史
→ Hook.AfterCardPlayed
→ Hook.AfterCardPlayedLate        ← 「回手」钩子在这里
```

所以：

- `OnPlay`：常规单次打出时当前牌**还没**进 `CardPlaysFinished`，`LastOrDefault` 拿到的是上一张；
- `AfterCardPlayedLate`：当前牌**已经**进历史，`LastOrDefault` 拿到的就是自己。

受影响的判据不只 `LastCardSkill`：`LastCardAttack / LastCardPower / LastCardStatus / LastCardCurse`
和 `LastCardKeyword`、`LastCardScope` 都共用「取最后一条 finished」这个写法。

## 改法

`CSharpCodeGen.ConditionExpr` 原本已有 `excludeCurrentPlay` 参数（V0.3.208 给
「本回合还没打出过这张牌」用过），但 `LastCard*` 分支没读它。现在：

```csharp
CardPlaysFinished.LastOrDefault(e =>
    e.CardPlay.Player == base.Owner && e.CardPlay != cardPlay)
```

1. `ReturnSelfToHand` 的 `AfterCardPlayedLate` 钩子本来就传 `excludeCurrentPlay: true`，
   现在它真正生效，「回手」条件看的是当前这一手之前的最后一张；
2. 卡牌 `OnPlay` 的效果条件 guard 也传 `excludeCurrentPlay: true`
   （本体常规路径本来就不会在 OnPlay 看到自己，这里多一层显式排除，防重放 / 多打边界）；
3. 锻造节点图里 `Scope=Card` 的条件模块同样把 `excludeCurrentPlay` 传下去；
4. **不改** `IsPlayable` / 描金边：这两处是打出前求值，没有当前 `cardPlay` 变量，
   读到的最后一张 `CardPlaysFinished` 本来就该是「上一张」；
5. **不改** 遗物 / 药水 / 自定义状态的 `LastCard*` 语义：它们用在
   「一张牌结算完毕时」等卡片触发钩子上时，读到的仍是刚结算完的那张牌（V0.2.195 的口径）。

## 验证

- 用探针卡（攻击牌；条件 = 上一张是技能牌；效果 = 本回合这张牌自己变 0 费 + 回手）生成：
  `OnPlay` guard 和 `AfterCardPlayedLate` guard 都带 `e.CardPlay != cardPlay`；
  `IsPlayable` / 描金边不带（那里没有 `cardPlay`，也不应在打出前排除）；
- 探针工程 `dotnet build`：**0 错误**；
- 开发版 `--uicheck`：**5379 PASS / 0 FAIL**（新增 V0.3.255 四条回归 / 对照断言）；
- 未在游戏内实际打出这张牌复验。

## 注意

截图里「0 费那条在 OnPlay 也有同样隐患」：按本体 `CardModel.Play` 的顺序，OnPlay 时当前牌
尚未写入 `CardPlaysFinished`，普通单次打出不会因为「最后一条是自己」而恒假；如果实际 0 费
也不生效，需要另外的复现步骤 / 存档来查。本次确凿的失败点是 `AfterCardPlayedLate` 的回手，
现已修复并同时给 OnPlay 的 guard 加了显式排除。

## 生效方式

更新到 V0.3.255 → **重新生成工程 → 构建 + 安装**。

## 版本

```text
V0.3.255
```

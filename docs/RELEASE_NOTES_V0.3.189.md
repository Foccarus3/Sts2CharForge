# V0.3.189 — 自我催眠「消耗所有诅咒 / 状态牌」不生效；打击拳「变化卡牌」没变化

用户报（`TheDemon (1).json`）：

> 自我催眠这张卡，消耗诅咒牌和状态牌的效果实际不生效。
> 打击拳这张卡的变化卡牌好像也没正常生效

两个都查到了，都是生成端的 bug（其中一个还带一个「无效配置」的自动修复）。

## 一、自我催眠：`数值 0` + `取几张 = 全部` 被当成「消耗这张牌自己」

存档里两条效果是：

```text
ExhaustCard  amount=0  CardPick=All  CountMode=All  SpawnFilter=Curse   从手牌
ExhaustCard  amount=0  CardPick=All  CountMode=All  SpawnFilter=Status  从手牌
```

也就是「把手里符合范围（诅咒 / 状态）的牌**全部**消耗」——「取几张 = 全部」这一档根本不用数值。
但生成端的两个判据都只看 `Amount`：

1. `AmountZeroIsSelf(e)`：`Amount <= 0` → 当成「数值 0 = 这张牌自己」→ 生成
   `await CardCmd.Exhaust(choiceContext, this);`，范围界定整段被忽略（实际表现：消耗自己 / 什么都不发生）；
2. `IsInertZero(e)`：`Amount == 0 && UpgradeAmount == 0` → 这条效果被当成「没力度」**整条丢掉**
   （所以连「消耗这张牌自己」都可能不写）。

### 改法

两处都补上「取几张 = 全部 时数值 0 不代表没填」：

```csharp
AmountZeroIsSelf(e) => ... && !e.CountIsAll && (Kind is DiscardCard / ExhaustCard / ...)

IsInertZero(e) => !AmountZeroIsSelf(e) && !e.CountIsAll && ...
```

现在自我催眠生成的是：

```csharp
foreach (CardModel c in PileType.Hand.GetPile(base.Owner).Cards
    .Where(c => c.Rarity == CardRarity.Curse).ToList())
    await CardCmd.Exhaust(choiceContext, c);

foreach (CardModel c in PileType.Hand.GetPile(base.Owner).Cards
    .Where(c => c.Type == CardType.Status || c.Rarity == CardRarity.Status).ToList())
    await CardCmd.Exhaust(choiceContext, c);
```

## 二、打击拳：`只变化这张卡` 和 `目标卡` 是同一张 → 把 X 变成 X

存档里这条效果：

```text
TransformCard  Amount=1  SpawnCardId=TheDemonCard36（打击拳）  ScopeCardId=TheDemonCard36（打击拳）
               CardPick=Chosen  SelectPile=Draw
```

`ScopeCardId` = 「只变化这张卡」，`SpawnCardId` = 「变成什么」——两个都填成**打击拳**时，
生成出来是「只从抽牌堆里筛出打击拳 → 再把打击拳变成打击拳」，画面上什么都不会变。
（多半是旧版本把「目标卡」也写进了「只变化」那一栏。）

### 改法

这种配置是** guaranteed 无效**（X → X），读档和生成前自动清掉「只变化这张卡」：

```csharp
// ProfileFactory.RepairNoOpTransformScope：ScopeCardId == SpawnCardId（且不是随机档）→ ScopeCardId = null
```

清掉之后生成的是「任选 N 张 → 变成打击拳」，过滤条件为 `null`：

```csharp
var toTransform = (await CardSelectCmd.FromHand(context: choiceContext, player: base.Owner,
    prefs: new CardSelectorPrefs(CardSelectorPrefs.TransformSelectionPrompt, 1),
    filter: null, source: this)).ToList();
```

⚠ **打击拳还有一处配置和卡面文案不一致**：它的「从哪里选牌」存的是**抽牌堆**（`SelectPile=Draw`），
而卡面写的是「将 1 张**手牌**变为打击拳」。修好之后它会按配置从**抽牌堆**挑一张变 ——
想和卡面一致，请把这条效果的「从哪里选牌」改成「手牌」再生成一次。

## 三、验证

`--uicheck` 新增 4 条断言：

| 断言 | 结果 |
|---|---|
| 消耗卡牌「取几张 = 全部」时数值 0 不再被当成「这张牌自己」 | 通过 |
| 生成的是「把手里符合范围的牌全部消耗」，不再是「消耗这张牌自己」 | 通过 |
| 「只变化这张卡」= 「目标卡」的无效配置读档时被清掉 | 通过 |
| 清掉之后生成「任选 N 张 → 变成目标卡」，不再带「只变这张」的过滤 | 通过 |

```text
V0.3.189 开发版 --uicheck：5217 PASS / 0 FAIL
```

另外真生成一份「消耗所有诅咒 / 状态 + 变化成目标卡」的工程并 `dotnet build`：**0 错误**。

## 四、更新后

1. 换 V0.3.189 → **重新生成** → **重新构建 / 安装**（只换程序不重建，旧 dll 里还是旧代码）；
2. 自我催眠：进游戏后打好这张牌，手牌里的诅咒 / 状态牌应该被全部消耗（日志/牌堆可见）；
3. 打击拳：「只变化这张卡」已被自动清掉（存档里也可能已清），按「从抽牌堆选 1 张 → 变成打击拳」工作；
   想按卡面从手牌变，把该效果的「从哪里选牌」改成「手牌」。

## 版本

```text
V0.3.189
```

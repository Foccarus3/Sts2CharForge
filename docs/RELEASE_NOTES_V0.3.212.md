# V0.3.212 — 修复「生成卡牌」范围是只含诅咒的组时什么都不生成

用户报告：`债务置换` 这类「生成卡牌」效果，范围选自定义组；组里只有诅咒时，牌打出去什么都不生成。

## 真因

两个问题叠在一起：

### 1. 自定义诅咒被本体的战斗生成过滤器滤掉

生成端的诅咒走 `CurseSource`，固定生成：

```csharp
public override bool CanBeGeneratedInCombat => false;
```

而「按范围随机」走本体：

```csharp
CardFactory.GetDistinctForCombat(...)
```

它内部的 `FilterForCombat` 会执行：

```csharp
c.CanBeGeneratedInCombat && c.Rarity != Basic && c.Rarity != Ancient && c.Rarity != Event
```

所以：

```text
组里只有诅咒 → 候选池被整池滤空 → __candidates.Count == 0
→ 外面那个 if 整段跳过 → 牌打出去什么都没发生
```

V0.2.308 原本做过「自定义组绕过本体卡池过滤」，但判据只看了 `Basic / Ancient / Event`，**没算 `Curse`**，所以只含诅咒的组仍然走老路。

### 2.「自己挑一张」把规范模型直接传给选牌界面

另一个日志里的错误：

```text
CanonicalModelException: Canonical model of type DebtorMod.DebtorCard11 used in incorrect place.
  at CardModel.get_Owner()
  at NSimpleCardSelectScreen.ConnectSignalsAndInitGrid()
```

生成代码先把 `ModelDb.Card<T>()` 的规范模型列表直接交给：

```csharp
CardSelectCmd.FromChooseACardScreen / FromSimpleGrid
```

选牌界面读 `CardModel.Owner` 时对规范模型执行 `AssertMutable()` → 抛异常，选牌界面初始化失败。以前只在**选中之后**才 `CreateCard`，太晚了。

## 改法

### 1. 诅咒组也绕过本体战斗过滤

`ExplicitSpawnPoolBypassesCombatFilter` 增加：

```csharp
|| string.Equals(c.CardType, "Curse", ...)
|| string.Equals(c.Rarity, "Curse", ...)
```

只要自定义组 / 自定义关键词 / 自定义标签里**有任何一张诅咒**，就改成直接按名单取：

```csharp
IEnumerableExtensions.TakeRandom(__genPool.Distinct(), n, rng)
    .Select(c => CombatState.CreateCard(c, player))
```

不再经过 `CardFactory.FilterForCombat`，诅咒不会被整池滤空。

### 2.「自己挑一张」先建实例再进选牌界面

候选列表改成：

```csharp
List<CardModel> __chosenCand = __genPool.Take(60)
    .Select(c => __fgSelf.CombatState.CreateCard(c, __fgPlayer))
    .ToList();
```

选牌界面现在拿到的是战斗实例（`Owner` 有值），不会抛 `CanonicalModelException`。

选中之后不再二次 `CreateCard`：

```csharp
CardPileCmd.AddGeneratedCardToCombat(__picked, PileType.Hand, __fgPlayer);
```

（以前 `__pickedMade` 会多建一张克隆，已经去掉。）

## 验证

```text
开发版 --uicheck：5284 PASS / 0 FAIL
```

新增断言：

- 组里只有诅咒 → `ExplicitSpawnPoolBypassesCombatFilter` 为 true，生成 `TakeRandom` 而不是 `GetDistinctForCombat`；
- 「自己挑一张」候选先 `CreateCard`，生成文本里不再有 `__pickedMade`；
- 原有「自己挑整组 / 10 选 1」用例同步改成新行为。

另外用 `DebtorMod.json` 重新生成完整工程并构建：**0 错误**。

## 使用提醒

更新的是**生成器**，已经构建好的旧 mod 不会自动变。

需要：

1. 更新到 V0.3.212；
2. 打开存档；
3. 重新「生成工程」→「构建 + 安装」；
4. 再进游戏打 `债务置换` 验证。

## 版本

```text
V0.3.212
```

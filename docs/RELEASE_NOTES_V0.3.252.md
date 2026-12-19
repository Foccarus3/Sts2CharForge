# V0.3.252 — 局内遗物检视不再锁起始遗物；生成进非手牌堆补刷牌堆计数

## 用户反馈（附 `TheDemon (7).json` 与 `godot (101).log`）

> 为什么局内查看初始遗物是被锁住的。
> 还有为什么弃牌堆显示 0 张牌，但是实际上还是有牌。
> 还有生成器的下回合格挡怎么还是不吃臂甲。

---

## 一、局内查看起始遗物：锁住

### 真因

V0.3.186 生成的 `ForgeCompendium.cs` 只给**遗物图鉴**的
`NRelicCollectionCategory.LoadRelicNodes` 补了 `seenRelics` / `unlockedRelics`。
但在局内点击遗物打开的是另一个界面 `NInspectRelicScreen`：它 `Open()` 时自己
`_allUnlockedRelics.UnionWith(unlockState.Relics)`，而 `unlockState.Relics`
来自各遗物池的 `GetUnlockedRelics` —— 没进池的自定义起始遗物
（`TheDemonRelic1`「诅咒封印」`Rarity=Starter`、`InRelicPool=false`）不在里面。

所以 `UpdateRelicDisplay()` 的 `_allUnlockedRelics.Contains(relicModel.CanonicalInstance)`
永远为 false → 走 `LOCKED_TITLE` / `locked_model.png` 锁头分支。
遗物已经装备、已经在选人界面显示也不影响这个单独集合。

### 改法

在 `ForgeCompendium.cs` 里追加一个小补丁：

```
[HarmonyPatch(typeof(NInspectRelicScreen), "UpdateRelicDisplay")]
CompendiumInspectRelicPatch.Before(...)
```

刷新显示前用反射拿到该界面的 `_allUnlockedRelics`，把当前存档自己的遗物
（`ModelDb.Relic<T>()`）补进去。只改查看界面的解锁集合，不改遗物池 / 奖励 / 存档。
覆盖图鉴里点开的遗物检视，也覆盖局内点的遗物检视（同一个 `NInspectRelicScreen`）。
`SaveManager.IsRelicSeen` 对已装备的起始遗物为 true，补解锁后会走正常显示分支。

---

## 二、弃牌堆显示 0，但点开确实有牌

### 真因

这份存档里大量效果是「生成卡牌 → 生成到 = 弃牌堆」，起始遗物「诅咒封印」在
`CombatStart` 也直接生成 2 张随机诅咒进弃牌堆。V0.3.146 起非手牌堆用：

```csharp
await CardPileCmd.AddGeneratedCardToCombat(__gen, PileType.Discard, base.Owner);
```

它确实把牌放进 `PileType.Discard.GetPile(player).Cards`（所以牌堆查看界面能看到），
但新生成的牌没有旧卡节点可以播「飞牌」动画。原版 `GetTweenForCardsChangingPiles`
对「oldPile=null + 目标是弃牌堆（不是手牌）」不会创建 `NCardFlyVfx`，
因此不会调用 `CardPile.InvokeCardAddFinished()`。
顶部牌堆按钮的 `NCombatCardPile` 计数只订阅 `CardAddFinished`，不会去读 `Cards.Count`，
于是数据里有牌，顶部仍停在上一次初始化时的 0。

### 改法

新增生成文件 `cs/ForgeGeneratedCardPileCount.cs`（有 `GenerateCard` / `CopyCard` 的存档才生成）：

```csharp
[HarmonyPatch(typeof(CardPileCmd), nameof(CardPileCmd.AddGeneratedCardsToCombat))]
static void Postfix(IReadOnlyList<CardPileAddResult> __result)
{
    foreach (var r in __result)
        if (r.success && r.cardAdded?.Pile is { } pile
            && pile.Type is PileType.Draw or PileType.Discard or PileType.Exhaust)
            pile.InvokeCardAddFinished();
}
```

- 只补发计数事件，不动牌堆内容、不补动画；
- 覆盖生成卡牌 / 复制卡牌放进抽牌堆 / 弃牌堆 / 消耗牌堆（原来三摞都会少这一次计数通知）；
- `NCombatCardPile.AddCard` 自己会 `Math.Min(_currentCount + 1, _pile.Cards.Count)` 封顶，
  即使有别的路径已经通知过也不会超过实际张数；
- 手牌路径本来会创建节点并正常触发计数，这里不处理手牌 / 打出堆。

---

## 三、下回合格挡「不吃臂甲」

**这一项不是生成器的 bug，没有改它的结算。**

存档里的「无敌」（`TheDemonCard70`）同时有两条格挡：

1. 打出时**立刻**获得 16 格挡；
2. 下回合开始时获得 16 格挡。

本体「臂甲」Vambrace 的规则是**每场战斗第一次从卡牌中获得的格挡值翻倍**。
打出「无敌」时那 16 点即时格挡就已经消耗了臂甲（变 32）；下回合延迟的 16 点
是这场战斗的第二次卡牌格挡，按本体规则不再翻倍，所以只给 16。
这不是代码没认出卡源。

当前生成代码已有 V0.3.221 / V0.3.227 的配套：

- 下回合格挡用 `ValueProp.Move` + 原卡的 `CardPlay` 作为来源（卡源不是 null，臂甲能识别）；
- 「同一张牌还有即时格挡」时下回合格挡的 `ForgeFormulaBlockVar` 带
  `ignoreCardSourceInPreview: true`，所以卡面预览也显示 16（不会把已消耗的一次性翻倍再算一遍）。
  当前存档的 `TheDemonCard70` 生成源已确认带这个开关。

想验证“下回合格挡吃臂甲”，需要用一张**只有下回合格挡、没有即时格挡**的牌，
并且本场战斗此前没有从任何卡牌获得过格挡（臂甲还 Active），再打出它。

---

## 验证

- 开发版 `--uicheck`：**5372 PASS / 0 FAIL**（新增 V0.3.252 两条：检视屏补丁、生成牌计数补丁）；
- 用这份 `TheDemon (7).json` 读入后确认 `CompendiumGen.Needs=True`、
  `GeneratedCardPileCountGen.Needs=True`，生成的源码含两个新补丁；
- 最小探针工程（同时含 `ForgeCompendium.cs` 的新检视补丁 +
  `ForgeGeneratedCardPileCount.cs`）`dotnet build`：**0 错误**；
- 未在游戏内实际打开遗物检视 / 打牌验证；未做全量 TheDemon 工程构建
  （本机缺该存档用到的若干插件效果与本地图标/音频文件）。

## 生效方式

更新到 V0.3.252 → **重新生成工程 → 构建 + 安装**。
只更新生成器而沿用旧 DLL，旧 DLL 里没有这两份新补丁。

## 版本

```text
V0.3.252
```

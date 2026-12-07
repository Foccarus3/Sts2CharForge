# V0.3.184 — 「抽牌 / 生成卡牌」也能对队友生效（卡牌链）

用户问：

> 生成卡牌和抽牌、回复能量等效果不能对队友生效吗

先答一下现状，再说这版补了什么。

## 一、原来的情况

| 效果 | 作用对象选「指定队友 / 全部友方」 | 说明 |
|---|---|---|
| 回复能量（获得能量） | ✅ 早就能 | V0.2.306 起生成 `PlayerCmd.GainEnergy(…, __allyPlayer)` |
| 获得金币 | ✅ 早就能 | 同上 |
| 抽牌 | ❌ 会被校验器**报错拦住** | 「这个效果种类还没有实现队友目标（生成端会把它当成自己）」 |
| 生成卡牌 | ❌ 同上 | 同上 |
| 伤害 / 格挡 / 状态 / 回复 / 失去生命 / 最大生命 | ✅ 早就能 | 按选中的那个队友 / 全体友方逐个动手 |

所以「回复能量对队友」是**已经可以**的；抽牌和生成卡牌以前是明确拦住的（不会静默变成对自己）。

## 二、这版补了什么

**卡牌上**的「抽牌 / 生成卡牌」现在支持「指定队友 / 全部友方」：

### 抽牌

```csharp
// 指定队友
if (cardPlay.Target is not null && cardPlay.Target != base.Owner.Creature
    && cardPlay.Target.Side == base.Owner.Creature.Side
    && cardPlay.Target.Player is { } __allyPlayer)
{
    await CardPileCmd.Draw(choiceContext, base.DynamicVars.Cards.BaseValue, __allyPlayer);
}
```

「全部友方」= 遍历这一边**所有玩家**（召唤物没有手牌，循环里 `c.IsPlayer` 已滤掉）。

「下回合生效」的抽牌也支持：把 `DrawCardsNextTurnPower` 挂到队友身上。

### 生成卡牌

生成到队友的手牌 / 抽牌堆 / 弃牌堆 / 消耗堆：

```csharp
// 手牌：AddToCombatAndPreview
await CardPileCmd.AddToCombatAndPreview<…>(__allyPlayer.Creature, PileType.Hand, 1, __allyPlayer);

// 非手牌：CreateCard + AddGeneratedCardToCombat
CardModel __gen = __allyPlayer.Creature.CombatState.CreateCard(ModelDb.Card<…>(), __allyPlayer);
await CardPileCmd.AddGeneratedCardToCombat(__gen, PileType.Discard, __allyPlayer);
```

「随机生成 / 多选一 / 生成后升级 / 免费 / 带关键词」这些附加处理也都走队友的玩家对象（卡池随机数用的是队友那一份）。

### 卡面文案

自动写清对象：

```text
让指定队友抽 {Cards:diff()} 张牌。
让你和所有队友抽 {Cards2:diff()} 张牌。
让指定队友生成 {Cards3:diff()} 张X，放入其手牌。
让所有队友生成 {Cards4:diff()} 张Y，放入其弃牌堆。
```

（「自己」那一档的描述和生成代码**逐字不变**。）

## 三、限制（明确说清，不静默）

- **只有卡牌上支持**：遗物 / 药水 / 自定义状态没有「玩家选中的目标」，选「指定队友」仍会被校验器拦住；
  「全部友方」在那些链上这版也还没接（想做可以再说）。
- 「全部友方」循环的是**玩家**：召唤物没有手牌 / 抽牌堆，`抽牌 / 生成卡牌` 对召唤物没有意义，已跳过。
- 用「指定队友」的牌是本体 `TargetType.AnyAlly`：单人游戏里场上只有你一个玩家单位，按本体规则**这张牌打不出去**
  （校验器会提示「单人测试请临时改成自己」）。

## 四、验证

`--uicheck` 新增 6 条断言、更新 1 条旧断言：

| 断言 | 结果 |
|---|---|
| 卡牌上「抽牌 / 生成卡牌」选「指定队友」不再被校验器拦住 | 通过 |
| 抽牌真的抽给选中的队友（`Draw(..., __allyPlayer)`） | 通过 |
| 生成卡牌真的生成到队友（`AddToCombatAndPreview(…__allyPlayer.Creature, …__allyPlayer)`） | 通过 |
| 「全部友方」只遍历玩家（`c.IsPlayer`）、卡面写「让你和所有队友抽」 | 通过 |
| 卡面写清「让指定队友抽 / 生成…放入其手牌」 | 通过 |
| 遗物上的「抽牌 → 指定队友」仍被拦住 | 通过 |
| （旧）不支持队友的种类（改用「预见」当例子）仍被拦住 | 通过 |

```text
V0.3.184 开发版 --uicheck：5197 PASS / 0 FAIL
```

另外真生成了一张同时含「能量 / 抽牌 / 全体抽牌 / 生成手牌 / 生成弃牌堆」的卡并编译整个工程：

```text
generated=True
dotnet build：已成功生成，0 错误
```

## 版本

```text
V0.3.184
```

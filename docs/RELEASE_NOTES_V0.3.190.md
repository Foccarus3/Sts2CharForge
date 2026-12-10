# V0.3.190 — 高亮条件在规范实例上抛异常；多目标逐 await 丢目标；条件 / 注释重复

用户（卡门 mod）报的三个生成缺陷：

> (1)「高亮条件」生成的 `ShouldGlowGoldInternal` 直接读 `base.Owner` —— 规范实例上 `Owner` getter 会
> `AssertMutable()` 抛 `CanonicalModelException`，牌堆 / 图鉴 / 奖励界面必报错；
> (2)「目标 = 所有友方 / 所有敌方」生成逐目标 `await` 循环，动作被打断时后续目标全丢，联机两端直接分歧
> （«呜咽防御» 主机端 0 效果，今天 5 次）；
> (3) 同一条件 / 注释被重复输出。

三个都修了。

## 一、高亮条件在规范实例上崩溃

### 真因

生成的卡牌里：

```csharp
protected override bool ShouldGlowGoldInternal => (base.Owner is not null && CardPile.GetCards(base.Owner, PileType.Hand).Count() >= 2);
```

`ShouldGlowGold` 是 public 属性，**规范实例**（图鉴 / 牌堆 / 奖励里那些 canonical 模型）上也会被界面读到；
而本体 `CardModel.Owner` 的 getter 第一行就是 `AssertMutable()` —— 一读就抛 `CanonicalModelException`。

### 改法

描金边 / 描红框表达式前面加 `IsMutable &&`：

```csharp
protected override bool ShouldGlowGoldInternal => IsMutable && (base.Owner is not null && …);
protected override bool ShouldGlowRedInternal  => IsMutable && !(…);
```

规范实例直接 `false`（不发光，不读 Owner），战斗里（可变实例）才真正求值。
`IsPlayable` 不动（本体只在战斗里、可变实例上调）。

## 二、多目标逐 `await` → 动作被打断时后续目标全丢

### 改法

**施加状态 / 临时增益**（卡牌链 + 自定义状态链）：目标 = 所有敌人 / 所有友方 / 全体单位时，
改用本体的批量重载：

```csharp
var __powTargets = base.Owner.Creature.CombatState.Allies.Where(…).ToList();
await PowerCmd.Apply<WeakPower>(choiceContext, __powTargets, amount, base.Owner.Creature, this);
```

不再逐个 `await`，取消 / 打断由本体统一收尾，不会出现「主机生效前 1 个、客机 0 个」。

**格挡**（没有批量重载）：多目标循环里每一下都包 `try/catch`：

```csharp
foreach (Creature ally in …Allies…)
    try { await CreatureCmd.GainBlock(ally, …); }
    catch (Exception __fxEx) { Log.Warn("格挡：对一个目标施加失败（已继续下一个）：" + __fxEx.Message); }
```

单个目标失败（含动作被 Canceled）时记一行日志、继续下一个 —— 这正是 «呜咽防御» 主机端 0 效果的场景。

**回读**（从工程恢复）也同步：`ProjectRecovery` 会把这种单行 `try { … } catch …` 拆回里面的语句再识别，
不会因为多了一层壳就报「没认出来的语句」。

## 三、同一条件 / 注释重复输出

- 描金边 / 打不出的表达式按字符串**去重**（两条效果写同一个条件时只出现一次，不再是 `(x) && (x)`）；
- 「// 条件（只对「…」这条效果）」注释同样去重（同一句只写一次）。

## 四、验证

`--uicheck` 新增 4 条断言、更新 3 条旧断言：

| 断言 | 结果 |
|---|---|
| 高亮条件前面有 `IsMutable`（规范实例上不读 `base.Owner`） | 通过 |
| 两条效果同一条件 → 描金边表达式 / 注释只出现一次 | 通过 |
| 多目标格挡循环每一下都包 `try/catch` | 通过 |
| 所有敌人 / 所有友方的施加状态走 `PowerCmd.Apply<T>(…, __powTargets, …)` 批量重载 | 通过 |
| （旧）宠物守卫 / 层数数值 / 从工程恢复目标档位 | 通过 |

```text
V0.3.190 开发版 --uicheck：5221 PASS / 0 FAIL
```

另外真生成一份同时含「全体友方格挡 + 全体敌人 / 全体友方 / 全体单位状态 + 临时增益 + 状态链批量」
的工程并 `dotnet build`：**0 错误**。

## 五、限制（明确说清）

- **负层数**仍然逐目标（要先 `GetPower<T>()` 取实例再 `ModifyAmount`，本体没有批量重载）；
- **随机敌人**仍然先按 RNG 挑目标（批量重载要求现成的目标集合）；
- 打开「生成调试日志」时保留逐目标写法（要逐目标打执行前后日志），默认关闭时才是批量。

## 版本

```text
V0.3.190
```

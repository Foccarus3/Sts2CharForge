# V0.3.157 — 「下回合虚弱」给自己却变成给敌方全体

用户报（附存档 `IceyMod (1).json` + 游戏日志）：

> 预取未来（PrefetchFuture）的下回合虚弱为什么下回合对自己虚弱会变成对敌方全体

## 一、真因：两个「下回合上虚弱」被合并成了**同一个延迟类**

「下回合生效 + 施加状态」的实现是：打出那张牌时先给**自己**挂一个延迟状态
（`<角色>ForgeDelayed<状态>`），下回合开始时由这个延迟状态去施加真正的状态。

问题出在「用到才生成」那一步 —— `CollectDelayedEffects` 给 ApplyPower 用的去重键是：

```csharp
seen.Add("P:" + e.PowerId)          // 只按「状态名」去重
```

**没带「作用对象」**。于是这个存档里的两条：

| 卡 | 效果 |
|---|---|
| 七的诅咒 | 下回合给**敌人**上 2 层虚弱（`TargetSide = Enemy`） |
| 预取未来（锻造图） | 下回合给自己上 2 层虚弱（`TargetSide = Self`） |

被当成同一条 → **只生成了一个延迟类**（先被收集到的那条 = 敌人版），
类体是「遍历所有敌人各上一份」；预取未来只是把这个类挂在自己身上，
于是下回合那一下把虚弱打到了**全体敌人**身上。

另外 `Naming.DelayedPowerSuffix` 里这一档的类名也只有 `ForgeDelayed<状态>`、不带作用对象 ——
就算不去重，两个类也会撞同名（CS0101）。

## 二、改法

1. **去重键带上作用对象**：`"P:" + 状态 + "|" + 作用对象` → 给自己 / 给敌人各一个类。
2. **类名带上作用对象**（`Naming.DelayedPowerSuffix`）：`…ForgeDelayedWeakPowerSelf`。
   **默认的「敌人」档不写后缀** —— 老存档的类名和生成文本一个字都不变。
3. **延迟类按作用对象分别实现**（以前只有「自己」和「所有敌人」两档，其它档全落进「所有敌人」）：

   | 作用对象 | 下回合那一下 |
   |---|---|
   | 自己 | 施加给 `base.Owner`（并清掉本体给玩家侧减益打的「跳过下一次结算」标记） |
   | 敌人（默认） | 所有敌人（**保持老行为/老文本**） |
   | 全部敌人 / 随机敌人 | 逐个 / 随机一个 |
   | 全部友方 / 全体单位 | 遍历同一边的单位 |

4. **回读**（从工程恢复存档）：类名尾巴的 `Self / AllEnemies / RandomEnemies / AllAllies / AllUnits`
   会被剥掉并还原成「作用对象」，PowerId 不会变成 `WeakPowerSelf`。

## 三、验证

`--uicheck` 新增 3 条断言：

| 断言 | 结果 |
|---|---|
| 同状态、不同作用对象的两条下回合效果 → 生成**两个**延迟类 | 通过 |
| 「给自己」那个类里虚弱是加给 `base.Owner`（不是 `HittableEnemies`） | 通过 |
| （红线）只有「给敌人」那一档时类名 / 文本都不变 | 通过 |

```text
V0.3.157 开发版 --uicheck：5085 PASS / 0 FAIL
```

另外用用户这份 `IceyMod (1).json` 真生成并 `dotnet build`：**0 错误**；生成出来是

```csharp
public sealed class IceyForgeDelayedWeakPower : PowerModel {      // 七的诅咒：给敌人（老文本）
    foreach (Creature foe in base.Owner.CombatState.HittableEnemies)
        await PowerCmd.Apply<WeakPower>(choiceContext, foe, base.Amount, base.Owner, null);
}

public sealed class IceyForgeDelayedWeakPowerSelf : PowerModel {  // 预取未来：给自己
    await PowerCmd.Apply<WeakPower>(choiceContext, base.Owner, base.Amount, base.Owner, null);
    if (base.Owner.GetPower<WeakPower>() is { Type: PowerType.Debuff } __selfDebuff) __selfDebuff.SkipNextDurationTick = false;
}
```

回读（生成工程 → 再读回来）也确认 `PowerId=WeakPower / 作用对象=自己` 保留住了。

## 版本

```text
V0.3.157
```

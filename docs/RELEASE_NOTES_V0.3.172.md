# V0.3.172 — 延迟状态里 `base.Owner.RunState` 编不过（CS1061），顺带修掉延迟临时增益写死层数

用户报（附 `Carmenmod (12).json`）：

```text
cs\DelayedPowers.cs(36,39): error CS1061: "Creature" 未包含 "RunState" 的定义
```

## 一、真因：延迟状态是 `PowerModel`，它的 `Owner` 是 **Creature**

「下回合给随机敌人施加状态」那个延迟类里，取随机目标写的是：

```csharp
Creature foe = base.Owner.RunState.Rng.CombatTargets.NextItem(foes);   // ✗ Creature 没有 RunState
```

`RunState` 在 **Player** 上，延迟状态里 `base.Owner` 是 Creature —— 和腐化 / 刺破帷幕那种
「卡牌链」（`base.Owner` 是 Player）不是一回事。

修法（也是用户建议的那句）：先走 `CombatState`：

```csharp
Creature foe = base.Owner.CombatState.RunState.Rng.CombatTargets.NextItem(foes);   // ✓
```

不用 `base.Owner.Player.RunState`：宠物 / 召唤物场景下 `Creature.Player` 可能是 null，
`CombatState.RunState` 更稳。

## 二、顺带修掉：延迟「临时增益」写死层数

`DelayedPowers.cs` 里延迟的临时增益以前是生成期折死的常量：

```csharp
await PowerCmd.Apply<…TempStrengthPower>(choiceContext, __fgDelayedSelf, 2m, …);   // 写死 2
```

延迟状态的层数 = 施放时那条效果的数值（`PowerCmd.Apply<延迟状态>(…, 2m, …)`），会**累加**：
同一张牌在它触发前打了两次，层数就是 4，但到点只加 2（少一半）。

现在改成读这只延迟状态自己的层数：

```csharp
await PowerCmd.Apply<…TempStrengthPower>(choiceContext, __fgDelayedSelf, base.Amount, …);
```

- 打一次：`base.Amount = 2` → 加 2（和以前一样）；
- 打两次：`base.Amount = 4` → 加 4（以前只加 2）；
- **当回合生效**的临时增益完全不受影响（还是读动态变量）。

## 三、验证

`--uicheck` 新增 3 条断言：

| 断言 | 结果 |
|---|---|
| 延迟类里随机目标走 `base.Owner.CombatState.RunState`，不再出现 `base.Owner.RunState` | 通过 |
| 延迟临时增益读 `base.Amount`，不再写死 `2m` | 通过 |
| （红线）当回合生效的临时增益照旧读动态变量（不是 `base.Amount`） | 通过 |

```text
V0.3.172 开发版 --uicheck：5144 PASS / 0 FAIL
```

另外：

- 用你这份 `Carmenmod (12).json` 重新生成 `DelayedPowers.cs`，那两行现在分别是
  `base.Owner.CombatState.RunState.…` 和 `__fgDelayedSelf, base.Amount, __fgDelayedSelf`；
- 用最小存档（下回合随机施加减益 + 下回合临时力量）生成工程并 `dotnet build`：**0 错误**。

## 四、注意

你这份存档在本地生成时还报了另外几条（**和这次 CS1061 无关**，是存档本身的内容问题）：

- 卡牌「庄严哀悼」的自定义描述里有 `{Damage:diff()}`，但这张牌没有声明过 `Damage` 变量
  （多半是那条效果后来删了 / 换了种类）→ 用「填入参数…」重新插一次，或改成普通文字；
- 召唤物图片路径指向 `F:\Sts2CharForge-bundle-V0.1.0\…`，本机不存在 → 在「伙伴」页重新选图。

这两条修完才能在本机完整重建；CS1061 那条已经修掉了。

## 版本

```text
V0.3.172
```

# V0.3.207 — 状态节点图「造成伤害」没有攻击者，战斗回合循环卡死

用户日志：

```text
[ERROR] Combat #1 turn loop died while its combat is in progress;
System.InvalidOperationException: No attacker set.
  at AttackCommand.ExecuteInternal
  at EdrsGooglePig.PigPower77.AfterSideTurnStart(...)
```

## 真因

状态图的【造成伤害】节点生成的是：

```csharp
await DamageCmd.Attack((4m))
    .Targeting(__fgFoe)
    .Execute(choiceContext);
```

但**非卡牌档**没有 `.FromCard(...)`。`AttackCommand` 不会自己猜攻击者：

- `.FromCard(card, cardPlay)` 才会设置 `Attacker = card.Owner.Creature`；
- 没有 Attacker 时，`ExecuteInternal` 直接抛：

```text
InvalidOperationException: No attacker set.
```

它抛在 `AfterSideTurnStart` 的钩子里 → 整个 turn loop 死掉 → 战斗卡住。

以前注释里写「Attacker 靠反射设」是错的，实际并没有设。

## 改法

非卡牌链（遗物 / 药水 / 自定义状态）的节点图伤害改用本体给状态的 API：

```csharp
await CreatureCmd.Damage(
    choiceContext, __fgFoe, amount,
    ValueProp.Unpowered, __fgSelf, null, null);
```

- `dealer = __fgSelf`（状态宿主 / 遗物主人 / 药水主人）；
- 不需要卡牌，也不需要 Attacker；
- 多目标逐目标循环；「命中次数 N」在循环里重复 N 次；
- **卡牌图**仍然走 `AttackCommand + .FromCard(this, cardPlay)`，保留原版攻击动画。

## 验证

```text
开发版 --uicheck：5273 PASS / 0 FAIL
```

新增断言：

- 状态节点图【造成伤害】生成 `CreatureCmd.Damage(..., ValueProp.Unpowered, __fgSelf, ...)`；
- 不再生成 `DamageCmd.Attack(`；
- 旧测试同步改为「非卡牌图不调 AttackCommand / FromCard」。

另用 EdrsGooglePig 存档重新生成 `PigPower77`：伤害行已经是：

```csharp
await CreatureCmd.Damage(choiceContext, __fgFoe, (4m),
    ValueProp.Unpowered, __fgSelf, null, null);
```

## 版本

```text
V0.3.207
```

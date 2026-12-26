# V0.3.276 — 修复敌人身上的自定义状态使用概率条件时 `base.Owner.Player` 空引用

## 日志与配置确认

日志中 `CarmenSinking.AfterDamageReceived`（卡门 mod 的「沉沦」）抛出
`NullReferenceException`，导致战斗回合循环中断：

```text
Combat #7 turn loop died ... System.NullReferenceException
   at Carmenmod.CarmenSinking.AfterDamageReceived(...)
```

提供的 `Carmenmod.json` 中 `CarmenSinking` 配置为：

- `DamageReceived` 触发；
- 效果：`TempPower StrengthPower, Amount -1, TargetSide Self`；
- `ChanceEnabled = true`，`ChancePercent = 50`，没有概率公式；
- 这个状态会被施加到敌人身上。

## 原因

自定义状态共享概率判定以前生成：

```csharp
double __chanceRoll = base.Owner.Player.RunState.Rng.Niche.NextDouble() * 100.0;
```

以及「概率各自独立」分支的 `base.Owner.Player.RunState...`。

状态类里的 `base.Owner` 是**这个状态挂着的生物**。当状态挂在敌人身上时
`base.Owner.Player == null`（只有玩家 / 召唤物的主人能取到 Player），
所以任何勾了「概率生效」的效果一执行就会空引用，后面的伤害 / 状态逻辑被中断。

## 修复

- 自定义状态 / 能力牌的概率掷骰改为从持有者的 `CombatState` 取 RunState：

  ```csharp
  base.Owner.CombatState.RunState.Rng.Niche.NextDouble()
  ```

  `CombatState.RunState` 对敌人、玩家、宠物都是同一个对局级 RunState，
  既不会空引用，也保持同一局里可复现的 RNG 流。
- 覆盖：
  - 同组效果共用的 `__chanceRoll`；
  - 普通固定百分比 / 单条没有切片的回退分支；
  - `ChanceIndependent`（各自独立判定）分支；
  - 概率 = 状态层数（`base.Amount`）。
- `ProfileValidator` 不再把「自定义状态勾了概率生效」当作「一定拿玩家对象」来警告。
  仍然依赖 `base.Owner.Player` 的效果种类保持原警告。
- 其他链路（卡牌 / 遗物 / 药水）的玩家对象与 RNG 生成不变。

## 验证

- `dotnet build src/Sts2CharForge.App/Sts2CharForge.App.csproj -c Release`：0 错误。
- `--uicheck`：**5458 PASS / 0 FAIL**。
  - 新增「敌人 owner 的普通概率 / 独立概率走 CombatState RunState」断言；
  - 新增「只有概率条件不再误报玩家侧警告」断言。
- 实际加载提供的 `Carmenmod.json`（117 张卡、111 个自定义状态），重生成 `CarmenSinking`：
  源码现在包含
  `double __chanceRoll = base.Owner.CombatState.RunState.Rng.Niche.NextDouble() * 100.0;`
  和 `if (__chanceRoll >= 0 && __chanceRoll < 50)`，不再有 `base.Owner.Player.RunState`。
- 未使用原多人对局在游戏内完整重跑（日志来自多人模式，且其他 mod 的报错与此无关）；
  本轮以配置 + 生成源码 + 自检 + 编译验证为准。

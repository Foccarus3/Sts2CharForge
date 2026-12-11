# V0.3.198 — 费用是「消耗全部额外资源量（Y / X）」的卡，有资源却打不出伤害

用户报：卡「飞降暗杀」`CorvoAttanoCard4` 费用 1 + Y（消耗全部额外资源量），
伤害 15（升级 20），条件「拥有额外资源量至少 1 点」，进游戏有资源却**一点伤害都没有**。

## 真因：条件在「费用扣完」之后又判了一次

生成出来是：

```csharp
public override bool HasStarCostX => true;   // Y：打出时消耗全部额外资源量

protected override bool IsPlayable =>
    ((base.Owner?.PlayerCombatState?.Stars) ?? 0) >= 1;

protected override async Task OnPlay(...) {
    if (((base.Owner?.PlayerCombatState?.Stars) ?? 0) >= 1) {   // ← 这里已经扣成 0 了
        await DamageCmd.Attack(...);
    }
}
```

条件勾了「不满足时这张牌打不出去」：

- 它被正确写进 `IsPlayable`（打出**前**判，有 1 点资源就能打）；
- 但效果层又包了一层 `if`，而费用 `Y / X` 是在 `OnPlay` **之前**把资源全部扣掉的 ——
  进 `OnPlay` 时 `Stars = 0`，`0 >= 1` 为假，伤害整条被跳过。

所以表现是「卡能打出去、费用也扣了，但没有伤害」。

## 改法

这类「资源费用会在打出前改变条件值」的条件，只做 `IsPlayable`，**不再在效果层重复包 `if`**：

```csharp
protected override bool IsPlayable =>
    ((base.Owner?.PlayerCombatState?.Stars) ?? 0) >= 1;   // 打出前判

protected override async Task OnPlay(...) {
    await DamageCmd.Attack(...);   // 已经通过 IsPlayable，直接执行
}
```

范围严格限制在：

- 卡牌链；
- 条件种类 = **`ExtraResourceAtLeast`**；
- 勾了「不满足时这张牌打不出去」；
- 并且条件不需要 `cardPlay` 目标、不是 `Fatal`（这类仍然保留效果层守卫）。

其它条件（手牌数 / 上一张牌 / 指定敌人 / 斩杀…）生成文本不变，从工程恢复也不受影响。

## 验证

用这张卡的配置生成：

```csharp
public override bool HasStarCostX => true;
protected override bool IsPlayable => (((base.Owner?.PlayerCombatState?.Stars) ?? 0) >= 1);
await DamageCmd.Attack((base.IsUpgraded ? 20m : 15m)) ...   // 不再被 if (Stars >= 1) 包住
```

- 完整工程（含该卡）对 v115 `sts2.dll` 构建：**0 错误**；
- `--uicheck`：**5246 PASS / 0 FAIL**
  - 费用 X 时「资源≥1」只做 IsPlayable、不包住伤害（`Stars` 只被引用 2 次：IsPlayable + 描金边）
  - IsPlayable 仍然要求至少 1 点资源（没资源打不出去）

## 使用说明

- 这张卡现在：有 ≥1 点额外资源量 → 能打出、消耗全部资源、造成 15/20 伤害；没有资源 → 打不出去（和卡面红字一致）；
- 如果你确实想要「扣完资源后还要再判一次资源」的效果，请把条件勾成「不满足时这条效果不生效」（而不是「打不出去」），那条会保留效果层判断。

## 版本

```text
V0.3.198
```

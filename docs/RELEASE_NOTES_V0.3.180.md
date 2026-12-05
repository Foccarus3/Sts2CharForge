# V0.3.180 — 斩杀条件识别不了插件效果的伤害（被校验器拦住）

用户报：

> 斩杀好像不能识别插件的伤害，导致拦住

错误原文：

> 卡牌「Nori(无限升级)」有一条效果勾了「斩杀」，但它**前面没有任何造成伤害的效果** …

## 一、真因

「斩杀」条件以前只认生成端自己发出的那一条 **`DamageCmd.Attack`**：只有它会把
`AttackCommand` 记进 `__lastAttack`，判据也只看 `__lastAttack.Results…WasTargetKilled`。
插件效果的 emit 是插件自己的 C# 模板，生成端拿不到它的 `AttackCommand` —— 于是：

- **校验器**认为「前面没有造成伤害」→ 直接拦住（这次报的就是它）；
- 就算放行，`__lastAttack` 也永远是 null → 条件永远不成立（静默不生效）。

## 二、改法

### ① 校验器认插件伤害

新增判据 `EffectDealsDamage`：

- 本体：`Damage`、对敌方的 `HpLoss`；
- 插件：`emit` 模板里出现 `DamageCmd.Attack` / `CreatureCmd.Damage` / `AttackCommand` / `DamageCmd.Damage`
  之一即算「造成伤害」（插件模板是任意 C#，编辑器不解析它，命中即放行，宁可放行也不误拦）。

### ② 斩杀运行时也能判插件伤害

斩杀判据加了一条**不依赖 AttackCommand** 的：

```csharp
bool __fatalAliveAtStart = cardPlay.Target?.IsAlive == true;   // 打出时目标还活着
...
if ((__lastAttack is not null && __fatalOk && __lastAttack.Results…WasTargetKilled)
    || (__fatalAliveAtStart && __fatalOk && cardPlay.Target is { IsAlive: false })) { … }
```

含义：**这次打出期间目标被打死了**（打出时活着、现在死了）也算斩杀 —— 不管伤害来自本体攻击、
插件模板、还是别的什么。`__fatalOk`（目标是否允许触发斩杀）改成 OnPlay 开头就先算好
（以前是在每条伤害前算，插件伤害那条路永远算不到）。

「斩杀死 → 回手」那条跨钩子字段（`__fgFatalThisPlay`）同步用同一套 OR 判据。

## 三、验证

`--uicheck` 新增 2 条断言、更新 4 条旧断言：

| 断言 | 结果 |
|---|---|
| 插件 emit 调了伤害 API → 算「造成伤害」；治疗不算 | 通过 |
| `EffectDealsDamage` 认本体伤害 / 对敌失去生命，不把格挡当伤害 | 通过 |
| 斩杀判据 = 本体 WasTargetKilled **或**「这次打出期间目标被打死」 | 通过 |
| 斩杀死回手字段同一套 OR 判据 | 通过 |
| （旧）没伤害的卡仍被拦住 / 遗物上仍报错 / 抽到牌时费用仍报错 | 通过 |

```text
V0.3.180 开发版 --uicheck：5182 PASS / 0 FAIL
```

另外真做了一个测试插件（effect `emit` 里调 `CreatureCmd.Damage`）+ 一张「插件伤害 → 斩杀时获得格挡」的卡：

- 校验器不再报斩杀错误；
- 生成的卡里是：

```csharp
bool __fatalOk = cardPlay.Target is null || cardPlay.Target.Powers.All(pm => pm.ShouldOwnerDeathTriggerFatal());
bool __fatalAliveAtStart = cardPlay.Target?.IsAlive == true;
await CreatureCmd.Damage(choiceContext, cardPlay.Target, (decimal)9m, ValueProp.Move, null, null);
if (((__lastAttack is not null && …WasTargetKilled) || (__fatalAliveAtStart && __fatalOk && cardPlay.Target is { IsAlive: false }))) { … }
```

- 整个工程 `dotnet build`：**0 错误**。

## 四、注意

- 插件伤害如果**打的是「全体敌人」**（`cardPlay.Target` 为 null），新的「目标被打死」判据拿不到那个目标；
  这种情况请把插件效果的作用对象选「指定敌人」（`{foe}` = `cardPlay.Target`），或者用本体「造成伤害 + 全体敌人」
  （它走 `__lastAttack`，一直是支持的）。
- 更新后重新生成 + 重建即可，插件文件本身不用改。

## 版本

```text
V0.3.180
```

# V0.3.206 — 状态节点图的私有变量被生成成 base.Owner.Creature（CS1061）

用户构建日志：

```text
cs/Powers/PigExtraStrengthPower.cs(49,66): error CS1061:
“Creature”未包含“Creature”的定义
cs/Powers/PigExtraStrengthPower.cs(71,68)
cs/Powers/PigExtraStrengthPower.cs(95,64)
cs/Powers/PigPowerPigPot.cs(50,66)
cs/Powers/PigPowerPigPot.cs(58,70)
```

## 真因

不是「缺少 using」——编译器说的是 **`Creature` 类型本身没有 `Creature` 属性**。

节点图的【数值】节点在读取「私有变量」时，公式解析器默认把对象写成：

```csharp
base.Owner.Creature
```

这在**卡牌**链里成立（`base.Owner` 是 `Player`，`.Creature` 才是生物）；
但在**自定义状态**链里，`base.Owner` **本身就是 `Creature`**，于是生成：

```csharp
PigVars.Get_FirstCardCnt(base.Owner.Creature)
//                              ^^ Creature 没有 .Creature
```

受影响的是卡门这两只状态：

- `PigExtraStrengthPower`
- `PigPowerPigPot`

它们的【数值】节点直接/间接读取私有变量 `FirstCardCnt` / `IfGiveExSrth` / `ExPowerRnd`。

## 改法

节点图每条链开头本来就声明了统一的 `__fgSelf`：

```csharp
Creature __fgSelf = base.Owner;              // 状态链
Creature __fgSelf = base.Owner.Creature;     // 卡牌 / 遗物 / 药水链
```

所以节点图里的私有变量读取统一改成 **`__fgSelf`**：

- `ForgeGraphGen.ValueVar`（【数值】节点公式）
- `ForgeGraphGen.CardFormulaExpr`
- `ForgeNumbers.Resolve`（节点图各数值栏的运行时公式）

卡牌 / 遗物 / 药水 / 状态四条链都适用，不再出现 `base.Owner.Creature` 在状态里变成 `Creature.Creature`。

## 验证

```text
开发版 --uicheck：5272 PASS / 0 FAIL
```

新增断言：

- 状态节点图读私有变量 → 生成 `Get_priv(__fgSelf)`；
- 不生成 `Get_priv(base.Owner.Creature)`。

另外把 EdrsGooglePig 存档里全部自定义状态的生成源码扫了一遍：
`base.Owner.Creature.Creature` / `.Creature.Creature` 出现次数 = **0**。

## 说明

- 这 5 个错误修好后，日志里剩下的都是**其它校验项**（例如本机找不到召唤物图片、
  「肥胖 / 瘦削」的 `FinalDamageBeforeBlock` / `IsPlayerTurn` 需要换成当前版本支持的时机、
  `ThisPowerAmount` 不是内置读数），不是同一条编译错误；
- 那些属于存档内容/版本差异，需要按校验器提示逐条调整。

## 版本

```text
V0.3.206
```

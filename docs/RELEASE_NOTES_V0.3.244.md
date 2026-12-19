# V0.3.244 — 锻造卡多个同类效果时，升级增量只加到第一个变量（拟态+ 图鉴 44 / 46 的真因）

## 用户报告

> 为什么这张牌在图鉴里的数值和生成器内填写的不一致
>
> 截图：拟态+：造成 **44** 点伤害并回复 **0** 点生命或造成 **46** 点伤害。
> 存档：`Carmenmod (14).json`，卡牌「拟态」`CarmenMimicry`。

## 真因（数值 44 / 46）

这份锻造卡的两块布：

| | 伤害 1 | 伤害 2 | 回复 |
|---|---:|---:|---|
| 升级前 `ForgeGraph` | 23 | 46 | `ThisCardDamage`（Value 节点） |
| 升级后 `UpgradedForgeGraph` | 30 | 60 | `ThisCardDamage` |

生成器已经正确读出「升级增量」= 30-23 = **+7**、60-46 = **+14**，并生成了：

```csharp
new ForgeFormulaDamageVar(23m, ..., 7m),
new ForgeFormulaDamageVar("Damage2", 46m, ..., 14m),
```

但 `OnUpgrade` 里实际生成的是：

```csharp
base.DynamicVars["Damage"].UpgradeValueBy(7m);
base.DynamicVars["Damage"].UpgradeValueBy(14m);   // ← 本该是 Damage2
```

于是图鉴（本体按 CanonicalVars / OnUpgrade 显示）显示：

- 第一个 Damage：23 + 7 + 14 = **44**
- 第二个 Damage2：46 + 0 = **46**

而真正打出升级卡时，`ForgeGraphOnPlayUpgraded` 走升级后节点图用的是 **30 / 60** ——
所以「图鉴数值」和「生成器填的 / 实际打出的数值」不一致。

**根因代码**：`CSharpCodeGen` 里 `var upgradeable = ... .Concat(ForgeGraphGen.CardValueEffects(c)...)`。
`CardValueEffects(c)` 每次调用都 `new` 一批新的 `EffectSpec`；前面建立 `cardVars` 名字映射时用的是
`graphDescVars` 那批对象。`OnUpgrade` 用新对象去查 `cardVars` 查不到 → `VarNameOf(e, cardVars)`
退回基础名 `"Damage"`，两条同名效果都写到 `Damage` 上。

**V0.3.244 改法**：升级增量列表复用前面的 `graphDescVars` 同一批对象：

```csharp
.Concat(graphDescVars.Where(e => e.UpgradeAmount != 0 && !HasNoDynamicVar(e)))
```

修复后，`拟态+` 的图鉴显示应为 **30 / 60**，升级增量分别写在 `Damage` / `Damage2` 上。

## 关于截图里的「回复 0」

这个 0 **不是**上面的增量 bug：

- 回复效果的数值口接的是【数值】节点 `ThisCardDamage`（本张牌这一次实际造成的伤害）；
- 图鉴 / 悬停只能做「打出前预览」，还没有实际造成伤害，`ThisCardDamage` 的预览值固定按 0 计
  （源码注释 V0.2.194 已有此约定；不能拿 30 / 60 冒充，因为可能被格挡、易伤等改变）；
- 真正打出时 `ForgeGraphOnPlay` / `ForgeGraphOnPlayUpgraded` 是：

  ```csharp
  decimal ... = ((decimal)this.ForgeThisCardDamage);
  await CreatureCmd.Heal(__fgFoe, ...);
  ```

  会按刚刚实际造成的伤害回血，不是 0。

因此这一栏不是数值填错，也不是升级后没生效；如果不想图鉴里显示 0，建议把自定义描述里的
`{Heal:diff()}` 换成人话（例如「并回复等同于所造成伤害的生命」），不要依赖实时无法预览的读数。

## 日志

`日志_2026-12-19_00-19-42.log` 中没有与「拟态」/ `CarmenMimicry` 相关的异常或本地化报错
（里面可见的是其它 mod 的补丁 / 本地化问题，和这张卡的数值不一致不是同一条）。本问题由
生成的 C# 源码直接定位。

## 验证

- 重新生成 `CarmenMimicry` 源码断言：
  - `base.DynamicVars["Damage"].UpgradeValueBy(7m);`
  - `base.DynamicVars["Damage2"].UpgradeValueBy(14m);`
- 新增 `--uicheck` 断言：合成一块「两个 Damage 效果、升级前后 23/46 → 30/60」的锻造卡，
  生成源码的升级增量必须分别落到 `Damage` / `Damage2`（修改前会都写 `Damage`）；
- 开发版 `--uicheck`：**5358 PASS / 0 FAIL**；
- 未在游戏内实际开局验证。

## 版本

```text
V0.3.244
```

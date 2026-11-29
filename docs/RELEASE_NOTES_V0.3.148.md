# V0.3.148 — 「获得金币」填了负的公式（`-参数`）在游戏里该扣不扣

## 一、问题（用户报）

> 如果在获得/失去金币的时候，公式里面填一个「-参数」，好像生成器不能识别这个参数是正是负，
> 就会默认这个公式是正的，使用 GainGold 的函数好像这样是不能正常地扣除金币的。

现场（用户给的 `PigGoldErosionPower.cs`）：

```csharp
decimal __fgAmt2acb1d = -(((decimal)base.Amount));   // 【效果】数值（公式：-ThisPowerAmount）
await PlayerCmd.GainGold(__fgAmt2acb1d, __fgPlayer);  // ← 传了个负数进去
```

## 二、真因

本体的 `PlayerCmd.GainGold` / `GainEnergy` 第一句就是 **`if (!(amount > 0m)) return;`** ——
传负数**什么都不做**（不是扣钱）。要扣必须走 `PlayerCmd.LoseGold` / `LoseEnergy`。

生成端只在**生成期能折出正负**的时候才分两支
（字面量 `-3`、纯常数公式 `2-5` 都会正确生成 `LoseGold(Math.Abs(…))`）；
而公式里带**运行时量**（`-ThisPowerAmount`、`-MyGold`、`-X`…）时折不出正负，
以前一律按「获得」生成 → 负数公式**静默失效**，金币该扣不扣。

（「获得金币」这条效果本来写的就是「负数 = 扣除」，所以用户这么写完全合理。）

## 三、改法

这类「正负要到运行时才知道」的公式，改成**运行时按符号分两支**（先落局部变量，只求值一次）：

```csharp
{ decimal __fgGold = -(((decimal)base.Amount));
  await (__fgGold >= 0m ? PlayerCmd.GainGold(__fgGold, __fgPlayer)
                        : PlayerCmd.LoseGold(-(__fgGold), __fgPlayer)); }
```

应用到四条链：

| 链 | 位置 |
|---|---|
| 卡牌 / 诅咒 / 先古卡效果 | `CSharpCodeGen.GainGoldLine`（作用对象是队友 / 全部友方也照样分） |
| 遗物 / 药水 | 同上一份 |
| 自定义状态触发效果 | `CustomPowerGen` 以前**手抄**了一份金币行 → 改成复用同一份 |
| 锻造节点图 | `ForgeGraphGen` 的 Gold 节点（用户这次踩的就是它） |

顺带把**能量**（`GainEnergy` 同样是「非正数直接返回」）和**额外资源量**（`GainStars` 传负数会**抛异常**）
也按同一套处理 —— 公式算出负数时：正 = 获得、负 = 失去。

**字面量 / 纯常数公式的输出一个字符都不变**（老存档红线）：
`GainGold(...)`、`LoseGold(Math.Abs(...))` 这些老写法原样保留，只有「生成期折不出的公式」才用新分支。

## 四、验证

`--uicheck` 新增 6 条断言：

| 断言 | 结果 |
|---|---|
| 卡牌金币填 `-X` → 生成 `__fgGold` 分支（正 GainGold / 负 LoseGold），不再直接 `GainGold(负数)` | 通过 |
| （红线）金币字面量正数还是老写法 `GainGold(...)` | 通过 |
| （红线）金币字面量负数还是老写法 `LoseGold(Math.Abs(...))` | 通过 |
| 锻造图金币节点填运行时公式 → 同样分两支（用户实际场景） | 通过 |
| （红线）锻造图金币字面量负数还是老写法 `LoseGold(3m…)` | 通过 |
| 自定义状态触发链的金币也分两支（不再手抄一份） | 通过 |

```text
V0.3.148 开发版 --uicheck：5047 PASS / 0 FAIL
```

另外真生成了一份工程（卡牌自己 / 卡牌全队 / 自定义状态 / 遗物 / 锻造图 五处都用 `-X` 之类的运行时公式），
`dotnet build`：**0 错误**。

## 五、用户这边

更新到 V0.3.148 → **重新「生成工程」并重新构建 mod**。存档不用改：

- 公式 `-ThisPowerAmount` / `-MyGold` / `-X` 这类现在会**按运行时算出来的正负**决定加钱还是扣钱；
- 字面量正数 / 负数照旧（生成文本没变）。

## 版本

```text
V0.3.148
```

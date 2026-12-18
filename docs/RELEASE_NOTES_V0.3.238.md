# V0.3.238 — 变量条件里的金币 / 生命等实时读数按公式求值

## 用户报告

变量取值为金币数量（变量公式 `MyGold`），条件选「某个范围的变量的值大于等于 N 时」，
金币大于 N 时卡牌仍无法打出。

## 真因

`luotaiMod.json` 里的变量：

```text
luoquanmodM = MyGold   [本局] [公共]
```

当前变量页的 `Formula` 是**初值 / 复位公式**。`ForgeVarsGen` 会把能折成常数的公式算成初值；
`MyGold` 这种运行时读数折不出来，生成的代码就是：

```csharp
private static int _luoquanmodM = 0;
public static int luoquanmodM { get => _luoquanmodM; ... }
```

变量没有通过「变量」效果写入时，存储值一直是 0。
而 `VarAtLeast` / `VarReached` 的条件表达式原来直接读存储值：

```csharp
protected override bool IsPlayable => (LuotaiVars.luoquanmodM >= 100m);
```

所以无论当前金币是多少，条件都不成立 → `IsPlayable` 恒为 false → 卡牌打不出去。

### 附件存档的另一个状态

附件里卡牌「投资」（`LuotaiCard57`）第 1 条效果的 Condition 实际保存为：

```text
Kind = None
VarNames = luoquanmodM
Amount = 100
AmountFormula = 100
WhenUnmet = Unplayable
```

即：**条件种类现在是「无条件」**，但还残留变量名和 N。按这份存档原样生成时，条件不会生成
（只会按无条件处理），因此如果是这份存档直接生成，这一条不会拦卡牌。
这通常是之前条件下拉被改回「无条件」后留下的残值；需要重新把条件选回
「某个范围的变量的值大于等于 N 时」。V0.3.238 起校验器发现「无条件却残留变量名」会给出警告。

## 改法

1. **运行时公式变量在条件里实时求值**：
   - 在 `CSharpCodeGen.ConditionExpr` 里，变量条件（`VarAtLeast` / `VarReached` / `VarChanged`）
     如果变量的公式生成期折不成初值（含 `MyGold`、`MyHp`、`Turn`、`X / Y`、运行时参数等），
     就把公式直接内联成当前玩家 / 当前对象的 C# 表达式，不再读存储值。
   - 例：`MyGold` 生成：

     ```csharp
     ((((decimal)(base.Owner?.Gold ?? 0))) >= ((100m)))
     ```

   - `MyGold` 直接读当前金币；金币 ≥ 100 时条件成立，金币低于 100 时不成立；
   - 支持引用其它动态公式变量（递归展开，带循环保护）；
   - 常量初值计数器（如 `cnt = 2`）仍然读存储值，不会变成恒等于初值；
   - 变量实际存储 / 写入的逻辑未改，变量页的提示补充了「这类动态公式在变量条件里实时求值」。
2. **校验器警告**：`Condition.Kind = None` 但 `VarNames` 非空时警告「条件种类是无条件，
   还留着变量名 … 这条条件不会生效，请重新选成某个变量的值大于等于 N 时」。
3. 变量页提示文字更新，说明动态公式在「变量到达 / 大于等于 / 变化」条件里会按公式实时求值。

## 验证

- 开发版 `--uicheck`：**5342 PASS / 0 FAIL**；
- 新增断言：
  - `MyGold` 变量 + `VarAtLeast 100` 生成条件包含当前金币表达式 `base.Owner?.Gold ?? 0`，
    不读取复位成 0 的存储值；
  - 普通计数器变量仍生成 `Get_uiCnt(base.Owner.Creature) >= 2m`，不把计数器变成恒等初值；
  - `Condition.Kind=None` 残留 `VarNames` 时校验器给出警告。
- 用含上述金币变量条件的探针工程完整生成并 `dotnet build`：**0 错误**。
- 未在游戏内实际开一局验证。
- 你的整份 luotaiMod 存档引用了本机不存在的 `E:` 美术/音频、以及 `ApplyTakeover` /
  `MaxEnergyUpCombat` 插件效果，本机不能原样完整生成，因此没有把你的整份工程构建当作验证；
  验证用的是同结构的探针工程。

## 安装后要做什么

1. 更新到 V0.3.238；
2. 打开你的存档 →「投资」的第 1 条效果 → 条件下拉重新选「某个范围的变量的值大于等于 N 时」，
   变量名填 `luoquanmodM`，N 填 `100`（或公式填 `100`），保存；
3. 重新「生成工程 → 构建 + 安装」。旧工程需要重建，生成器修复才生效。

## 版本

```text
V0.3.238
```

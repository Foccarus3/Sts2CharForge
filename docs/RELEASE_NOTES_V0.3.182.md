# V0.3.182 — 锻造图里的「斩杀」条件编译失败（CS0103：`__fatalAliveAtStart` 不存在）

用户报（别人的构建日志，`RukayukiCardrureto.cs` 第 52 / 84 行）：

```text
error CS0103: 当前上下文中不存在名称"__fatalAliveAtStart"
```

## 一、真因：斩杀的两个「声明点」漏了一个

V0.3.180 给斩杀加了一条判据「这次打出期间目标被打死了」（插件伤害也能算），
表达式里用到 `__fatalAliveAtStart`。但声明点只有一处：

- **卡牌 OnPlay**：`usesFatal` 为真时声明 ✓
- **锻造图的执行点**（`ForgeGraphGen` 序幕）：只声明了 `__lastAttack` / `__fatalOk` ✗

而且 `usesFatal` 以前只扫 `c.Effects` / 整张牌条件，**图里的【条件】= 斩杀**不算 —— 于是：

- 图里的斩杀判据引用了没声明的 `__fatalAliveAtStart` → CS0103；
- 就算声明了，旧表达式里还直接写了 `cardPlay.Target` —— 图上有些执行点（例如「被保留」那种钩子）
  根本拿不到 `cardPlay`，同样会 CS0103。

## 二、改法

### ① 判斩杀用的目标统一成变量 `__fatalTarget`

条件表达式不再直接写 `cardPlay.Target`，只引用 `__fatalTarget`：

```csharp
Creature? __fatalTarget = cardPlay.Target;   // 拿得到 cardPlay 的执行点
bool __fatalOk = __fatalTarget is null || __fatalTarget.Powers.All(pm => pm.ShouldOwnerDeathTriggerFatal());
bool __fatalAliveAtStart = __fatalTarget?.IsAlive == true;
...
if ((__lastAttack is not null && __fatalOk && …WasTargetKilled)
    || (__fatalAliveAtStart && __fatalOk && __fatalTarget is { IsAlive: false })) { … }
```

拿不到 `cardPlay` 的执行点（图上某些钩子 / 校验器本来就会拦住的组合）：

```csharp
Creature? __fatalTarget = null;   // 这个执行点没有「打出时选中的目标」：斩杀条件不会成立
bool __fatalOk = false;
bool __fatalAliveAtStart = false;
```

### ② 两个声明点都补齐

- 卡牌 OnPlay 序幕；
- `ForgeGraphGen` 图序幕（每个执行点各一份）。

### ③ `usesFatal` 把图里的斩杀也算上

`c.Effects` / 整张牌条件 / **`ForgeGraph` / `UpgradedForgeGraph` 里的【条件】=斩杀** —— 任意一处用到就声明。

### ④ 「从工程恢复」跳过新增的两行辅助语句

`ProjectRecovery` 的辅助语句忽略清单加上 `Creature? __fatalTarget =` / `bool __fatalAliveAtStart =`
（不然回读会多出两条「没认出来的语句」）。

## 三、验证

`--uicheck` 新增 2 条断言、更新 3 条旧断言：

| 断言 | 结果 |
|---|---|
| 锻造图里的「斩杀」条件也会声明 `__fatalTarget` / `__fatalAliveAtStart`（OnPlay + 图方法各一份） | 通过 |
| 斩杀判据只引用 `__fatalTarget`，不再直接写 `cardPlay.Target` | 通过 |
| （旧）OnPlay 声明 / 判据组合 / 斩杀死回手字段 | 通过 |
| （旧）无伤害拦截 / 遗物拦截 / 恢复回读 | 通过 |

```text
V0.3.182 开发版 --uicheck：5185 PASS / 0 FAIL
```

另外真做了一张「锻造图：造成 9 伤害 → 斩杀时获得 5 格挡」的卡并生成整个工程：

- 图方法和 OnPlay 里各有一份 `__fatalTarget` / `__fatalAliveAtStart` 声明；
- `dotnet build`：**0 错误**。

## 四、注意

- 那位朋友当前手工补的两行会在**重新生成后消失** —— 更新到 V0.3.182 后重新生成 + 重建即可，
  不需要再手补（他那边用的是 V0.0.10 的旧 bundle，建议整套换最新）。
- 老存档生成文本只在「用了斩杀」的卡上变化（多了 `__fatalTarget` 那两行），其它卡一个字不变。

## 版本

```text
V0.3.182
```

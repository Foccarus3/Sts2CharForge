# V0.3.211 — 遗物触发次数限制（单回合 / 单场战斗 / 本局 N 次）

用户要求：遗物属性新增一个下拉菜单 + N 数值框：

1. 默认无限制
2. 单回合仅触发 N 次
3. 单场战斗仅触发 N 次
4. 本局触发 N 次后失效

## 界面

「遗物」页 → 选中遗物 → 遗物属性里新增：

```text
触发次数限制
[默认无限制 / 单回合仅触发 N 次 / 单场战斗仅触发 N 次 / 本局触发 N 次后失效]
N（最多触发几次） [1]
```

- 只有选了限制模式才显示 N 输入框；
- N 最小 1；
- 锻造遗物的属性模板也有同样的两栏。

## 生成行为

选限制模式时，遗物类里多出：

```csharp
private static int __forgeLimitUses;
private static string __forgeLimitTurn = "";
private static string __forgeLimitCombat = "";
private static object? __forgeLimitRun;

private bool __ForgeRelicLimitUse()
{
    // 本局：RunState 变了 → 清零
    // 单场战斗：CombatManager.CurrentCombatId 变了 → 清零
    // 单回合：当前回合号 / CombatId 变了 → 清零
    if (__forgeLimitUses >= N) return false;
    __forgeLimitUses++;
    return true;
}
```

触发体里：

```csharp
if (__ForgeRelicLimitUse())
{
    // 这只遗物的效果
}
```

- 单触发时机、多触发时机（满足一个 / 全部满足）都生效；
- 锻造节点图自己生成的遗物钩子也生效（嵌进遗物触发时机的图只计一次）；
- 默认「无限制」**一个字符都不生成**，老存档生成结果不变；
- 本局 N 次用完后，效果不再执行（遗物图标本身不做灰化）。

## 复位口径

- 单回合：当前玩家回合号变化，或进入另一场战斗；
- 单场战斗：`CombatManager.CurrentCombatId` 变化；
- 本局：`RunState` 对象变化（新开一局 / 读另一局）；
- 计数是每个遗物类的静态字段，联机两端各自确定性执行。

## 验证

```text
开发版 --uicheck：5282 PASS / 0 FAIL
部署版 --uicheck：5282 PASS / 0 FAIL
```

新增断言：

- 默认无限制 / N=1；
- 单回合 N=2 → 生成计数 + `__ForgeRelicLimitUse()` 守卫；
- 默认无限制 → 不生成限制字段（红线）；
- 下拉有 4 档。

另生成并构建三份工程：

- 单触发时机 + 单回合 N=2：**0 错误**；
- 多触发时机 + 单场战斗 N=2：**0 错误**；
- 锻造节点图遗物 + 单场战斗 N=2：**0 错误**。

## 版本

```text
V0.3.211
```

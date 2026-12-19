# V0.3.246 — 非全局变量在战斗结束时也复位（出战斗后卡面不再带着上一场的成长值）

## 用户报告

> 现在的变量是进战斗的时候非全局变量会归0，但是战斗结束的时候不会。
> 这会导致有些成长类型的牌在出战斗的时候显示数值偏高，能不能改成在战斗结束的时候也进行一次归零

## 真因

变量页的 `ForgeVarsGen.ResetPatchSource` 以前只给 `Hook.BeforeCombatStart` 打了 `ResetCombat()` 前缀补丁，
以及新开一局 / 读档的 SetUp 补丁。非全局变量是静态字段：

- 战斗里被写大（如成长牌每打一次 +N）；
- 打赢后变量没有复位；
- 结算 / 地图 / 牌组悬停里引用该变量的卡面读到上一场的高值 → 显示偏高；
- 要等到下一场战斗开始 `BeforeCombatStart` 才复位。

## 改法

`ForgeVarsGen.ResetPatchSource` 新增一个 Harmony 后缀补丁：

```csharp
[HarmonyPatch(typeof(MegaCrit.Sts2.Core.Hooks.Hook), nameof(Hook.AfterCombatVictory))]
public static class <角色>ForgeVarsResetCombatEnd
{
    static void Postfix(IRunState runState)
    {
        if (runState.Players.Any(p => p.Character is <角色>))
            <角色>Vars.ResetCombat();
    }
}
```

选择 `Hook.AfterCombatVictory` 的后缀，是因为它位于：

1. `Hook.AfterCombatEnd`（战斗中的「战斗结束时 / 战斗胜利后」效果都先跑完）
2. `Player.AfterCombatEnd()`（清状态、牌堆）
3. `Hook.AfterCombatVictory`

之后才归零 —— **所有战斗结束钩子仍能读到战斗中的变量值**，随后才恢复初值。

`ResetCombat()` 原有行为不变：

- **非全局公共变量**：回到各自初值（初值公式有值就回初值，不是无脑 0）；
- **非全局私有变量**：清空本场的内存字典（每个 Creature 一份的临时值）；
- **全局变量**：完全不动（仍是本局内跨战斗保留，新开一局由原 `ResetRun` 清）。

## 覆盖范围

- 覆盖正常打赢后的 `Hook.AfterCombatVictory` 路径；
- 本体的「打输」走 `CombatManager.ProcessPendingLoss`，**不会调用** `AfterCombatVictory`；
  但打输后重开新局仍由原有 SetUp / `ResetRun` 复位；
- 战斗开始时原有的 `BeforeCombatStart` 复位仍保留（双保险）。

## 验证

- 新增 `--uicheck` 断言：`ResetPatchSource` 同时含
  - `Hook.BeforeCombatStart` → `ResetCombat()`
  - `Hook.AfterCombatVictory` → `ForgeVarsResetCombatEnd` Postfix → `ResetCombat()`
  - 原有四个 SetUp 全局变量补丁不变
- 生成含该补丁的探针工程（含公共非全局变量）并 `dotnet build`：**0 错误**；
- 开发版 `--uicheck`：**5363 PASS / 0 FAIL**；
- 部署版 `--uicheck`：**5362 PASS / 0 FAIL**；
- 未在游戏内实际开局验证。

## 版本

```text
V0.3.246
```

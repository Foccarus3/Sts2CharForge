# V0.3.224 — 修复「敌方死亡时召唤的宠物」守卫没挂上 / 宠物不替主人承伤

用户反馈：宠物的「替主人抗伤」没有生效。截图里工蜂宠物已经在场，但主人（卡门）仍然掉了 75 血。
日志 `godot2026-12-16T01.47.54.log` 的关键顺序：

- `Carmenmod (13).json` 的 `CarmenSpore`（孢子）描述明确写着：**自己死亡后……召唤工蜂（玩家方召唤物）**；
- 日志 L2830–2833：工蜂场景被加载（宠物被召唤）；
- 日志 L2840：`CarmenSpore` 状态被移除；
- 日志 L2851：Boss 还在 `RESPAWN_MOVE`（阶段复活），战斗继续。

## 真因

生成的 `XxxCmd.Summon` 里，新宠物的守卫是：

```csharp
await PowerCmd.Apply<...ForgePetGuardianPower>(choiceContext, pet, 1m, null, null);
```

但本体 `PowerCmd.Apply<T>` 第一句是：

```csharp
if (CombatManager.Instance.IsEnding)
    return null;
```

Boss 死亡、还没有复活的那一瞬间，场上没有活着的「主敌人」，`CombatManager.IsEnding` 可以为
true。此时：

- `CreatureCmd.Add` 仍能把工蜂宠物加入战斗（它只检查 `IsInProgress`）；
- `PowerCmd.Apply<守卫>` 却**静默返回 null**（没有任何报错）；
- 于是宠物成功出现，但身上**没有守卫 Power**；
- Boss 复活后继续攻击，宠物不会替主人承伤。

另外，`Summon` 的「宠物已经活着」分支之前只加最大生命就直接返回，同样不会补挂守卫。

## 改法（生成器）

1. 新召唤 / 已经在场的宠物都调用同一段守卫确保逻辑：
   - 先正常 `PowerCmd.Apply<守卫>`；
   - 如果仍没有该 Power，并且宠物还活着、还在战斗里，直接补挂：

   ```csharp
   MegaCrit.Sts2.Core.Models.ModelDb.Power<...ForgePetGuardianPower>()
       .ToMutable()
       .ApplyInternal(pet, 1m, silent: true);
   ```

   这个守卫是隐藏的内部标记（`IsVisibleInternal => false`），不需要施加钩子，因此可以直接
   `ApplyInternal`，保证 Boss 阶段复活后宠物仍然能承伤。

2. 卡牌 / 状态里显式「伙伴替主人承伤（开）」效果也补上同样的兜底，避免在 `IsEnding` 窗口里
   开关守卫被吞掉。

## 验证

- 开发版 / 部署版 `--uicheck`：**5311 PASS / 0 FAIL**；
- 新增断言：召唤命令里有 `ApplyInternal` 兜底，且「宠物已在场」分支也会补挂守卫；
- 另生成含「召唤宠物 + 勾选替主人承伤」的最小工程并构建：**0 错误**；
- 未在游戏里实际复现「Boss 死亡 → 复活 → 工蜂承伤」完整流程（本次验证的是生成源码、最小工程构建和自检）。

## 使用提示

请用 **V0.3.224** 重新「生成工程」→「构建 + 安装」，再进游戏确认工蜂承伤。
如果仍然不生效，请把当前 `Carmenmod` 的 JSON 或生成工程里的 `cs/Pet.cs` 发来；需要确认工蜂
是否确实由 `CarmenWorkerBeeCmd.Summon` 召出，以及守卫 Power 是否在它身上。

## 版本

```text
V0.3.224
```

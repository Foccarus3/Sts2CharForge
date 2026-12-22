# V0.3.266 — 新效果「增加能量上限」（可扣上限）+「作用于全局」跨战斗

## 用户要求

> 那加个效果“增加能量上限”，可以填负值，负值为扣除，并且加个作用于全局的勾选项，默认不勾，勾了之后在本局游戏中跨战斗生效

## 新增

### 1. 效果「增加能量上限（负数 = 扣除）」

- 效果列表里新增 `MaxEnergy`，位置在「获得能量」后面。
- 数值范围 -99 ~ 99：正数加每回合的能量上限，负数扣每回合的能量上限。
- 它**不是**「获得当前能量」：只改每回合的上限；当前剩余能量不会立即补满或扣掉，下一次回合开始
  `ResetEnergy` 时按新上限恢复能量。
- 支持普通效果共用的数值公式、升级增量、生效次数、概率等（和同列表里的其它数值效果同一套生成路径）。
- 该效果固定作用于效果拥有者的玩家（卡牌 / 遗物 / 药水 / 自定义状态 / 锻造节点图都可用）；
  不显示「作用对象」下拉。自定义状态挂在召唤物身上时，会找召唤物的主人。
- 自定义状态链和锻造节点图也已经接上，不只是卡牌效果。

### 2. 「作用于全局」勾选框

- 只在「增加能量上限」效果上出现，**默认不勾**。
- 不勾：只记在**本场战斗**的账本里（按 `ICombatState` 存），战斗结束 / 下一场战斗自动清零；
- 勾上：记在**本局游戏**的账本里（按 `RunState` 的种子 + `Player.NetId`），跨战斗保留；
  新开一局清零（`RunManager.SetUpNewSingleplayer / SetUpNewMultiplayer` 前缀重置）；
  同一进程内读档同一局（同一种子）用 `EnsureRun` 保留。
- 和变量页的「全局」同口径：上面这份账本是运行时内存账本，不写入游戏存档；退出游戏 / 重开进程后
  静态账本从初值开始。这里说的「本局内跨战斗」= 同一次运行进程中跨战斗，不是跨游戏启动的永久属性。

### 3. 生成与回读

- 只有配置里用到 `MaxEnergy` 时才生成 `cs/MaxEnergy.cs`；老存档不产生新文件。
- 生成的 `<角色>ForgeMaxEnergy` 静态账本：
  - `Apply(Player? player, decimal amount, bool global)` 累加正 / 负上限；
  - 同时提供 `Creature?` 重载给自定义状态链（`base.Owner` 是 Creature）；
  - 本场账本用 `ConditionalWeakTable<ICombatState, Dictionary<ulong,int>>`；
  - 本局账本用 `RunState.Rng.StringSeed` + `Player.NetId` 定位，并带 `ResetRun / EnsureRun`。
- 新生成一个 Harmony 后缀补丁挂在本体 `Hook.ModifyMaxEnergy` 返回值上，把本场 + 本局两层加成
  一起加到每回合上限上；不生成看得见的状态 / 遗物，也不会占用状态栏或遗物栏。
- `ProjectRecovery` 能认回生成的 `ForgeMaxEnergy.Apply(..., true/false)` 语句，恢复
  `Kind = "MaxEnergy"`、数值以及 `Global` 勾选状态；数值变量名是 `MaxEnergy`（同牌第二条自动
  `MaxEnergy2` 别名）。
- 使用自定义描述时可写 `{MaxEnergy:diff()}`（卡牌动态变量）。自动描述会写「每回合能量上限增加 N 点 /
  减少 N 点」，全局时追加「（本局游戏内持续）」。

## 验证

- 生成探针 1：同时带「不勾全局 +1」和「勾全局 -2」两张卡 → 生成工程 `dotnet build` **0 错误**；
  `ProjectRecovery.FromProject` 回读数值 1 / -2，`Global=False / True`，`HasUnparsed=False`。
- 生成探针 2：自定义状态「玩家回合开始时 → 增加能量上限 -1（全局）」→ `dotnet build` **0 错误**；
  工程回读 `MaxEnergy` 数值 -1、`Global=True`。
- 生成探针 3：锻造节点图里的 `MaxEnergy` 效果 → `dotnet build` **0 错误**；回读图和 `Global=True` 保留。
- 开发版 `--uicheck`：**5410 PASS / 0 FAIL**（比 V0.3.265 的 5402 多 8 条：新增字段探针、
  自定义状态可用白名单数量、显隐和新效果的 5 条断言）。
- **未在游戏内实际打牌验证**：本机当前未做游戏内冒烟。静态账本 / Harmony 后缀是依据本体
  `Hook.ModifyMaxEnergy` 和 `PlayerCombatState.MaxEnergy` 的实际源码实现的，生成工程编译、
  项目回读与自检已通过；游戏内手感与实际回合结算仍需要实机确认。

## 生效方式

更新到 V0.3.266 → 在卡牌 / 遗物 / 药水 / 自定义状态 / 锻造节点图的效果里选「增加能量上限」→
需要跨战斗时勾「作用于全局」→ **重新生成工程 → 构建 + 安装**。老工程要看到新效果必须重新生成。
不勾全局的「增加能量上限」只在本场战斗生效。

## 版本

```text
V0.3.266
```

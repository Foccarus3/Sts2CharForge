# V0.3.257 — 下回合格挡改学「坚韧之环」：重复刚才实际拿到的格挡（含臂甲）

## 用户反馈

> 那为什么效果看着一样的坚韧之环的下回合格挡也吃呢

## 真因：看起来一样，实际实现不同

查看本体 `ToricToughness.cs` / `ToricToughnessPower.cs`：

```csharp
// ToricToughness.OnPlay
decimal blockAmount = await CreatureCmd.GainBlock(base.Owner.Creature, base.DynamicVars.Block, cardPlay);
PowerCmd.Apply<ToricToughnessPower>(...).SetBlock(blockAmount);
```

`blockAmount` 是 **GainBlock 的返回值（走完 Vambrace 翻倍、敏捷、虚弱后的实际量）**；
`SetBlock(blockAmount)` 把它存进 `ToricToughnessPower` 的 `BlockVar`（`ValueProp.Unpowered`）。
下回合 `AfterBlockCleared` 只是：

```csharp
await CreatureCmd.GainBlock(base.Owner, base.DynamicVars.Block, null);
```

所以有 Vambrace 时坚韧之环是：立即 5→10；下回合**原样重复这 10**（不是重新算一次 5 再被臂甲判一次）。
它看起来「下回合格挡也吃臂甲」，本质是**复制第一次已经翻倍后的实际格挡**。

我们生成的「无敌」之前用的是另一个实现：`NextTurnBlockPower` 下回合再拿原卡 `CardPlay` 走
`CreatureCmd.GainBlock(..., ValueProp.Move, __play)` 重新算一次。第一次 16→32 已经把 Vambrace
的每场一次用完，下回合自然只有 16。上一轮的说明只对「生成器旧实现」成立，没有对上坚韧之环的实现，
这次按本体方式改。

## 改法（只针对同牌同数值的「立即 Block + NextTurn Block」）

生成器在 OnPlay 中：

1. 记下立即 Block 前的 `base.Owner.Creature.Block`；
2. `await CreatureCmd.GainBlock(...)` 之后，算出这次实际拿到的格挡：
   `__fgSnapshotBlock = base.Owner.Creature.Block - __fgBlockBeforeSnapshot`；
3. 下回合格挡 `PowerCmd.Apply<ForgeBlockNextTurnPower>(..., __fgSnapshotBlock, ...)`，
   并对返回的 Power 调 `MarkSnapshot()`；
4. `ForgeBlockNextTurnPower.AfterBlockCleared`：
   - `__snapshot == true` → `CreatureCmd.GainBlock(base.Owner, base.Amount, ValueProp.Unpowered, null)`
     —— 和 `ToricToughnessPower` 一样直接重复快照值；
   - 否则仍走原 V0.3.221 的 `ValueProp.Move + 原卡 CardPlay` 动态结算。
5. 这类牌的卡面预览不再给 `Block2` 带 `ignoreCardSourceInPreview`：有臂甲时立即与下一回合
   都显示翻倍后的数字（和实际结算一致）。

限制：只有同牌、数值 / 公式与升级增量相同、无条件的立即自目标 Block 才生成快照；
「只有下回合格挡」的牌仍走动态判据（若臂甲还没被用，下回合仍会正常翻倍）；
立即 16 / 下回合 20 这种数值不同的仍走旧动态路径（不擅自把 20 改成 16 或 16 的快照）。

## 验证

- 用 `TheDemon (7).json` 生成 `TheDemonCard70` 源码：
  - 出现 `decimal __fgSnapshotBlock = 0m;`、`__fgBlockBeforeSnapshot`、实测差值赋值；
  - 延迟 Power 调用改用 `__fgSnapshotBlock`，随后 `__fgBlockSnapshotPower.MarkSnapshot()`；
  - `Block2` 不再带 `ignoreCardSourceInPreview: true`；
- `ForgeBlockNextTurnPower` 生成源码含 `__snapshot` 分支：
  `GainBlock(base.Owner, base.Amount, ValueProp.Unpowered, null)`；
- 同值快照探针工程 `dotnet build`：**0 错误**；
- 开发版 `--uicheck`：**5387 PASS / 0 FAIL**（新增 / 改写 V0.3.257 四条）；
- 未在游戏内实际打出「无敌」查看 32 / 32 的血条数值。

## 生效方式

更新到 V0.3.257 → **重新生成工程 → 构建 + 安装** → 用带 Vambrace 的战斗重试：
「无敌」打出时立即格挡应为 32，下回合开始也应再次获得 32。

## 版本

```text
V0.3.257
```

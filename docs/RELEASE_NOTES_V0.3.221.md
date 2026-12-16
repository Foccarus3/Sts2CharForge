# V0.3.221 — 下回合格挡吃完整格挡修正；临时增益重放按层撤回

用户提供 `TheDemon (4).json`、`godot (98).log` 和插件 `condboost_v1.1.0.zip`，反馈两个问题：

1. 下回合生效的格挡不吃敏捷、虚弱（Frail）和遗物「臂甲」（Vambrace），卡面数字变但实际格挡不变；
2. 卡牌「赤刃腾空」的临时增益被重放后，回合结束只扣回一层。

## 一、下回合格挡

### 真因（生成器）

「下回合生效」的格挡一直走本体自带的 `BlockNextTurnPower`：

```csharp
// 本体 BlockNextTurnPower.cs
await CreatureCmd.GainBlock(base.Owner, base.Amount, ValueProp.Unpowered, null);
```

这里有两个问题：

- `ValueProp.Unpowered`：敏捷 / 虚弱（Frail）等格挡修正不生效；
- 卡源传的是 `null`：遗物「臂甲」Vambrace 认不出这是卡牌给的格挡，不会翻倍。

卡面预览走的是正常的卡牌格挡修正，所以会出现「卡面数字变、实际效果不变」。

### 改法（生成器）

不再使用本体 `BlockNextTurnPower`，改为生成每角色一个延迟状态
`<角色>ForgeBlockNextTurnPower`：

- 打出卡牌时记录 `cardSource`；
- `AfterBlockCleared` 时用 `ValueProp.Move` 调 `CreatureCmd.GainBlock`；
- 用记录的卡牌构造一个 `CardPlay`，让「臂甲」等按 `cardPlay.Card` 判断的遗物/修正能识别来源；
- 同时补了 powers 本地化和图标（本体 `block_next_turn_power.png`）。

卡牌 / 遗物 / 药水 / 锻造节点图的「下回合格挡」都改用这个生成类。

## 二、临时增益被重放后只撤回一层

### 先说插件结论

**不是插件侧的问题。** 插件 `condboost` 的「重放」用的是本体的标准钩子：

```csharp
public override int ModifyCardPlayCount(CardModel card, Creature? target, int playCount)
    => playCount + extra;
```

和本体 `DuplicationPower` / `EchoFormPower` 是同一个机制。重放会让卡牌的 `OnPlay` 完整执行 N+1 次，
每次都会重新执行 `TempPower` 效果；插件没有改动临时状态本身。

### 真因（生成器）

「赤刃腾空」的临时增益把 `TheDemonPower1`（破封）加上去，而破封有「层数变化后」触发器：

- 层数上升 → 每层给「打击 / 防御」的强化 +6 / +5；
- 层数下降 → 每层扣回 -6 / -5。

重放让临时增益叠到 N 层；结束时生成的临时 Power 原来只做一次：

```csharp
await PowerCmd.Apply<TheDemonPower1>(..., -base.Amount, ...);
```

破封的「层数变化后」触发器因此只触发 **1 次**，固定 -6 / -5 的下降效果也就只扣掉
**一层**的加成。玩家看到的就是：临时破封结束只掉一层收益。

### 改法（生成器）

当临时增益的目标是「带 `PowerChanged`（层数变化后）触发器的自定义状态」时，生成端按 **1 层一步**：

- `BeforeApplied`：每层单独 `PowerCmd.Apply<目标状态>(..., 1m / -1m, ...)`；
- `AfterPowerAmountChanged`：叠加时也按层补；
- `EmitTempPowerRevert`：结束时按 1 层一步扣回，让每次层数变化都触发目标的 `PowerChanged` 触发器。

这样重放 N 层临时破封时，结束会扣回 N 次 -6 / -5，和叠上去的 N 层对称。这个修法对本体自带的重放
（回响 / 双重施法）同样有效，不是只为 condboost 打补丁；插件源码未改。

## 验证

- 用 `TheDemon (4).json` 生成检查：
  - 「无敌」的卡牌源码不再调用 `BlockNextTurnPower`，改用 `<角色>ForgeBlockNextTurnPower`；
  - 生成类包含 `ValueProp.Move`、`new CardPlay` 和 `cardSource` 记录；
  - 「赤刃腾空」对应的临时 Power 生成按层循环（`for (int __i = 0; __i < __n; __i++)`）和按层撤回。
- 另生成最小工程（下回合格挡 + 带层数变化触发器的临时增益）并构建：**0 错误**。
- 开发版 / 部署版自检：**5304 PASS / 0 FAIL**。
- 新增断言：
  - 下回合格挡生成 `ValueProp.Move` + 原卡牌、不再 `PowerCmd.Apply<BlockNextTurnPower>`；
  - 带 `PowerChanged` 触发器的临时增益按 1 层一步施加 / 撤回。

## 使用提示

- 用 **V0.3.221** 重新「生成工程」→「构建 + 安装」。
- 这次验证没有在游戏里实际打一局（只验证生成源码、最小工程构建和自检）；如果游戏内还有偏差，请把当时使用的 JSON / 生成工程一起发来。

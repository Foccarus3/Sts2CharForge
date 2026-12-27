# V0.3.278 — 修复「下回合内失去敏捷」的负数临时状态永远不触发（卸甲）

## 日志与配置

运行时日志显示玩家连续两个回合打出 `THE_DEMON_CARD88`（卸甲）：

- 第 1074 行：第 1 回合打出；
- 第 1075 行：生成/请求了 `the_demon_forge_delayed_temp_power_dexterity_power_self_abs.png`；
- 第 1098 行：下一回合再次打出同一张。

`TheDemon (2).json` 中卸甲的第 1 条效果是：

```text
Kind = TempPower
PowerId = DexterityPower
Amount = -2
TargetSide = Self
NextTurn = true
```

## 根因：延迟 TempPower 用了 `base.Amount <= 0` 的守卫

生成器为这条效果生成的卡牌代码是：

```csharp
await PowerCmd.Apply<TheDemonForgeDelayedTempPowerDexterityPowerSelfAbs>(
    choiceContext, base.Owner.Creature, -2m, base.Owner.Creature, null);
```

延迟类的 `AfterPlayerTurnStart` 里却统一写了：

```csharp
if (player != base.Owner.Player || base.Amount <= 0) return;
```

`Apply` 把效果数值 **-2** 原样存进延迟状态，所以下一回合它一进来就 `return`：
既不执行后面的 `PowerCmd.Apply<...TempDexterityPowerAbs>(..., base.Amount, ...)`，
也不会走到末尾的 `PowerCmd.Remove(this)`。该延迟状态一直留在身上，仍显示为「下回合」。
再打一张同卡会 `PowerCmd.Apply` 到同一只负层数延迟状态上继续叠（-2 → -4），
所以看起来第一回合的临时减益被吞掉、只变成下回合的延迟状态。

## 修复

- `DelayedPowersSource` 的通用延迟分支按**生成时的数值正负**选择守卫：
  - 负数值（例如卸甲 -2 敏捷）：只跳过 `base.Amount == 0`，`-2` 正常进入
    `AfterPlayerTurnStart`，施加真正的 `...TempDexterityPowerAbs` 并移除延迟状态；
  - 正数 / 0：仍生成原来的 `base.Amount <= 0`，不改旧文本。
- 延迟效果去重键 `DelayedEffectKey` 补上 `neg` / `pos`：
  同一个状态的「下回合 +N」与「下回合 -N」不再被去重成同一个延迟类
  （类名本来已用 `Abs` 区分；现在去重键与类名一致）。
- 其余 0 费 / 自动出牌 / 临时状态施加与还原逻辑未改。

## 验证

- `--uicheck`：**5472 PASS / 0 FAIL**
  - 新增：负数 `TempPower` 的延迟类不再包含 `base.Amount <= 0`，改为 `base.Amount == 0`；
    卡牌当前仍以 `-2m` 挂延迟类，延迟类应用的是 `...TempDexterityPowerAbs(..., base.Amount, ...)`；
  - 新增：同一状态 +2 / -2 两条下回合临时效果分别生成两个延迟类。
- 用“下回合失去 2 点敏捷”的临时效果实际生成测试工程并 `dotnet build`：0 错误。
- 本轮未在游戏内存档中重跑卸甲的双回合操作；结论基于运行时日志、给出的存档配置、
  生成源码和生成工程编译验证。

## 另含

- `docs/插件AI提示词.md`、`docs/插件开发规范.md` 同步了插件事故提示：
  - `csFiles` 禁止依赖外部插件命名空间/类型（如 `Avram.Krawler`）；
  - 通用 `emit` 不能把 `this` / `{cardSelf}` 当作 `CardModel` 的 `cardSource`；
  - 修正 `{cardSelf}` 占位符表与交付前检查清单。

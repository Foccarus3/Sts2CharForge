# V0.3.256 — 指定队友生成卡牌 / 抽牌不发动；下回合给队友能量变成给自己

## 用户反馈（附 `TenshiMod (4).json`）

> 这种指定队友生成卡牌/给予能量的效果实则没有发动，给灾厄倒是正常发动了，
> 能量反而却变成给自己的，修一下

## 一、指定队友的「生成卡牌」没发动：TargetType 没推成 AnyAlly

存档里「天女的一击」（`TenshiCard88`）：

- 效果 1：下回合自己抽 2（`Draw` / `TargetSide=Self`）
- 效果 2：`GenerateCard` / `TargetSide=Ally` / 固定生成一张「天女的一击」到手牌

生成的 `OnPlay` 里本来已经有「指定队友」的循环入口：

```csharp
if (cardPlay.Target is not null && cardPlay.Target != base.Owner.Creature
    && cardPlay.Target.Side == base.Owner.Creature.Side
    && cardPlay.Target.Player is { } __allyPlayer)
{
    await CardPileCmd.AddToCombatAndPreview<TenshiCard88>(__allyPlayer.Creature, PileType.Hand, 1, __allyPlayer);
}
```

但 `CSharpCodeGen.ResolveTargetType` 用 `NeedsChosenUnit(e)` 决定这张牌要不要选目标。
它只认「伤害 / 状态 / 格挡 / 能量 / 金币 …」这些种类，**没算 `GenerateCard` 和 `Draw`** →
`TargetType` 被推成 `Self` → 卡牌根本不会进入 `AnyAlly` 的选目标流程 →
`cardPlay.Target` 永远是 `null` → 上面整段永远进不去，所以「指定队友生成卡牌」没发动。

同一条链的「指定队友抽牌」也有同一个漏洞；「给灾厄」用的是 `ApplyPower`，
它本来就在 `NeedsChosenUnit` 里，所以正常发动。

### 改法

`NeedsChosenUnit` 补上：

```csharp
e.Kind is "Draw" or "GenerateCard"
```

这两个种类的「作用对象=Ally」现在会把 `TargetType` 推成 `AnyAlly`；
同时 `NeedsTargetNullCheck` 会补上 `ThrowIfNull(cardPlay.Target)`。
「AllAllies」也会正确推成 `AllAllies`（仍然不弹选目标，循环所有玩家）。

## 二、下回合给队友的能量变成给自己：延迟分支忽略了 TargetSide

存档里「钓而不纲」（`TenshiCard91`）：

- 效果 1：`Energy` / `Amount=2` / `TargetSide=Ally` / **`NextTurn=true`**
- 效果 2：`ApplyPower`（灾厄）/ `TargetSide=Ally`（正常发动）

`CSharpCodeGen` 的 `Energy` 分支里，`NextTurn` 那一支以前无条件写：

```csharp
await PowerCmd.Apply<EnergyNextTurnPower>(choiceContext, base.Owner.Creature, ...,
    base.Owner.Creature, this);
```

它完全不看 `TargetSide`，所以队友的延迟能量挂到了自己身上；
非延迟分支才走 `EmitPerPlayer`，所以只有「下回合生效」这一档出错。
（同时校验器只是警告「只作用于自己」，用户没法从界面判断它最终会给谁。）

### 改法

`NextTurn` 的 `Energy` 也按 `EmitPerPlayer` 展开：

```csharp
// Ally
if (cardPlay.Target is { } ... __allyPlayer)
    await PowerCmd.Apply<EnergyNextTurnPower>(choiceContext, __allyPlayer.Creature, ..., __allyPlayer.Creature, this);
// AllAllies
foreach (var __allyPlayer in ...Allies.Where(...))
    await PowerCmd.Apply<EnergyNextTurnPower>(choiceContext, __allyPlayer.Creature, ..., __allyPlayer.Creature, this);
```

- 正数：`EnergyNextTurnPower`（本体 `AfterEnergyReset` 按 `base.Owner.Player` 给能量）；
- 负数：生成的负债 Power 同样挂到 `__allyPlayer.Creature`；
- 自己 / 老存档路径保持不变，仍然用 `base.Owner.Creature`；
- 校验器不再对「能量 + 下回合生效 + 队友」报「只作用于自己」——现在确实会挂给队友。

## 验证

- 直接用 `TenshiMod (4).json` 读入（V0.3.256 生成器）：
  - `天女的一击` `TargetTypeOf = AnyAlly`；`NeedsTargetNullCheck = true`；
    生成代码含 `ThrowIfNull(cardPlay.Target)`，并保留 `AddToCombatAndPreview<TenshiCard88>(
    __allyPlayer.Creature, PileType.Hand, 1, __allyPlayer)`；
  - `升符「飞向遥远的宇宙吧！载着我们的梦想」` `TargetTypeOf = AllAllies`；
  - `钓而不纲` `TargetTypeOf = AnyAlly`，`EnergyNextTurnPower` 的 target 已变成
    `__allyPlayer.Creature`；
  - 校验器不再出现那条「只作用于自己」警告；
- 生成含「Ally 生成卡 / Ally 抽牌 / Ally 下回合能量 / AllAllies 下回合能量 /
  Ally 负能量下回合」五种探针的工程并 `dotnet build`：**0 错误**；
- 开发版 `--uicheck`：**5385 PASS / 0 FAIL**（新增 V0.3.256 六条覆盖 / 对照）；
- 未在联机游戏内实际打牌验证（`TargetType.AnyAlly` 需要多人联机选目标；
  单人无法触发这些卡）。

## 生效方式

更新到 V0.3.256 → **重新生成工程 → 构建 + 安装**。

## 版本

```text
V0.3.256
```

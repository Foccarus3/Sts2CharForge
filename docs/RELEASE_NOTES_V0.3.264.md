# V0.3.264 — 临时增益/减益挂到召唤物（我方全体友军）时，回合结束也会撤掉

## 用户反馈

> 发现个问题：自定义状态里选择效果：临时增益/减益——给予我方全体友军，通过这个给予召唤物的
> 临时状态回合结束并不会消失。

附件：`godot (106).log`、`MetallicSword (1).json`。

## 真因：TempPower 的到期守卫只找玩家本体，找不到召唤物

存档里的自定义状态「千刃要诀」（`MetalicSwordPower14`）：

```text
触发：CardPlayed（Attack）
效果：TempPower → StrengthPower，Amount = 1，TargetSide = AllAllies，PetSummon = MetalicSwordyue
```

状态链的 `AllAllies` 循环本来就把召唤物「月」包含在内：

```csharp
foreach (Creature other in base.Owner.CombatState.Allies.Where(c => c.IsAlive).ToList()) {
    await PowerCmd.Apply<MetalicSwordForgeTempStrengthPower>(choiceContext, other, base.Amount, base.Owner, null);
}
```

生成的 `MetalicSwordForgeTempStrengthPower.AfterSideTurnEnd` 到期判断是：

```csharp
if (participants.Contains(base.Owner)) { ...还原并移除... }
```

但本体 `CombatManager.EndPlayerTurnPhaseTwoInternal` 调用 `Hook.AfterSideTurnEnd` 时传的
`participants` 是 `playersEndingTurn.Select(p => p.Creature)` —— **只有玩家本体，没有玩家的召唤物**
（`CombatManager.cs:1904`）。召唤物 `Creature.Player == null`，它属于 `Player.PetOwner`。
所以挂在召唤物身上的临时状态守卫永远为 false：**力量已加上，但到期的那一段从不执行**
（不是异常，也不是伤害/层数问题）。

同类地，「下回合开始时才撤」的分支用 `if (player != base.Owner.Player) return;`，
对召唤物也是永远 return —— 同样不会还原。

## 改法（只改生成端，`CSharpCodeGen.TempPowersSource`）

- 回合结束分支（默认「本回合结束时撤」）：把守卫改为
  ```csharp
  if (participants.Contains(base.Owner)
      || (base.Owner.PetOwner is { } __petOwner && participants.Contains(__petOwner.Creature)))
  ```
  正常运行的本体玩家角色仍走第一条（原行为不变）；召唤物则看它的主人是否在本次结束回合名单里。
  这样 **不是无脑按 side 全员清**：多人 / 额外回合时主人的参与者判断仍生效。
- 「下回合开始时才撤」分支：`if (player != (base.Owner.Player ?? base.Owner.PetOwner)) return;`
  让召唤物跟主人一起到点。
- 以上覆盖单实例型 / 普通层数型临时 Power 的 TurnEnd 与 NextTurnStart 两条撤销路径
  （临时力量、临时减益、临时虚弱/易伤等共用这些生成分支）。

## 验证

- 重新用 `MetallicSword (1).json` 生成 `TempPowersSource`：
  - 旧的 `participants.Contains(base.Owner))` 守卫已不存在；
  - `MetalicSwordForgeTempStrengthPower.AfterSideTurnEnd` 带 `PetOwner` 判断；
  - `Meta...` 的 AllAllies 循环仍枚举 `CombatState.Allies`（含「月」）；
- 含临时力量的探针工程完整生成并 `dotnet build`：**0 错误**；
- 开发版 `--uicheck`：**5399 PASS / 0 FAIL**（新增 V0.3.264 两条：宠物主人 TurnEnd 守卫、NextTurnStart 主人守卫）；
- 本机不能启动该游戏，**未在游戏内实际让「月」拿到临时力量再结束回合验证**。

## 生效方式

更新到 V0.3.264 → **重新生成工程 → 构建 + 安装**（改的是生成的 `TempPowers.cs`，
只换生成器 DLL 不够；存档无需修改）。

## 版本

```text
V0.3.264
```

# V0.3.275 — 修复点右上角「放弃」后帧动画未播放死亡动画

## 日志结论

这次日志里正常战斗死亡仍然是好的（例如 594–612 行）：

```text
[violet_crtstal_golem_anim] 收到触发 'Dead'
... 播放: 请求=die 实际=die 定格=True ...
... 'die' 播完，定格在最后一帧
```

但点右上角「放弃」后（例如 655 行起）：

- `Abandoning an in-progress run (player-initiated)`
- 游戏创建一个**全新**的 `VioletCrtstalGolemVisuals`，帧动画在 `_Ready` 里被挂上并播 `idle_loop`
- 此后只有 `动画渲染确认 OK`，**完全没有收到 `Dead`，也没有播放 die**

原因不在 V0.3.274 的静态死亡立绘补丁（它已经有 `HasDeathAnimation` 避让），而是本体放弃时的另一条路径：

- 非战斗房间点「放弃」时，游戏会调用
  `NGameOverScreen.MoveCreaturesToDifferentLayerAndDisableUi()`；
- 该方法对**新创建的立绘**直接调用 `SpineAnimation.SetAnimation("die", loop: false)`；
- 它不经过 `NCreature.SetAnimationTrigger`（我们原来挂的 `FrameAnimTriggerPatch` / `FrameAnimDeathPatch` 都监听不到），
  而且没有 Spine 帧动画的 `AnimateSprite2D` 也不会响应 `SpineAnimation.SetAnimation`；
- 商店分支则直接调用 `NMerchantCharacter.PlayAnimation("die")`，也无 Spine，且原方法会因为帧动画角色没有 Spine 而失败。

所以之前只有战斗里被打死（走 `NCreature.StartDeathAnim`）能播 die；点「放弃」的新立绘一直停在 idle。

## 修复

- `FrameAnimPatches.cs` 新增 `FrameAnimGameOverDiePatch`：给
  `NGameOverScreen.MoveCreaturesToDifferentLayerAndDisableUi` 加 Postfix，
  在结算 / 放弃画面摆好立绘后，遍历 `%CreatureContainer` 里带 `__FrameAnimPlayer` 且 `HasDeathAnimation` 的节点，
  补触发 `Dead`。
  - 正常死亡时动画已经在播 / 已定格（`FrameAnimPlayer.Play` 自己会跳过重复 Trigger），不会重播；
  - 没有 die 帧的角色不触发，仍按原逻辑使用静态倒地立绘。
- 商店分支新增 `FrameAnimMerchantPlayPatch`：拦截挂有 `FrameAnimPlayer` 且配了 die 帧的
  `NMerchantCharacter.PlayAnimation("die")`，转为帧动画 `Dead` 并跳过没有 Spine 的原调用。
- 仍保留 V0.3.274 的静态死亡立绘避让逻辑。

## 验证

- `dotnet build src/Sts2CharForge.App/Sts2CharForge.App.csproj -c Release`：0 错误。
- `--uicheck`：**5456 PASS / 0 FAIL**，新增两项断言（GameOver 补播 Dead 的 Postfix、商店 PlayAnimation 的转接）。
- 用合法 idle / die GIF 的逐帧动画存档实际生成工程并 `dotnet build`：通过；
  生成代码包含新的两个补丁。
- 本轮没有原始玩家存档 / 游戏内实机复测；结论基于提供的日志、本体反编译源码路径和生成代码编译验证。

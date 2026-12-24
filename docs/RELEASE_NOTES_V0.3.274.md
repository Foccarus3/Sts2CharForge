# V0.3.274 — 修复逐帧动画角色死亡时只显示静态死图（没有播放 die 帧）

## 从日志确认的根因

用户提供的是 `VioletGem` / `VIOLET_CRTSTAL_GOLEM` 的 Godot 日志，没有存档也能定位：

- `[violet_crtstal_golem_anim] 挂载: ... body=Visuals(Sprite2D) ...` 说明逐帧动画已经挂在
  `Visuals`（一个 Sprite2D）里面，`AnimatedSprite2D` 是它的子节点。
- 死亡时日志明确有：
  - `收到触发 'Dead'`
  - `归一化 'die' ... 周期 1.110s`
  - `播放: 请求=die 实际=die 定格=True`
  - `'die' 播完，定格在最后一帧`

  即帧动画这边实际上播了 die。
- 日志里场景子节点又有 `DeadVisuals`：角色还配了「死亡倒地立绘」。
  `ArtGenerator` 因此生成了 `StaticDeathPortrait.cs`：
  `StartDeathAnim` 的 Prefix 会把 `Visuals.Visible = false`，同时显示 `DeadVisuals`。

**直接原因**：`AnimatedSprite2D` 是 `Visuals` 的子节点（为了让角色翻面能继承 Scale.X）。
静态倒地立绘补丁把 `Visuals` 隐藏时，把正在播放 die 的 AnimatedSprite2D 一起隐藏了，
所以日志在播 die、玩家看到的却一直是 `DeadVisuals` 静态图。

## 修复

- `FrameAnimPlayer` 新增 `HasDeathAnimation`（只认真的是 `die` 帧，不算回退到 `idle_loop`）。
- `StaticDeathPortrait.cs` 的两处补丁都加避让：
  - `NCreature.StartDeathAnim` Prefix；
  - `NGameOverScreen.MoveCreaturesToDifferentLayerAndDisableUi` Postfix（结算画面）。
- 逻辑：存在 `__FrameAnimPlayer` 且 `HasDeathAnimation == true` 时，静态倒地立绘补丁直接跳过，
  让 `FrameAnimDeathPatch` 照常播放 die、播完定格最后一帧。
- 没有配置 die 帧的角色仍走原静态倒地立绘，不改变行为。
- 只改生成器源码里的模板，不改用户存档；不用存档也能修。

## 验证

- `--uicheck`：**5454 PASS / 0 FAIL**，新增了「帧动画 + 静态倒地立绘」组合回归检查：
  - 生成的 `FrameAnimRuntime.cs` 暴露 `HasDeathAnimation`；
  - 生成的 `StaticDeathPortrait.cs` 两处补丁都检查 `HasDeathAnimation` 并在隐藏前避让。
- 用合法 idle / die GIF + 静态倒地立绘合成一份存档，实际 `ModGenerator.Generate` 并 `dotnet build`：通过。
- 未在游戏内用该玩家的原存档复测（用户没有提供存档）；结论来自日志 + 生成源码检查 + 编译验证。

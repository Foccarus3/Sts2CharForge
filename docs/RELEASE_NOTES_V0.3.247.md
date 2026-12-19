# V0.3.247 — 死亡倒地图不再压住队友选牌（移除 DeadVisuals 的 z_index = 1）

## 用户报告

> 多人模式下死亡动画会遮挡队友选牌

截图：多人对局中，某位玩家已经倒地，队友正在「选择一张牌」overlay；倒地的角色图盖在第一张牌上面。

## 真因

生成的静态角色战斗场景里，死亡倒地图节点写死了一行：

```ini
[node name="DeadVisuals" type="Sprite2D" parent="."]
visible = false
z_index = 1              ← 问题
...
```

本体 `run.tscn` 的 UI 层级：

```text
Run (Control)
├─ RoomContainer             ← 战斗场景 / 角色视觉都在这里
└─ GlobalUi (z_as_relative=false, z = 0)
   └─ OverlayScreensContainer (NOverlayStack)
      └─ 选牌 overlay（「选择一张牌」）
```

- `GlobalUi` 的 z 是 0，排在战斗场景之后（正常按树顺序盖住战斗角色）；
- `DeadVisuals` 的 **z_index = 1** 让死亡倒地图跨过了 `GlobalUi`，于是盖到选牌 overlay 上；
- 多人模式里，只要队友还活着，某个玩家死亡后本体**不会立刻走 GameOverScreen**，死者的 `NCreature` / 视觉会留在战场里。单人对局通常马上进 GameOver 画面，所以没这么容易注意到；
- 本体角色的死亡视觉没有抬 z_index；结算画面本来是通过把视觉 reparent 到 GameOverScreen 的 `%CreatureContainer`（排在 backstop 之后）来显示在背景之上，**不需要 z_index=1**。

## 改法

`ArtGenerator` 生成战斗场景时删除 `DeadVisuals` 的 `z_index = 1`（回到默认 z=0）。
这样死者视觉会被 `GlobalUi`（包括 NOverlayStack 的选牌界面）正常盖住，不再遮挡队友。

影响范围：

- 只有用「死亡倒地立绘」的静态角色场景；有死亡图才生成 `DeadVisuals`；
- 没有死亡图时的「淡出 / 缩小消散」补丁不受影响（它本来就不改 z_index）；
- 帧动画角色的 sprite `ZIndex = 0` 原本就正确，不受影响；
- 单人的 GameOver 结算画面仍然在 backstop 之上（靠容器树顺序，不靠 z_index）。

## 验证

- 新增 `--uicheck` 断言：带 `CharacterStaticDeath` 生成的角色场景包含 `DeadVisuals`，
  且整份场景不含 `z_index = 1`（修改前会含）；
- 开发版 `--uicheck`：**5364 PASS / 0 FAIL**；
- 部署版 `--uicheck`：**5363 PASS / 0 FAIL**；
- 未在游戏内实际多人开局验证。

## 生效方式

更新到 V0.3.247 后需要**重新生成工程 → 构建 + 安装**（只更新生成器不会改旧工程里的 `.tscn`）。

## 版本

```text
V0.3.247
```

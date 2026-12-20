# V0.3.259 — 修「天灾」能力牌被复制药水复制后只执行一次：自绘战斗场景缺 %FormVfx

## 用户反馈

> 复制药水打「天灾」的能力牌没打两次，只打出一次

## 真因：不是复制没生效，是第一次 OnPlay 抛异常把循环打断了

新日志 `godot (105).log`：

```text
L1128 Player 1 using potion DUPLICATOR (targeting 恶魔战士 (index 0))
L1130 Player 1 playing card THE_DEMON_CARD71 (no target)       ← 天灾
L1135 [ERROR] System.InvalidOperationException:
        This creature has no form holder to put this form vfx
    at NCreatureVisuals.AddFormVfx
    at NDemonFormVfx.Create
    at DemonFormPower.AfterApplied
    at TheDemon.TheDemonCard71.OnPlay
L1288 [ERROR] GameAction PlayCardAction ... THE_DEMON_CARD71 completed with exception:
        System.AggregateException: ... This creature has no form holder to put this form vfx
```

`天灾` 的 OnPlay 依次执行：

1. `PowerCmd.Apply<TheDemonPower3>`（天灾）
2. `PowerCmd.Apply<DemonFormPower>`（恶魔形态）
3. `PluginCardGrowthCost`

第 2 步的 `DemonFormPower.AfterApplied` 会调用 `NDemonFormVfx.Create` →
`creatureNode.Visuals.AddFormVfx(...)`。本体 `NCreatureVisuals` 的
`FormVfxHolder` 是 `GetNodeOrNull<Control>("%FormVfx")`；
**生成器给自定义角色生成的静态战斗立绘场景没有这个 `%FormVfx` 节点** → holder 为 null →
`AddFormVfx` 抛 `InvalidOperationException`。异常从第一次 OnPlay 抛出，整个
`PlayCardAction` 以异常结束，`CardModel.OnPlayWrapper` 的
`for (i = 0; i < playCount; i++)` 在第一次循环就中断，根本走不到复制的第二遍。

所以复制药水本身生效了（`DuplicationPower` 对任何牌包括 Power 牌都会 +1 playCount），
是生成的战斗场景缺节点导致第一次应用恶魔形态时崩了。

## 改法

`ArtGenerator` 生成静态战斗立绘场景（`scenes/creature_visuals/<角色>.tscn`）时，
在 `Visuals` 前加入和本体 `ironclad.tscn` 同款的唯一名 Control 容器：

```text
[node name="FormVfx" type="Control" parent="."]
unique_name_in_owner = true
layout_mode = 3
anchors_preset = 0
```

`NCreatureVisuals._Ready()` 会把它读进 `FormVfxHolder`；`AddFormVfx` 不再为 null。
所有形态 VFX（DemonForm / VoidForm / EchoForm 等）共用这个容器，都一起受益。

## 验证

- 开发版 `--uicheck`：**5389 PASS / 0 FAIL**；新增 V0.3.259 断言：
  生成的静态战斗场景包含 `[node name="FormVfx" type="Control" parent="."]` 和
  `unique_name_in_owner = true`；
- 以 `ArtProbe(vanilla:false)` 实际生成静态场景：`FormVfx` 容器在（uicheck 生成路径）；
- 未在游戏内实际喝复制药水打「天灾」复验（本轮依据新日志 + 本体源码）。

## 生效方式

更新到 V0.3.259 → **重新生成工程 → 构建 + 安装**。
这次改的是**生成的 Godot 场景 `.tscn`**，只更新 DLL 不够，必须重新生成工程。

## 版本

```text
V0.3.259
```

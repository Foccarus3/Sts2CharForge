# V0.3.209 — 静态立绘没有死亡图时，死亡后消散

用户要求：静态立绘如果没有设置死亡动画，死亡后加一个消散动画。

## 行为

- **有「死亡倒地立绘」**：沿用原逻辑，死亡时切到 `DeadVisuals` 倒地图；
- **没有死亡图 / 没有死亡动画**：
  - 静止立绘在死亡时播放 **淡出 + 缩小 + 轻微上浮**，约 0.65 秒；
  - 战斗里的 `StartDeathAnim` 和结算画面的 `NGameOverScreen.MoveCreaturesToDifferentLayerAndDisableUi` 都处理；
- **Spine 角色 / 帧动画角色**：不插手（各自已有死亡动画）；
- **其它角色**：补丁有角色 / 贴图路径判断，不会把原版敌人也淡掉。

## 生成的文件

静态立绘且没有死亡图时额外生成：

```text
cs/StaticDeathDissolve.cs
```

核心：

```csharp
[HarmonyPatch(typeof(NCreature), nameof(NCreature.StartDeathAnim))]
public static class XStaticDeathDissolve
{
    static void Postfix(NCreature __instance, ref float __result)
    {
        if (__instance.HasSpineAnimation) return;
        if (__instance.Entity?.Player?.Character is not X) return;
        // 没有 DeadVisuals / 没有帧动画时：
        Dissolve(sprite);
        __result = Math.Max(__result, 0.65f);
    }
}
```

`Dissolve`：

```csharp
tween.TweenProperty(sprite, "modulate:a", 0.0f, 0.65f);
tween.Parallel().TweenProperty(sprite, "scale", sprite.Scale * 0.86f, 0.65f);
tween.Parallel().TweenProperty(sprite, "position", sprite.Position + new Vector2(0, -28), 0.65f);
```

## 验证

```text
开发版 --uicheck：5276 PASS / 0 FAIL
```

新增断言：

- 静态立绘、没有死亡图 → 工程里生成 `cs/StaticDeathDissolve.cs`，包含 `Dissolve`；
- 用本体 Spine 素材占位时**不生成**消散补丁（本体有自己的死亡动画）。

另生成一份完整静态立绘工程并构建：**0 错误**。

## 说明

- 这是自动回退：**上传了「死亡倒地立绘」就不会消散**，仍用倒地图；
- 若以后加了帧动画的 `Dead` 帧，帧动画优先，消散补丁自动跳过；
- 这是视觉效果，不改死亡判定 / 移除时机，只把 `StartDeathAnim` 的返回时长补到 0.65 秒让动画播完。

## 版本

```text
V0.3.209
```

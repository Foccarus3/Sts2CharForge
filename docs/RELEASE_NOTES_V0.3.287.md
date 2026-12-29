# V0.3.287 — 选人背景视频改为根节点叠加，修复被放大裁切

## 问题

V0.3.283 用「`AnimatedBg` 本地可见矩形 + 逆变换」来适配选人背景视频，但用户实测仍然不对。
这次用用户提供的测试视频做了两步实验：

1. `test.mp4` → `test_forge.ogv`：
   - 源 MP4：1916×1078、59 fps、5.74397 秒；
   - 转出的 OGV：1280×720、59 fps、5.728814 秒，SAR 4311:4312，DAR 958:539。
   - 视频文件本身完整，比例约为 16:9，不存在被转码器裁切的问题。
2. 在运行中的游戏里（1922×1080 窗口、测试 OGV）把窗口截图和 OGV 帧做匹配：
   - 1280×720 的视频帧在截图中被映射到约 2064×1161（截图归一化后 1708×960）；
   - 也就是比正确的全屏尺寸放大了约 **1.21 倍**，同时向右下偏移（左上角不在 (0,0)）；
   - 同屏的返回 / 确认按钮位置是正常的 1:1，所以放大只发生在视频这一层。

孤立 Godot 场景里旧的 `FitViewport()` 能算对；但真实选人场景中 `AnimatedBg`（本体内置
`NCharacterSelectScreenBg`，2560×1200 超扫容器 + 1.1 缩放 + pivot）的变换上下文让
「按宿主逆变换反推可见矩形」仍会失真。继续在这条思路上修只会依赖宿主的运行时变换，不稳定。

## 修复

把 `VideoStreamPlayer` 从 `AnimatedBg` 下**移到未缩放的选人界面根节点**上：

- 直接 `NCharacterSelectScreen.AddChild(player)`；
- 插到 `AnimatedBg` 之后、`InfoPanel` 等 UI 之前：视频盖住静态背景，但永远在信息面板 / 按钮 / 卡牌列表之下；
- 用根节点自己的 `Size` 做 16:9 contain（`vs.X / vs.Y` 居中），不再依赖 `AnimatedBg` 的
  scale / pivot / `GetGlobalTransformWithCanvas()`；
- 监听根节点的 `Resized` 和视口的 `SizeChanged`，窗口比例变化时重新计算；
- 不再隐藏 / 恢复 `AnimatedBg` 的子节点：静态背景继续垫在视频后面（视频加载前的兜底也还在）；
- 切到别的角色或锁定角色时停止并释放视频，避免旧视频残留在其他角色的选人界面；
- 退出选人 / 进入游戏时照旧清理播放器与事件订阅，节点名仍是每个模组稳定的唯一名。

## 验证

- `--uicheck`：**5512 PASS / 0 FAIL**（V0.3.287 用例检查视频挂到根节点、插在 AnimatedBg+1、
  用 `screen.Size` 做 contain，旧 `GetViewportRect` / `GetGlobalTransformWithCanvas` / `HideVanilla` 已移除）。
- 用更新后的生成器为本地 SparkleMod 重新生成 `SelectBackgroundVideo.cs`，`dotnet build` 通过。
- 隔离 Godot 4.5.1 场景（同一 `AnimatedBg` 布局 + 测试 OGV）：视频节点全局变换为
  scale 1、位置 (0,0)，四个屏幕角为 (0,0) / (1920,1080)，完整铺满 1920×1080 视口。
- 把修复过的 DLL 直接装进本地 SparkleMod，用户在真实游戏中打开选人界面确认：**现在正确显示**。

## 需要重新生成

现有 SparkleMod 必须用 V0.3.287 重新生成工程 / 重新构建（或手动替换为本次实测的修复版 DLL），
再重启游戏。**不需要重新转码或重新上传 OGV**。

本次没有修改任何游戏插件或 JSON 配置；线上 `plugins` 目录保持原样。

# V0.3.283 — 修复选人界面背景 OGV 被四周截断（FitCover 误用超扫容器尺寸）

## 实测结论

当前 SparkleMod 的源视频与转码结果（ffprobe）：

| | 源 MP4 | 生成的 OGV |
|---|---|---|
| 编码 | h264 | theora |
| 分辨率 | 1920×1080 | **1280×720** |
| 像素宽高比 | 1:1 | 1:1 |
| 显示宽高比 | 16:9 | 16:9 |
| 帧率 | 24 fps | 24 fps |
| 时长 | 7.291667 s | 7.291667 s |

所以：

- 转码确实会按设计把分辨率从 1920×1080 缩到 1280×720（`scale=1280:720:...decrease` + 同比例 `pad`），
  **不改变 16:9，不裁原画面，不截时长**；
- 文件本身没有截断。实际“选人界面里被截断”来自生成的 `SelectBackgroundVideo.cs` 的 `FitCover()`。

## 根因

本体 `scenes/screens/character_select_screen.tscn` 中：

```text
CharacterSelectScreen: 1920×1080（project.godot 的逻辑视口）
AnimatedBg: anchors_full + offsets(-388,-80,252,40)
            → 2560×1200 的超扫容器，scale = 1.1，pivot = (1280,600)
```

旧生成代码用 `_host.Size`（即 2560×1200）做 16:9 cover：

```csharp
Vector2 hs = _host!.Size;
float w = hs.X;          // 2560
float h = w / (16f/9f);  // 1440
_player.Position = ((hs.X-w)/2, (hs.Y-h)/2);  // (0, -120)
_player.Size = (2560, 1440);
```

但真正的可见视口只有 1920×1080；它映射到 AnimatedBg 本地坐标（含 1.1 缩放）约为
1745×982。于是 2560×1440 的视频实际只露出中间约 **68.2% × 68.2%** 的区域（四周都裁掉约 16%），
不是转码 ffmpeg 把文件切了。

## 修复

`SelectBackgroundVideoGen` 生成的方法改名 `FitViewport()`：

```csharp
Rect2 view = host.GetViewportRect();
Transform2D inv = host.GetGlobalTransformWithCanvas().Inverse();
Vector2 a = inv * view.Position;
Vector2 b = inv * view.End;
// a/b → AnimatedBg 本地坐标中的可见矩形（已考虑 2560x1200 偏移 + 1.1 缩放）
// 在该可见矩形里按 16:9 contain（16:9 标准窗口正好铺满；其它窗口比例不裁切，留边）
_player.Position = new Vector2(left + (vw - w) * 0.5f, top + (vh - h) * 0.5f);
_player.Size = new Vector2(w, h);
```

- 旧的按 host 尺寸 cover 逻辑删除。
- 除 `_host.Resized` 外还监听 `GetViewport().SizeChanged`，窗口比例改变后重新算可见矩形。
- 循环 / 静音 / 速率 / 音轨参数、NodeName 唯一化等 V0.3.210 行为不变。

## 验证

- `--uicheck`：**5502 PASS / 0 FAIL**（新增断言检查 `FitViewport()` / `GetViewportRect()` /
  全局变换逆矩阵 / contain 计算，并确认旧 `Vector2 hs = _host!.Size` 已不再出现）。
- 用当前 `SparkleMod.json` 重新生成到临时目录：`SelectBackgroundVideo.cs` 已是 `FitViewport` 版本，
  `video/sparkle_select_bg.ogv` 正常带入；生成工程 `dotnet build` 通过。
- ffprobe 实测源 MP4 与 OGV 的分辨率 / 宽高比 / 时长如上。
- 未在游戏内实际播放新编译的选人界面视频；本轮结论来自游戏场景几何、生成代码、ffprobe 与编译验证。

## 需要重新生成

当前游戏里 12 月 29 日 16:56 构建的 SparkleMod 还是旧的 `FitCover` 代码。更新到 **V0.3.283** 后
重新生成 SparkleMod 并重新构建 / 安装。1280×720 的 OGV 不需要重新转码。

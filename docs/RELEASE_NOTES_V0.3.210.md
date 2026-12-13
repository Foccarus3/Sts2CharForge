# V0.3.210 — 美术资源：选人界面背景支持 MP4（自动转 OGV）+ 循环 / 静音 / 速率

用户要求：美术资源不要只支持 PNG，选人界面背景要能上传 MP4，并提供：

- 是否循环播放（默认勾选）
- 是否静音（默认不勾）
- 播放速率（默认 1.0x）

## 为什么不是「直接播 MP4」

Godot 4 内置只能播放 **Ogg Theora（.ogv）**，MP4/H.264 不论扩展名怎么改都播不了。
所以工具在选完 MP4 后自动调用 **ffmpeg** 转成 `.ogv`：

```text
mp4 / mkv / webm / mov / avi / flv / gif
        ↓ ffmpeg
1280×720（16:9，不足补边） + libtheora + libvorbis
        ↓
<源文件名>_forge.ogv
```

已经是 `.ogv` 的文件会直接使用，不重复转码。

## 界面

「美术资源」页 → 选中 **「选人界面背景大图」** → 右侧出现：

```text
背景视频（MP4 / OGV）
[上传视频…] [清除视频]
<当前视频路径>
☑ 循环播放（默认开）
☐ 静音
播放速率 [1.0]（1 = 正常）
```

- 循环：生成 `VideoStreamPlayer.Loop = true`（默认）；
- 静音：`VolumeDb = -80` 且不挂音轨；
- 速率：生成 `SpeedScale = 1.5` 之类（0.1–4）；
- 视频没有音轨时自动 `AudioTrack = -1`，不会因为「没声音」报错。

## 生成

- 视频复制到工程 `video/<角色>_select_bg.ogv`；
- 生成 `cs/SelectBackgroundVideo.cs`：
  - `NCharacterSelectScreen.SelectCharacter` Postfix → 把 `AnimatedBg` 换成视频；
  - `BeginRun` / `OnSubmenuClosed` → 停止并释放视频；
  - 只对**这个角色**生效，别的角色 / 原版角色不受影响。
- 如果 JSON 里直接存了 MP4（没经过 UI），生成时会兜底转码；失败则跳过视频、继续用静态背景图。

## 依赖

- 需要 `ffmpeg.exe` / `ffprobe.exe`：
  - PATH 里能找到，或
  - 程序目录 / 上级目录的 `tools\ffmpeg\bin\` 下。
- 没找到时会明确提示，不会生成半截视频。
- 第一次转码可能几十秒（libtheora 单线程，1080p 长视频更慢）；视频原样进 pck，建议 ≤30 秒、1280×720。

## 验证

```text
开发版 --uicheck：5278 PASS / 0 FAIL
部署版 --uicheck：5278 PASS / 0 FAIL
```

新增断言：

- 默认循环开 / 不静音 / 1.0x；
- 生成代码带 `Loop` / `Mute` / `Speed` / `HasAudio` 常量；
- 带视频的完整工程构建：**0 错误**。

另外用 ffmpeg 实测了一段 1 秒 MP4 → `.ogv`，转码成功，探测到音轨。

## 限制

- 这一版只给 **选人界面背景大图** 支持视频；
- 战斗 / 商店 / 篝火 / 死亡立绘仍是图片（换成视频要改 Sprite2D / 死亡逻辑）；
- 头像、卡图、图标不适合视频；
- ffmpeg 是外部依赖，未打包进更新包。

## 版本

```text
V0.3.210
```

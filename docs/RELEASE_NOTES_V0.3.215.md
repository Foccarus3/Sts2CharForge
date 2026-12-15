# V0.3.215 — 内置 ffmpeg / ffprobe，背景视频不再要求用户自己装

## 用户问题

选「选人界面背景视频」上传 MP4 时提示：

```text
背景视频处理失败：没有找到 ffmpeg.exe。请安装 ffmpeg（PATH 里），
或把 ffmpeg.exe / ffprobe.exe 放到程序目录的 tools\ffmpeg\bin\ 下。
```

别人的机器没有 ffmpeg，所以无法转码。

## 改法

把 ffmpeg 直接放进发布包：

```text
程序文件\
  tools\
    ffmpeg\
      bin\
        ffmpeg.exe
        ffprobe.exe
      LICENSE.txt
```

- 工具运行时优先找 `程序目录\tools\ffmpeg\bin\`，找不到才退回 PATH；
- 用户不需要安装 ffmpeg，也不用改 PATH；
- 版本：gyan.dev ffmpeg 6.1.1 essentials build；
- 许可：GPL v3，`LICENSE.txt` 随包附带。

发布脚本：

```powershell
tools\package_app.ps1 -T3 <仓库> -App <部署目录> -NoBundle
```

会自动：

1. 从仓库 `tools\ffmpeg\bin`（或 `-FfmpegDir`、或 PATH）取 `ffmpeg.exe` / `ffprobe.exe`；
2. 复制到 `程序文件\tools\ffmpeg\bin\`；
3. 找不到时直接报错，不再打出一个「没有 ffmpeg 的包」。

> 二进制文件体积大，不进 Git 仓库（`tools/ffmpeg/bin/` 已加入 `.gitignore`）；  
> 仓库里只保存说明和许可证。打包机需要有这两个文件（放在仓库的 `tools\ffmpeg\bin` 或 PATH）。

## 影响

- 更新包体积会明显变大（ffmpeg + ffprobe 约 160 MB）；
- 但第一次使用背景视频就能直接选 MP4，不再要求用户另外装软件；
- 只影响「选人界面背景视频」的 MP4 → OGV 转码，不改变其它功能。

## 验证

- 发布包内确认存在：
  - `程序文件\tools\ffmpeg\bin\ffmpeg.exe`
  - `程序文件\tools\ffmpeg\bin\ffprobe.exe`
- 版本：V0.3.215
- 开发版 / 部署版 --uicheck：**5286 PASS / 0 FAIL**；
- 在 PATH 里**没有 ffmpeg** 的探针里走内置 `tools\ffmpeg\bin`，MP4 → OGV 转码成功（14229 字节）；
- 发布包确认存在 `tools\ffmpeg\bin\ffmpeg.exe` + `ffprobe.exe`。

## 版本

```text
V0.3.215
```

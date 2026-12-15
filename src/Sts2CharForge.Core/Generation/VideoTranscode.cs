using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Sts2CharForge.Core.Generation;

/// <summary>
/// V0.3.210：把用户选的 MP4/MKV/... 转成 Godot 唯一能播的 Ogg Theora（.ogv）。
/// 复用 selectvideo 插件的 ffmpeg 参数；ffmpeg / ffprobe 先在 PATH，再在程序目录的 tools\ffmpeg\bin 里找。
/// </summary>
public static class VideoTranscode
{
    public static string? FindTool(string exeName)
    {
        var candidates = new List<string>();
        // V0.3.215：优先用发布包内置的 ffmpeg（tools\ffmpeg\bin），保证用户机器没装 ffmpeg 也能转码；
        // 找不到才退回 PATH。旧版本是 PATH 优先，用户 PATH 里是旧版 / 残缺版时会不稳定。
        string app = AppContext.BaseDirectory;
        candidates.Add(Path.Combine(app, "tools", "ffmpeg", "bin", exeName));
        candidates.Add(Path.GetFullPath(Path.Combine(app, "..", "tools", "ffmpeg", "bin", exeName)));
        candidates.Add(Path.GetFullPath(Path.Combine(app, "..", "..", "tools", "ffmpeg", "bin", exeName)));

        string? path = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(path))
            foreach (string dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                candidates.Add(Path.Combine(dir.Trim(), exeName));
        foreach (string c in candidates)
            if (File.Exists(c)) return c;
        return null;
    }

    public static bool ProbeHasAudio(string videoPath)
    {
        string? ffprobe = FindTool("ffprobe.exe");
        if (ffprobe is null) return true;   // 没 ffprobe：按有音轨处理，让 ffmpeg 自己决定
        try
        {
            var psi = new ProcessStartInfo(ffprobe)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-v"); psi.ArgumentList.Add("error");
            psi.ArgumentList.Add("-select_streams"); psi.ArgumentList.Add("a:0");
            psi.ArgumentList.Add("-show_entries"); psi.ArgumentList.Add("stream=codec_type");
            psi.ArgumentList.Add("-of"); psi.ArgumentList.Add("csv=p=0");
            psi.ArgumentList.Add(videoPath);
            using var p = Process.Start(psi);
            if (p is null) return true;
            string stdout = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return stdout.Contains("audio", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    /// 转码到 .ogv。已经是 .ogv 时直接返回源文件（不重编）。
    /// 返回的 hasAudio 用于运行时决定 AudioTrack（没有音轨时 -1）。
    /// </summary>
    public static string ToOgv(string source, out bool hasAudio)
    {
        string src = (source ?? "").Trim();
        if (src.Length == 0 || !File.Exists(src))
            throw new FileNotFoundException("找不到视频文件：" + src);

        hasAudio = ProbeHasAudio(src);
        if (string.Equals(Path.GetExtension(src), ".ogv", StringComparison.OrdinalIgnoreCase))
            return src;

        string? ffmpeg = FindTool("ffmpeg.exe");
        if (ffmpeg is null)
            throw new InvalidOperationException(
                "没有找到 ffmpeg.exe。请安装 ffmpeg（PATH 里），或把 ffmpeg.exe / ffprobe.exe 放到程序目录的 tools\\ffmpeg\\bin\\ 下。");

        string dir = Path.GetDirectoryName(src) ?? Path.GetTempPath();
        string output = Path.Combine(dir, Path.GetFileNameWithoutExtension(src) + "_forge.ogv");
        try { if (File.Exists(output)) File.Delete(output); } catch { }

        var psi = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (string a in new[]
        {
            "-y", "-hide_banner", "-i", src,
            "-vf", "scale=1280:720:force_original_aspect_ratio=decrease,pad=1280:720:(ow-iw)/2:(oh-ih)/2,format=yuv420p",
            "-c:v", "libtheora", "-q:v", "7",
        }) psi.ArgumentList.Add(a);
        if (hasAudio)
            foreach (string a in new[] { "-c:a", "libvorbis", "-q:a", "4", "-ar", "44100", "-ac", "2", "-shortest" })
                psi.ArgumentList.Add(a);
        else
            psi.ArgumentList.Add("-an");
        psi.ArgumentList.Add(output);

        using var p = Process.Start(psi);
        if (p is null) throw new InvalidOperationException("ffmpeg 启动失败。");
        string stdout = p.StandardOutput.ReadToEnd();
        string stderr = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length == 0)
        {
            string tail = string.Join(" ", (stderr + "\n" + stdout)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(4));
            try { if (File.Exists(output)) File.Delete(output); } catch { }
            throw new InvalidOperationException($"视频转码失败（ffmpeg 退出码 {p.ExitCode}）：{tail}");
        }
        return output;
    }
}

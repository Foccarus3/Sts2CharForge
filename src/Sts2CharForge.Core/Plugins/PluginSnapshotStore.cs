using System.Text.Json;
using Sts2CharForge.Core.Generation;
using Sts2CharForge.Core.Profile;

namespace Sts2CharForge.Core.Plugins;

/// <summary>V0.3.281：生成工程记住的插件清单（.forge/plugin_snapshot.json）。</summary>
public sealed class PluginSnapshotDocument
{
    public int Schema { get; set; } = 1;
    public string ModId { get; set; } = "";
    public string SelectionMode { get; set; } = PluginSelectionSpec.InheritGlobalMode;
    public List<PluginSnapshotPlugin> Plugins { get; set; } = new();
}

public sealed class PluginSnapshotPlugin
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Author { get; set; } = "";
    /// <summary>由这个插件生成到工程里的相对路径（用 / 分隔）。清理时只删快照里认识的这些文件。</summary>
    public List<string> Files { get; set; } = new();
}

public sealed record PluginSnapshotCheck(bool SnapshotExists, bool Matches, string Message);

/// <summary>
/// V0.3.281：每个存档自己的插件集落成工程快照，并能做增量清理 / 过期检查。
/// 快照没有时间戳，保证同配置两次生成逐字节一致（仓库既有红线）。
/// </summary>
public static class PluginSnapshotStore
{
    public const string RelativePath = ".forge/plugin_snapshot.json";
    public const string RootFolder = ".forge";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string PathOf(string projectRoot) => Path.Combine(projectRoot, ".forge", "plugin_snapshot.json");

    public static PluginSnapshotDocument? TryRead(string projectRoot)
    {
        try
        {
            string path = PathOf(projectRoot);
            return File.Exists(path) ? JsonSerializer.Deserialize<PluginSnapshotDocument>(File.ReadAllText(path), JsonOpts) : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// 记录当前工程实际由启用插件生成的文件：cs/Plugins/&lt;id&gt;/...、plugin_assets/&lt;id&gt;/...，
    /// 以及插件自定义页 outputs 写出的每个目标文件。必须在 CopyInto / WritePages 之后调用。
    /// </summary>
    public static PluginSnapshotDocument Create(string projectRoot, CharacterProfile profile)
    {
        var doc = new PluginSnapshotDocument
        {
            ModId = profile.ModId ?? "",
            SelectionMode = profile.PluginSelection?.IsCustom == true ? PluginSelectionSpec.CustomMode : PluginSelectionSpec.InheritGlobalMode,
        };
        foreach (var p in PluginRegistry.ActivePlugins.OrderBy(x => x.Id, StringComparer.OrdinalIgnoreCase))
        {
            var files = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            AddDir(projectRoot, Path.Combine("cs", "Plugins", PluginGen.SafeFolderId(p.Id)), files);
            AddDir(projectRoot, Path.Combine("plugin_assets", PluginGen.SafeFolderId(p.Id)), files);
            foreach (string rel in PluginGen.PageOutputPaths(p))
                if (File.Exists(SafeProjectFile(projectRoot, rel) ?? "")) files.Add(rel);
            doc.Plugins.Add(new PluginSnapshotPlugin
            {
                Id = p.Id, Name = p.Name, Version = p.Version, Author = p.Author,
                Files = files.ToList(),
            });
        }
        return doc;
    }

    private static void AddDir(string projectRoot, string relDir, SortedSet<string> files)
    {
        try
        {
            string dir = Path.Combine(projectRoot, relDir.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                files.Add(Path.GetRelativePath(projectRoot, f).Replace('\\', '/'));
        }
        catch { /* 快照是元数据：列出目录失败不能让生成失败 */ }
    }

    public static void Write(string projectRoot, CharacterProfile profile)
    {
        var doc = Create(projectRoot, profile);
        string path = PathOf(projectRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(doc, JsonOpts), new System.Text.UTF8Encoding(false));
    }

    /// <summary>
    /// 在已清空旧工程（但保留 plugin_assets）之后清理不再属于当前工程的插件生成物。
    /// 1) 上次快照里记录的每个文件（含页面输出、当前已取消 / 卸载插件）；2) 所有已安装插件 id
    /// 对应的 plugin_assets/&lt;id&gt;（随后由当前启用插件重新拷贝一份）。
    /// 最后只留下不认识的 plugin_assets 子目录（如 multichar）不动。
    /// </summary>
    public static int CleanupAfterClear(string projectRoot, PluginSnapshotDocument? previous,
        CharacterProfile profile, Action<string>? log = null)
    {
        if (!Directory.Exists(projectRoot)) return 0;
        int removed = 0;

        if (previous is not null)
        {
            foreach (var pl in previous.Plugins ?? new List<PluginSnapshotPlugin>())
            {
                foreach (string rel in pl.Files ?? new List<string>())
                {
                    string? full = SafeProjectFile(projectRoot, rel);
                    if (full is null || !File.Exists(full)) continue;
                    try { FsSafe.DeleteFile(full); removed++; PruneEmptyParents(projectRoot, Path.GetDirectoryName(full)); } catch { }
                }
            }
            var oldIds = (previous.Plugins ?? new()).Where(x => !string.IsNullOrWhiteSpace(x.Id)).Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var newIds = PluginRegistry.Plugins.Where(x => x.Problems.Count == 0).Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var off = oldIds.Where(id => !newIds.Contains(id)).OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList();
            if (off.Count > 0) log?.Invoke("  上次工程用到、现在已经不在已安装列表里的插件产物已清：" + string.Join("、", off));
        }

        // 当前已安装插件 id 的资产目录一定可归属到插件；全部清掉后让本次启用的插件重新拷入，
        // 也顺手解决“不勾某插件后再生成，plugin_assets 里的旧副本还在”的实测问题。
        var knownIds = PluginRegistry.Plugins.Select(p => p.Id)
            .Concat(previous?.Plugins?.Select(p => p.Id) ?? Enumerable.Empty<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var knownFolders = new HashSet<string>(knownIds.Select(PluginGen.SafeFolderId), StringComparer.OrdinalIgnoreCase);
        string assets = Path.Combine(projectRoot, "plugin_assets");
        foreach (string dir in knownFolders.Select(x => Path.Combine(assets, x)).Where(Directory.Exists))
        {
            try
            {
                removed += Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count();
                FsSafe.DeleteTree(dir);
            }
            catch { }
        }
        // 什么也无法归属的子目录（编辑器自带资源等）不删，在日志里说出来。
        if (Directory.Exists(assets) && previous is null)
        {
            foreach (string dir in Directory.GetDirectories(assets))
                if (!knownFolders.Contains(Path.GetFileName(dir)))
                    log?.Invoke("  [信息] 保留无法归属到插件清单的旧资源目录：plugin_assets/" + Path.GetFileName(dir));
        }
        return removed;
    }

    /// <summary>当前存档生效集与上一次生成快照是否一致（用于 UI / 构建日志提示）。</summary>
    public static PluginSnapshotCheck Check(CharacterProfile profile)
    {
        string root = ModGenerator.ProjectRootOf(profile);
        var doc = TryRead(root);
        if (doc is null)
        {
            string msg = Directory.Exists(root)
                ? "这个工程还没有插件快照；重新生成时会自动清理已安装插件的旧副本，并建立快照。"
                : "还没有生成过工程，也没有插件快照。";
            return new(false, false, msg);
        }
        var saved = (doc.Plugins ?? new()).Select(p => p.Id + "\u0000" + p.Version).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        var current = PluginRegistry.ActivePlugins.Select(p => p.Id + "\u0000" + p.Version).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        if (saved.SequenceEqual(current, StringComparer.OrdinalIgnoreCase))
            return new(true, true, "当前存档的插件启用集与上次生成快照一致。");
        var missing = saved.Except(current, StringComparer.OrdinalIgnoreCase).Select(x => x.Replace("\u0000", " "))
            .ToList();
        var added = current.Except(saved, StringComparer.OrdinalIgnoreCase).Select(x => x.Replace("\u0000", " "))
            .ToList();
        string diff = (missing.Count > 0 ? "上次有：" + string.Join("、", missing) + "；" : "")
                    + (added.Count > 0 ? "本次为：" + string.Join("、", added) : "");
        return new(true, false, "插件选择与上次生成快照不一致（" + diff + "）。请先重新生成工程，再构建 / 安装。");
    }

    private static string? SafeProjectFile(string projectRoot, string rel)
    {
        if (string.IsNullOrWhiteSpace(rel)) return null;
        string rr = rel.Replace('\\', '/').Trim();
        if (rr.StartsWith("/", StringComparison.Ordinal) || rr.Split('/').Any(seg => seg == "..")) return null;
        try
        {
            string root = Path.GetFullPath(projectRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(projectRoot, rr.Replace('/', Path.DirectorySeparatorChar)));
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch { return null; }
    }

    private static void PruneEmptyParents(string projectRoot, string? dir)
    {
        try
        {
            string root = Path.GetFullPath(projectRoot).TrimEnd(Path.DirectorySeparatorChar);
            while (!string.IsNullOrEmpty(dir))
            {
                string full = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar);
                if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
                    || !full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || !Directory.Exists(full) || Directory.EnumerateFileSystemEntries(full).Any()) break;
                Directory.Delete(full);
                dir = Path.GetDirectoryName(full);
            }
        }
        catch { }
    }
}

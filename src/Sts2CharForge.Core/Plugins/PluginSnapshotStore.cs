using System.Text.Json;
using Sts2CharForge.Core.Generation;
using Sts2CharForge.Core.Profile;

namespace Sts2CharForge.Core.Plugins;

/// <summary>V0.3.281：生成工程记住的插件清单（.forge/plugin_snapshot.json）。</summary>
public sealed class PluginSnapshotDocument
{
    /// <summary>
    /// V0.3.292：快照格式 2 = Files 只记录生成器真正写出的自有文件，不能按插件 id 目录推断。
    /// 旧格式 1 的 Files 是“扫描整个 id 目录”得来的，无法区分编辑器并入产物，因此新清理逻辑不信任它。
    /// </summary>
    public const int CurrentSchema = 2;
    public int Schema { get; set; } = CurrentSchema;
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
    /// <summary>
    /// 由生成器自己写进工程、并由这个插件拥有的相对路径（用 / 分隔）。
    /// 只包含 csFiles / assetFiles 的目标与页面 outputs；**不包含**其他程序写入同一 plugin_assets/&lt;id&gt;/ 的文件。
    /// 清理时只删快照里认识的这些文件。
    /// </summary>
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
    /// 记录生成器自己写出的插件文件：
    /// csFiles 的目标（cs/Plugins/&lt;id&gt;/...）、assetFiles 的目标（plugin_assets/&lt;id&gt;/...），
    /// 以及插件自定义页 outputs 写出的每个目标文件。必须在 CopyInto / WritePages 之后调用。
    ///
    /// V0.3.292：不再扫描整个 cs/Plugins/&lt;id&gt;/ 或 plugin_assets/&lt;id&gt;/ 目录。
    /// 同一目录里可能有编辑器扩展（EnemyForge 等）并入的产物，扫描会把它们当成插件副本并在下次生成时删掉。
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
            foreach (string rel in PluginGen.CopyIntoDestinationFiles(p, profile))
                if (File.Exists(SafeProjectFile(projectRoot, rel) ?? "")) files.Add(rel);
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

    public static void Write(string projectRoot, CharacterProfile profile)
    {
        var doc = Create(projectRoot, profile);
        string path = PathOf(projectRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(doc, JsonOpts), new System.Text.UTF8Encoding(false));
    }

    /// <summary>
    /// 在已清空旧工程（但保留 plugin_assets）之后清理不再属于当前工程的、**生成器自己拥有**的插件文件。
    ///
    /// V0.3.292（用户报告 EnemyForge 产物被删）：
    ///   · 只按可信快照（Schema &gt;= 2）里记录的生成器自有文件逐个删除，**绝不按插件 id
    ///     把 plugin_assets/&lt;id&gt;/ 整棵删掉** —— 同一目录下可能有编辑器扩展（EnemyForge 等）并入的文件；
    ///   · 旧格式快照（Schema 1）的清单是扫描整个 id 目录得来的，无法区分来源，不能用来删除；
    ///     本次保留这些文件，生成结束后写出的新快照只记生成器自有文件；
    ///   · 旧工程没有快照时同样没有 ownership，保留现有 plugin_assets 内容，只由本次 CopyInto 覆盖/补回自有文件。
    /// </summary>
    public static int CleanupAfterClear(string projectRoot, PluginSnapshotDocument? previous,
        CharacterProfile profile, Action<string>? log = null)
    {
        if (!Directory.Exists(projectRoot)) return 0;
        int removed = 0;

        if (previous is not null)
        {
            bool trustedOwnership = previous.Schema >= PluginSnapshotDocument.CurrentSchema;
            if (trustedOwnership)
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
            else
            {
                // 绝不能把旧快照当“插件产物全清单”：它可能就是按目录扫出来的，EnemyForge 并入的
                // 敌人 .cs / 图片 / 本地化都在里面。保留并升级快照，比“清理干净”重要。
                log?.Invoke("  [信息] 旧版插件快照不用于删除 plugin_assets 文件（旧记录无法区分插件副本与编辑器并入产物）；生成后会升级为只记录生成器自有文件的快照。");
            }
        }

        // 旧工程没有快照：没有 ownership（不知道哪些是生成器副本、哪些是编辑器并入产物），
        // 所以保留现有 plugin_assets 内容。本次 CopyInto 会覆盖/补回启用插件的自有文件。
        if (Directory.Exists(Path.Combine(projectRoot, "plugin_assets")) && previous is null)
        {
            foreach (string dir in Directory.GetDirectories(Path.Combine(projectRoot, "plugin_assets")))
                log?.Invoke("  [信息] 旧工程没有插件快照，保留现有资源目录：plugin_assets/" + Path.GetFileName(dir));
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
                ? "这个工程还没有插件快照；重新生成时会保留 plugin_assets 下已有内容（含编辑器并入文件），并建立只记录生成器自有文件的快照。"
                : "还没有生成过工程，也没有插件快照。";
            return new(false, false, msg);
        }
        if (doc.Schema < PluginSnapshotDocument.CurrentSchema)
            return new(true, false, "插件快照是旧版格式（旧记录无法区分生成器副本与编辑器并入文件）；请重新生成工程升级快照。生成时会保留 plugin_assets 下来源不明的内容。");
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

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Sts2CharForge.Core.Effects;
using Sts2CharForge.Core.Profile;

namespace Sts2CharForge.Core.Generation;

public sealed record RitsuLibPackage(string Directory, string Version);

/// <summary>
/// V0.3.293：插件生成的代码（例如 naiyi_story 的 Story / Epoch 代码）可能直接使用 RitsuLib 的
/// <c>STS2RitsuLib</c> 命名空间。插件包本身不携带 RitsuLib 程序集，生成器模板也只引用
/// sts2.dll / 0Harmony.dll —— 不补引用时 dotnet 会报一大片 CS0246。
///
/// 这里在生成结束时检查工程里的 C# 代码是否用了这些命名空间；用了就到本机已安装的 RitsuLib
/// 包里取官方 <c>RitsuLib.References.props</c> 及对应游戏版本的编译引用，复制到
/// <c>libs/RitsuLib/</c>，并在 mod_manifest.json 里登记前置。游戏里仍需要实际安装 RitsuLib。
/// 不联网、不下载，也不把 RitsuLib 的 DLL 打进本模组（props 的引用都是 Private=false）。
/// </summary>
public static class RitsuLibSupport
{
    public const string ModId = "STS2-RitsuLib";
    public const string PropsFileName = "RitsuLib.References.props";
    private const string WorkshopAppId = "2868840";

    private static readonly Regex UseRitsuLib = new(
        @"(?m)^\s*(?:global\s+)?using\s+(?:static\s+)?STS2RitsuLib\b|\bSTS2RitsuLib\.",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] RequiredCompatDlls = { "STS2-RitsuLib.dll", "STS2-RitsuLib.Runtime.dll" };
    private static readonly string[] RequiredSharedDlls =
    {
        "STS2-RitsuLib.Shared.dll", "STS2-RitsuLib.Ui.dll", "STS2-RitsuLib.Settings.dll",
    };

    /// <summary>工程里哪些 C# 文件引用了 STS2RitsuLib（相对路径，用 / 分隔）。</summary>
    public static List<string> FindCodeFilesUsingRitsuLib(string projectRoot)
    {
        var hits = new List<string>();
        if (!Directory.Exists(projectRoot)) return hits;
        try
        {
            foreach (string file in Directory.EnumerateFiles(projectRoot, "*.cs", SearchOption.AllDirectories)
                         .OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                string rel = Path.GetRelativePath(projectRoot, file).Replace('\\', '/');
                if (rel.Split('/').Any(seg => seg is "bin" or "obj" or "build" or ".godot" or "libs")) continue;
                try
                {
                    if (UseRitsuLib.IsMatch(File.ReadAllText(file))) hits.Add(rel);
                }
                catch { /* 单个文件读不了不阻断检查 */ }
            }
        }
        catch { /* 枚举失败就当作没发现；后续编译仍会给出真实错误 */ }
        return hits;
    }

    public static bool NeedsRitsuLib(string projectRoot) => FindCodeFilesUsingRitsuLib(projectRoot).Count > 0;

    /// <summary>
    /// 在本机 mods 目录、游戏数据目录附近的 mods、以及 Steam 创意工坊内容里找已安装的 RitsuLib。
    /// 只找带 mod_manifest.json（id=STS2-RitsuLib）和官方 References.props 的完整包。
    /// </summary>
    public static List<RitsuLibPackage> FindInstalledPackages(CharacterProfile profile)
    {
        var found = new List<RitsuLibPackage>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string root in CandidateRoots(profile))
        {
            foreach (string dir in CandidatePackageDirs(root))
            {
                if (!seen.Add(dir)) continue;
                string props = Path.Combine(dir, PropsFileName);
                string manifest = Path.Combine(dir, "mod_manifest.json");
                if (!File.Exists(props) || !File.Exists(manifest)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                    var r = doc.RootElement;
                    string id = r.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? "" : "";
                    if (!string.Equals(id, ModId, StringComparison.OrdinalIgnoreCase)) continue;
                    string version = r.TryGetProperty("version", out var verEl) ? verEl.GetString() ?? "" : "";
                    found.Add(new RitsuLibPackage(dir, version));
                }
                catch { /* 损坏的清单不算可用安装 */ }
            }
        }
        // 多个版本（例如 mods 和创意工坊各一份）时优先高版本。
        return found.OrderByDescending(x => ParseVersion(x.Version) ?? new Version(0, 0, 0, 0))
            .ThenByDescending(x => x.Version, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// 如果生成出的 C# 用了 STS2RitsuLib，就把本机 RitsuLib 的编译引用补进工程。
    /// 返回 false 时 <paramref name="error"/> 是给用户看的可执行错误；没有用到 RitsuLib 时不做任何事。
    /// </summary>
    public static bool TryEnsure(CharacterProfile profile, string projectRoot, Action<string>? log, out string? error)
    {
        error = null;
        var users = FindCodeFilesUsingRitsuLib(projectRoot);
        if (users.Count == 0) return true;

        var packages = FindInstalledPackages(profile);
        if (packages.Count == 0)
        {
            error = "生成出的代码引用了 RitsuLib（STS2RitsuLib），但没有找到已安装的 RitsuLib（STS2-RitsuLib）引用包："
                + "在游戏 mods 目录或 Steam 创意工坊里需要存在带 " + PropsFileName + " 的 RitsuLib 包。"
                + "请先安装并启用支持当前游戏版本的 RitsuLib，再重新生成工程。引用的文件："
                + FormatFiles(users) + "。";
            return false;
        }

        string? gameVersion = DetectGameVersion(profile) ?? Sts2Metadata.SupportedGameVersion;
        var failures = new List<string>();
        foreach (var pkg in packages)
        {
            string? target = ChooseCompatTarget(pkg.Directory, gameVersion);
            if (target is null)
            {
                failures.Add($"{pkg.Directory}：没有适用于游戏 {gameVersion} 的 compat 目录");
                continue;
            }
            List<string> missing = MissingReferenceFiles(pkg.Directory, target);
            if (missing.Count > 0)
            {
                failures.Add($"{pkg.Directory}：缺少 {string.Join("、", missing)}");
                continue;
            }
            if (!CopyReferences(projectRoot, pkg.Directory, target, out string copyError))
            {
                failures.Add($"{pkg.Directory}：复制引用失败（{copyError}）");
                continue;
            }
            if (!AddManifestDependency(projectRoot, pkg.Version))
            {
                failures.Add($"{pkg.Directory}：mod_manifest.json 无法写入 RitsuLib 前置");
                continue;
            }
            log?.Invoke($"  RitsuLib 引用：检测到 {users.Count} 个文件使用 STS2RitsuLib；"
                + $"已从本机 RitsuLib {pkg.Version}（{pkg.Directory}）复制编译引用（游戏 {gameVersion} → compat/{target}）到 libs/RitsuLib/，"
                + "并在 mod_manifest.json 里声明依赖 STS2-RitsuLib。");
            return true;
        }

        error = "生成出的代码引用了 RitsuLib（STS2RitsuLib），但找到的 RitsuLib 包无法使用："
            + string.Join("；", failures) + "。引用的文件：" + FormatFiles(users) + "。";
        return false;
    }

    private static IEnumerable<string> CandidateRoots(CharacterProfile p)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                string full = Path.GetFullPath(path.Trim());
                if (seen.Add(full)) list.Add(full);
            }
            catch { }
        }
        void AddAround(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            Add(path);
            Add(PathAutoDetect.FindModsDir(path));
            string? steamApps = FindSteamApps(path);
            if (steamApps is not null) Add(Path.Combine(steamApps, "workshop", "content", WorkshopAppId));
        }

        AddAround(p.Paths.InstallDir);
        AddAround(p.Paths.GameDataDir);
        AddAround(p.Paths.VanillaProject);
        Add(PathAutoDetect.FindModsDir());
        string? autoGame = PathAutoDetect.FindGameDir();
        if (autoGame is not null)
        {
            Add(Path.Combine(autoGame, "mods"));
            string? steamApps = FindSteamApps(autoGame);
            if (steamApps is not null) Add(Path.Combine(steamApps, "workshop", "content", WorkshopAppId));
        }
        return list.Where(Directory.Exists);
    }

    private static IEnumerable<string> CandidatePackageDirs(string root)
    {
        yield return root;
        string[] subs;
        try { subs = Directory.GetDirectories(root); }
        catch { yield break; }
        foreach (string dir in subs) yield return dir;
    }

    private static string? FindSteamApps(string? start)
    {
        if (string.IsNullOrWhiteSpace(start)) return null;
        try
        {
            string? dir = Path.GetFullPath(start.Trim());
            for (int i = 0; i < 12 && !string.IsNullOrWhiteSpace(dir); i++)
            {
                if (string.Equals(Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                        "steamapps", StringComparison.OrdinalIgnoreCase))
                    return dir;
                dir = Path.GetDirectoryName(dir);
            }
        }
        catch { }
        return null;
    }

    private static string? DetectGameVersion(CharacterProfile p)
    {
        var starts = new List<string?>
        {
            p.Paths.GameDataDir, p.Paths.InstallDir, PathAutoDetect.FindGameDir(), p.Paths.VanillaProject,
        };
        foreach (string? start in starts)
        {
            if (string.IsNullOrWhiteSpace(start)) continue;
            try
            {
                string? dir = Path.GetFullPath(start.Trim());
                for (int i = 0; i < 4 && !string.IsNullOrWhiteSpace(dir); i++)
                {
                    string? version = Sts2Metadata.GameVersion(dir);
                    if (!string.IsNullOrWhiteSpace(version)) return version;
                    dir = Path.GetDirectoryName(dir);
                }
            }
            catch { }
        }
        return null;
    }

    private static string? ChooseCompatTarget(string packageDir, string? gameVersion)
    {
        string compatRoot = Path.Combine(packageDir, "compat");
        if (!Directory.Exists(compatRoot)) return null;
        Version? game = ParseVersion(gameVersion);
        var targets = new List<(string Name, Version Ver)>();
        try
        {
            foreach (string dir in Directory.GetDirectories(compatRoot))
            {
                string name = Path.GetFileName(dir);
                if (ParseVersion(name) is { } v) targets.Add((name, v));
            }
        }
        catch { return null; }
        if (targets.Count == 0) return null;
        var eligible = game is null ? targets : targets.Where(x => x.Ver <= game).ToList();
        if (eligible.Count == 0) return null;
        return eligible.OrderByDescending(x => x.Ver).First().Name;
    }

    private static List<string> MissingReferenceFiles(string packageDir, string target)
    {
        var missing = new List<string>();
        if (!File.Exists(Path.Combine(packageDir, PropsFileName))) missing.Add(PropsFileName);
        foreach (string name in RequiredCompatDlls)
            if (!File.Exists(Path.Combine(packageDir, "compat", target, name))) missing.Add($"compat/{target}/{name}");
        foreach (string name in RequiredSharedDlls)
            if (!File.Exists(Path.Combine(packageDir, "shared", name))) missing.Add($"shared/{name}");
        return missing;
    }

    private static bool CopyReferences(string projectRoot, string packageDir, string target, out string error)
    {
        error = "";
        try
        {
            string dest = Path.Combine(projectRoot, "libs", "RitsuLib");
            if (Directory.Exists(dest)) FsSafe.DeleteTree(dest);
            string compatDest = Path.Combine(dest, "compat", target);
            string sharedDest = Path.Combine(dest, "shared");
            Directory.CreateDirectory(compatDest);
            Directory.CreateDirectory(sharedDest);
            FsSafe.Copy(Path.Combine(packageDir, PropsFileName), Path.Combine(dest, PropsFileName), overwrite: true);
            // 复制该 compat 版本和 shared 下的全部 DLL（props 只引用其中固定的几个；多带的 DLL 不会被引用）。
            foreach (string file in Directory.EnumerateFiles(Path.Combine(packageDir, "compat", target), "*.dll"))
                FsSafe.Copy(file, Path.Combine(compatDest, Path.GetFileName(file)), overwrite: true);
            foreach (string file in Directory.EnumerateFiles(Path.Combine(packageDir, "shared"), "*.dll"))
                FsSafe.Copy(file, Path.Combine(sharedDest, Path.GetFileName(file)), overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool AddManifestDependency(string projectRoot, string version)
    {
        try
        {
            string path = Path.Combine(projectRoot, "mod_manifest.json");
            if (!File.Exists(path)) return false;
            if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject root) return false;
            if (root["dependencies"] is not JsonArray deps)
            {
                deps = new JsonArray();
                root["dependencies"] = deps;
            }
            var existing = deps.OfType<JsonObject>().FirstOrDefault(x =>
                string.Equals((string?)x["id"], ModId, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                var dep = new JsonObject { ["id"] = ModId };
                if (!string.IsNullOrWhiteSpace(version)) dep["min_version"] = version;
                deps.Add(dep);
            }
            else if (string.IsNullOrWhiteSpace((string?)existing["min_version"]) && !string.IsNullOrWhiteSpace(version))
            {
                existing["min_version"] = version;
            }
            File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }), new UTF8Encoding(false));
            return true;
        }
        catch { return false; }
    }

    private static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string s = text.Trim().TrimStart('v', 'V');
        return Version.TryParse(s, out var v) && v.Build >= 0 ? v : null;
    }

    private static string FormatFiles(IReadOnlyList<string> files) =>
        string.Join("、", files.Take(5)) + (files.Count > 5 ? $" 等 {files.Count} 个" : "");
}

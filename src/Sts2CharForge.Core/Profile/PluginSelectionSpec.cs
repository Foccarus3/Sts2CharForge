using System.Text.Json.Serialization;

namespace Sts2CharForge.Core.Profile;

/// <summary>
/// V0.3.281：每个角色存档自己的插件启用集。
///
/// <para><see cref="Mode"/> = <see cref="InheritGlobalMode"/>（默认，旧存档没有这个字段时等价于此）：
/// 沿用它生成时全局 plugins/_enabled.json 的启用结果；<see cref="CustomMode"/>：只用
/// <see cref="Enabled"/> 里列出的已安装插件 id（允许覆盖全局禁用，只影响当前存档）。</para>
/// </summary>
public sealed class PluginSelectionSpec
{
    public const string InheritGlobalMode = "InheritGlobal";
    public const string CustomMode = "Custom";

    /// <summary>"InheritGlobal"（默认）或 "Custom"。</summary>
    public string Mode { get; set; } = InheritGlobalMode;

    /// <summary>Custom 模式下本存档启用的插件 id（不含路径、版本；载入时与已安装插件比对）。</summary>
    public List<string> Enabled { get; set; } = new();

    [JsonIgnore]
    public bool IsCustom => string.Equals((Mode ?? "").Trim(), CustomMode, StringComparison.OrdinalIgnoreCase);

    /// <summary>读入存档后收敛：只认两种模式；自定义 id 去空、去重、保持顺序。</summary>
    public void Normalize()
    {
        Mode = string.Equals((Mode ?? "").Trim(), CustomMode, StringComparison.OrdinalIgnoreCase) ? CustomMode : InheritGlobalMode;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Enabled = (Enabled ?? new List<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Where(seen.Add)
            .ToList();
    }
}

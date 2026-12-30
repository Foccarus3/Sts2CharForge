using System.Text;
using Sts2CharForge.Core.Generation;
using Sts2CharForge.Core.Profile;

namespace Sts2CharForge.Core.Plugins;

/// <summary>
/// 插件效果的「模板 → 代码」渲染，以及插件自带文件随 mod 打包（V0.2.315）。
///
/// <para>模板占位符（大小写不敏感）：</para>
/// <list type="bullet">
///   <item><c>{amount}</c> —— 这条效果的数值（状态那条链勾了「数值 = 本状态的层数」时是 <c>(int)base.Amount</c>）</item>
///   <item><c>{self}</c> —— 「自己」那个 Creature 表达式（卡牌/遗物/药水 = <c>base.Owner.Creature</c>，状态 = <c>base.Owner</c>）</item>
///   <item><c>{player}</c> —— 玩家表达式</item>
///   <item><c>{foe}</c> —— 「指定敌人」那个表达式（卡牌 = <c>cardPlay.Target</c>；没有选中目标时链上会兜底第一个敌人）</item>
///   <item><c>{choice}</c> —— <c>choiceContext</c></item>
///   <item><c>{cardSelf}</c> —— 这张牌（<c>this</c>），只在卡牌链有效</item>
///   <item><c>{power}</c> —— 这条效果「增益 / 减益」选的状态类名（要模板自己 <c>PowerCmd.Apply&lt;{power}&gt;</c> 那样用）</item>
///   <item><c>{card}</c> —— 「目标卡」选的那张牌的类名</item>
/// </list>
/// </summary>
public static class PluginGen
{
    /// <summary>渲染一个插件效果；<paramref name="e"/> 不是插件种类时返回 null。</summary>
    public static string? Render(EffectSpec e, PluginCtx ctx)
    {
        string kind = (e.Kind ?? "").Trim();
        var spec = PluginRegistry.EffectOf(kind);
        if (spec is null) return null;
        string body = spec.Emit ?? "";
        if (string.IsNullOrWhiteSpace(body)) return null;

        string amount = ctx.AmountOverride ?? Lit.Dec(e.Amount);
        string upgradeAmount = Lit.Dec(e.UpgradeAmount);
        // 有 var 时 OnUpgrade 已经 UpgradeValueBy 到变量上，{upgradedAmount} 就是 amount；
        // 没有 var 时没有变量可升级，这里按 base.IsUpgraded 现算（只影响 emit 的实际效果）。
        string upgradedAmount = !ctx.CardSelfIsCard
            ? amount   // 遗物 / 药水 / 状态没有 IsUpgraded，不能生成 base.IsUpgraded
            : (!string.IsNullOrWhiteSpace(spec.Var)
                ? amount   // 有 var：OnUpgrade 已经 UpgradeValueBy 到变量上
                : $"(base.IsUpgraded ? ({amount} + {upgradeAmount}) : {amount})");
        string text = body
            .Replace("{amount}", amount, StringComparison.OrdinalIgnoreCase)
            .Replace("{upgradeamount}", upgradeAmount, StringComparison.OrdinalIgnoreCase)
            .Replace("{upgradedamount}", upgradedAmount, StringComparison.OrdinalIgnoreCase)
            .Replace("{self}", ctx.Self, StringComparison.OrdinalIgnoreCase)
            .Replace("{player}", ctx.Player, StringComparison.OrdinalIgnoreCase)
            .Replace("{foe}", ctx.Foe, StringComparison.OrdinalIgnoreCase)
            // V0.2.337：{target} = 「当前指向对象」（和 {foe} 同一个表达式；状态链上就是触发器的目标 / 兜底第一个敌人）
            .Replace("{target}", ctx.Foe, StringComparison.OrdinalIgnoreCase)
            .Replace("{targetorfirst}", ctx.Foe, StringComparison.OrdinalIgnoreCase)
            .Replace("{choice}", ctx.Choice, StringComparison.OrdinalIgnoreCase)
            .Replace("{cardself}", ctx.CardSelf, StringComparison.OrdinalIgnoreCase)
            .Replace("{power}", (e.PowerId ?? "").Trim(), StringComparison.OrdinalIgnoreCase)
            .Replace("{card}", (e.SpawnCardId ?? "").Trim(), StringComparison.OrdinalIgnoreCase)
            // ===== V0.2.338：把「上下文 / 对象 / 变化的卡牌」也交给插件 =====
            .Replace("{combatstate}", ctx.CombatState, StringComparison.OrdinalIgnoreCase)
            .Replace("{cardplay}", ctx.CardPlay, StringComparison.OrdinalIgnoreCase)
            .Replace("{state}", ctx.State, StringComparison.OrdinalIgnoreCase)
            .Replace("{spawncardtype}", ctx.SpawnCardType ?? ("ModelDb.Card<" + CSharpCodeGen.CardTypeExpr(null, (e.SpawnCardId ?? "").Trim()) + ">()"), StringComparison.OrdinalIgnoreCase)
            .Replace("{amountformula}", ctx.AmountOverride ?? amount, StringComparison.OrdinalIgnoreCase)
            .ReplaceLineEndings("\n");
        // 「变化这张牌」这种动作是本工具踩过坑的（打出的牌在 Play 摞里 → Transform 会丢牌），
        // 所以包里给一个**宏**，插件写 {transformSelf:类名} 就展开成验证过的写法（1 张换 1 张）。
        return TransformSelfMacro(text, ctx);
    }

    /// <summary>
    /// 展开 <c>{transformSelf:类名}</c>：把「这张牌变成另一张」做成宏（V0.2.338）。
    ///
    /// <para>为什么不直接让插件写 <c>CardCmd.Transform(this, …)</c>：打出的牌此刻躺在「打出」那一摞里，
    /// 本体 Transform 会把新牌塞回同一摞 → 战斗结束看不见（我们踩过）。这里展开成验证过的写法：
    /// 新牌进弃牌堆 + 把这张牌消耗掉（1 张换 1 张）。只替换占位符本身，不碰其它文本。</para>
    /// </summary>
    private static string TransformSelfMacro(string text, PluginCtx ctx)
    {
        const string key = "{transformSelf:";
        int at = text.IndexOf(key, StringComparison.OrdinalIgnoreCase);
        int guard = 0;
        while (at >= 0 && guard++ < 16)
        {
            int close = text.IndexOf('}', at);
            if (close < 0) break;
            string cls = text.Substring(at + key.Length, close - at - key.Length).Trim();
            string made = $"__plugMade{guard}";
            string store = $"CardModel {made} = {ctx.CombatState}.CreateCard(ModelDb.Card<{cls}>(), {ctx.Player}); await CardPileCmd.Add({made}, PileType.Discard);";
            string body = !ctx.CardSelfIsCard
                ? store   // 没有「这张牌」的链（状态 / 遗物 / 药水 / 非卡牌上的锻造图）：只把新牌放进弃牌堆
                : store + $" if ({ctx.CardSelf}.Pile is not null) await CardCmd.Exhaust({ctx.Choice}, {ctx.CardSelf});";
            text = text[..at] + body + text[(close + 1)..];
            at = text.IndexOf(key, at + body.Length, StringComparison.OrdinalIgnoreCase);
        }
        return text;
    }

    /// <summary>把渲染结果写进 <see cref="CodeWriter"/>（多行时每行都写）。返回是否写入了（false = 不是插件种类）。</summary>
    public static bool TryEmit(CodeWriter w, EffectSpec e, PluginCtx ctx)
    {
        string? text = Render(e, ctx);
        if (text is null) return false;
        foreach (string line in text.Split('\n'))
            w.Line(line);
        return true;
    }

    /// <summary>把渲染结果按缩进写进 <see cref="StringBuilder"/>（锻造节点图那条链用）。返回是否写入了。</summary>
    public static bool TryEmit(StringBuilder sb, string indent, EffectSpec e, PluginCtx ctx)
    {
        string? text = Render(e, ctx);
        if (text is null) return false;
        foreach (string line in text.Split('\n'))
            sb.AppendLine(indent + line);
        return true;
    }

    /// <summary>
    /// V0.2.368：锻造图【效果】节点那条链专用 —— 和 <see cref="TryEmit(StringBuilder,string,EffectSpec,PluginCtx)"/> 一样，
    /// 但**多一步节点字段替换**：插件在 <c>forgeModules[].fields[]</c> 里声明的那些栏位，
    /// emit 里写 <c>{字段key}</c> 就会被换成节点上填的值（没填用声明里的默认值）。
    ///
    /// <para>为什么单独开一个方法而不是改老的：老调用点（卡牌 / 遗物 / 药水 / 状态四条链）一个字符都不用动，
    /// 也就不可能因为这次改动改变它们的生成文本（红线）。</para>
    /// </summary>
    public static bool TryEmitNode(StringBuilder sb, string indent, EffectSpec e, PluginCtx ctx,
        IReadOnlyDictionary<string, string>? nodeFields)
    {
        string? text = Render(e, ctx);
        if (text is null) return false;
        text = SubstituteNodeFields(text, e, nodeFields);
        foreach (string line in text.Split('\n'))
            sb.AppendLine(indent + line);
        return true;
    }

    /// <summary>把 <c>{字段key}</c> 换成节点上填的值（空 = 用声明里的默认值）。</summary>
    public static string SubstituteNodeFields(string text, EffectSpec e, IReadOnlyDictionary<string, string>? nodeFields)
    {
        var fields = PluginRegistry.NodeFieldsOf(e.Kind);
        if (fields.Count == 0 || string.IsNullOrEmpty(text)) return text;
        foreach (var f in fields)
        {
            string key = (f.Key ?? "").Trim();
            if (key.Length == 0) continue;
            string value = "";
            if (nodeFields is not null && nodeFields.TryGetValue(key, out string? v) && !string.IsNullOrWhiteSpace(v)) value = v.Trim();
            else value = (f.Default ?? "").Trim();
            text = text.Replace("{" + key + "}", value, StringComparison.OrdinalIgnoreCase);
        }
        return text;
    }

    /// <summary>
    /// 把插件的自带文件拷进生成工程（需求③「插件内容可以正常与 mod 一同打包」）：
    /// <list type="bullet">
    ///   <item><c>CsFiles</c> → <c>cs/Plugins/&lt;插件 id&gt;/…</c>（会被一起编译进 mod 的 dll）</item>
    ///   <item><c>AssetFiles</c> → <c>plugin_assets/&lt;插件 id&gt;/…</c>（留在工程里，随打包一起走）</item>
    /// </list>
    /// 返回写进去的文件数。
    /// </summary>
    /// <summary>插件 id → cs/Plugins、plugin_assets 下安全目录名（沿用旧规则：非字母数字下划线换 _）。</summary>
    public static string SafeFolderId(string id) =>
        string.Concat((id ?? "").Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_'));

    /// <summary>
    /// V0.3.281：插件清单里的文件路径是不是「随存档变化」——带 {ModId}/{ProfileName}/{CharClass}
    /// 占位符或 * / ? 通配符。加载时不做逐文件存在检查（等按存档展开时再查）。
    /// </summary>
    public static bool IsDynamicFilePattern(string? pattern) =>
        !string.IsNullOrEmpty(pattern) && pattern.IndexOfAny(new[] { '{', '*', '?' }) >= 0;

    /// <summary>把清单里的相对路径占位符换成当前存档上下文（只支持明确列出的几个）。</summary>
    private static string ExpandProfileTokens(string pattern, CharacterProfile? profile)
    {
        if (profile is null || pattern.IndexOf('{') < 0) return pattern;
        string charClass = "";
        try { charClass = Generation.Naming.From(profile).CharClass; } catch { }
        return pattern
            .Replace("{ModId}", profile.ModId ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{ProfileName}", profile.SaveName ?? "", StringComparison.OrdinalIgnoreCase)
            .Replace("{CharClass}", charClass, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>路径模板 → 源文件全路径 + 目标相对文件名的实际列表（支持 * / ** / ?）。</summary>
    internal static List<(string Source, string DestRelative)> ResolveFilePatterns(
        PluginSpec p, IEnumerable<string> patterns, CharacterProfile? profile)
    {
        var result = new List<(string Source, string DestRelative)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string pluginRoot = Path.GetFullPath(p.Dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string rootPrefix = pluginRoot + Path.DirectorySeparatorChar;
        foreach (string raw in patterns.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            string rel = ExpandProfileTokens(raw.Trim(), profile).Replace('\\', '/').TrimStart('/');
            if (rel.Length == 0 || rel.Split('/').Any(seg => seg == "..")) continue;
            bool glob = rel.IndexOfAny(new[] { '*', '?' }) >= 0;
            if (!glob)
            {
                string full;
                try { full = Path.GetFullPath(Path.Combine(p.Dir, rel.Replace('/', Path.DirectorySeparatorChar))); }
                catch { continue; }
                if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) continue;
                if (seen.Add(full + "\0" + Path.GetFileName(full)))
                    result.Add((full, Path.GetFileName(full)));
                continue;
            }

            // 通配符：以第一个通配符前的目录为根搜索，再按相对该根的子路径放到目标目录，
            // 这样 external/{ModId}/**/*.cs 里不同子目录的同名文件不会互相覆盖。
            int firstWild = rel.IndexOfAny(new[] { '*', '?' });
            string before = rel.Substring(0, firstWild);
            int slash = before.LastIndexOf('/');
            string staticDirRel = slash >= 0 ? before.Substring(0, slash) : "";
            string searchRoot;
            try { searchRoot = Path.GetFullPath(Path.Combine(p.Dir, staticDirRel.Replace('/', Path.DirectorySeparatorChar))); }
            catch { continue; }
            if (!searchRoot.StartsWith(pluginRoot, StringComparison.OrdinalIgnoreCase)) continue;
            if (!Directory.Exists(searchRoot)) continue;
            var rx = new System.Text.RegularExpressions.Regex(
                "^" + GlobToRegex(rel) + "$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
            IEnumerable<string> found;
            try { found = Directory.EnumerateFiles(searchRoot, "*", SearchOption.AllDirectories); }
            catch { continue; }
            foreach (string file in found.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                string full = Path.GetFullPath(file);
                if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                string wholeRel = Path.GetRelativePath(pluginRoot, full).Replace('\\', '/');
                if (!rx.IsMatch(wholeRel)) continue;
                string destRel = Path.GetRelativePath(searchRoot, full).Replace('\\', '/');
                string key = full + "\0" + destRel;
                if (destRel.Length == 0 || destRel.Split('/').Any(seg => seg is "" or "." or "..")) continue;
                if (seen.Add(key)) result.Add((full, destRel));
            }
        }
        return result;
    }

    private static string GlobToRegex(string glob)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < glob.Length; i++)
        {
            char c = glob[i];
            if (c == '*')
            {
                bool doubleStar = i + 1 < glob.Length && glob[i + 1] == '*';
                if (doubleStar)
                {
                    i++;
                    if (i + 1 < glob.Length && glob[i + 1] == '/') { i++; sb.Append("(?:.*/)?"); }
                    else sb.Append(".*");
                }
                else sb.Append("[^/]*");
            }
            else if (c == '?') sb.Append("[^/]");
            else sb.Append(System.Text.RegularExpressions.Regex.Escape(c.ToString()));
        }
        return sb.ToString();
    }

    /// <summary>
    /// 生成器从插件清单拷进工程的目标文件（相对工程根，/ 分隔）。
    ///
    /// 与 <see cref="CopyInto"/> 走同一套 ResolveFilePatterns，只列出 csFiles / assetFiles 真正会写出的目标；
    /// **不扫描目录**。V0.3.292：编辑器扩展（如 EnemyForge）会把并入产物写进同一个
    /// plugin_assets/&lt;插件id&gt;/ 目录，扫描目录会把它们误记成插件产物，下一次生成就会删掉。
    /// 快照只使用这份清单（+ 实际写出的页面 outputs）。
    /// </summary>
    public static List<string> CopyIntoDestinationFiles(PluginSpec p, CharacterProfile? profile)
    {
        var files = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        if (p.Problems.Count > 0 || !p.Enabled) return files.ToList();
        string csPrefix = "cs/Plugins/" + SafeFolderId(p.Id) + "/";
        string assetPrefix = "plugin_assets/" + SafeFolderId(p.Id) + "/";
        foreach (var (_, destRel) in ResolveFilePatterns(p, p.CsFiles, profile))
            files.Add(csPrefix + destRel.Replace('\\', '/'));
        foreach (var (_, destRel) in ResolveFilePatterns(p, p.AssetFiles, profile))
            files.Add(assetPrefix + destRel.Replace('\\', '/'));
        return files.ToList();
    }

    public static int CopyInto(string projectRoot, CharacterProfile? profile = null)
    {
        int n = 0;
        foreach (var p in PluginRegistry.Plugins)
        {
            if (p.Problems.Count > 0 || !p.Enabled) continue;   // V0.2.358：禁用的插件不随 mod 打包
            string csDest = Path.Combine(projectRoot, "cs", "Plugins", SafeFolderId(p.Id));
            string assetDest = Path.Combine(projectRoot, "plugin_assets", SafeFolderId(p.Id));
            foreach (var (src, destRel) in ResolveFilePatterns(p, p.CsFiles, profile))
                n += CopyResolved(src, csDest, destRel);
            foreach (var (src, destRel) in ResolveFilePatterns(p, p.AssetFiles, profile))
                n += CopyResolved(src, assetDest, destRel);
        }
        // v0.113：旧插件常用的 Rng.Shuffle / CardSelectCmd.PushSelector 需要兼容层（只改生成工程里的副本）
        if (n > 0) Generation.PluginCompatGen.Apply(projectRoot);
        return n;

    }

    private static int CopyResolved(string src, string destDir, string destRel)
    {
        try
        {
            string root = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string dest = Path.GetFullPath(Path.Combine(root, destRel.Replace('/', Path.DirectorySeparatorChar)));
            if (!dest.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(src)) return 0;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(src, dest, overwrite: true);
            return 1;
        }
        catch
        {
            return 0;   // 拷贝失败也不能挡住生成（插件是附加内容）
        }
    }

    /// <summary>
    /// V0.3.281：插件自定义页会生成哪些相对工程根的路径（供快照 / 下次重新生成前清理）。
    /// 只报 Produces 且页面自身无问题的输出；不实际写文件。
    /// </summary>
    public static List<string> PageOutputPaths(PluginSpec pl)
    {
        var set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        if (pl.Problems.Count > 0) return new List<string>();
        foreach (var page in pl.Pages.Where(x => x is not null && x.Produces && x.Problems.Count == 0))
        {
            List<(string Target, string Content)> generated;
            try { generated = Renders(pl, page); }
            catch { continue; }
            foreach (var (target, _) in generated)
            {
                string rel = (target ?? "").Replace('\\', '/').Trim();
                while (rel.StartsWith("./", StringComparison.Ordinal)) rel = rel.Substring(2);
                if (rel.Length == 0 || rel.StartsWith("/", StringComparison.Ordinal) || rel.Split('/').Any(seg => seg == "..")) continue;
                set.Add(rel);
            }
        }
        return set.ToList();
    }

    // ==================== 自定义页面（V0.2.319）====================

    /// <summary>
    /// 把一页的栏位值渲染成 <see cref="PluginPageSpec.Emit"/> 的文本（占位符 <c>{字段key}</c>）。
    ///
    /// <para>V0.2.349（框架）：<c>list</c> 栏位用**块**展开 ——</para>
    /// <code>
    /// {moves}
    ///     new Move("{name}", {damage}),
    /// {/moves}
    /// </code>
    /// <para>块里每行渲染一遍，行内可用该行的子栏位，以及 <c>{index}</c>（从 1 起）/ <c>{index0}</c>（从 0 起）。
    /// 没写块（或没配对）时这个 list 不产出任何文本（配对错误在加载时已经报进 <see cref="PluginPageSpec.Problems"/>）。</para>
    /// </summary>
    public static string RenderPage(PluginSpec p, PluginPageSpec page)
    {
        // V0.2.357：一页可以产出**多个文件**（outputs[]）；没写 outputs 就是老的「一个 target + 一段 emit」。
        // 预览里按文件分段显示（每段前一行「// ---- 文件：… ----」），一眼看出每个文件长什么样。
        if (page.Outputs.Count > 0)
        {
            var sb = new StringBuilder();
            foreach (var o in page.Outputs)
            {
                if (o is null || !o.Ok) continue;
                if (o.IsRowOutput)
                {
                    var lf = page.Fields.FirstOrDefault(x => x is not null && x.IsList
                        && string.Equals((x.Key ?? "").Trim(), (o.ForEach ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
                    if (lf is null) continue;
                    var rows = PluginRegistry.PageRowsOf(p, page, lf);
                    for (int i = 0; i < rows.Count; i++)
                    {
                        sb.AppendLine($"// ---- 文件（按「{lf.Key}」第 {i + 1} 行）：{RenderTarget(o.Target, p, page, lf, rows[i], i)} ----");
                        sb.AppendLine(RenderOne(o.Emit, p, page, lf, rows[i], i));
                    }
                    continue;
                }
                sb.AppendLine($"// ---- 文件：{RenderTarget(o.Target, p, page, null, null, 0)} ----");
                sb.AppendLine(RenderOne(o.Emit, p, page, null, null, 0));
            }
            return sb.ToString().ReplaceLineEndings("\n");
        }
        return RenderOne(page.Emit ?? "", p, page, null, null, 0).ReplaceLineEndings("\n");
    }

    /// <summary>
    /// 把一个值转义成能安全放进 C# **普通字符串字面量**（<c>"…"</c>）里的内容（V0.3.113）。
    ///
    /// <para>为什么需要：插件模板以前只有 <c>{Key}</c>，值原样塞进去 —— 用户填了个 Windows 路径
    /// （<c>E:\gif\a.gif</c>、尤其是以 <c>\</c> 结尾的目录）就会把收尾引号转义掉，
    /// 生成出来的 C# 从那一行开始整串语法错（<c>CS1056 意外的字符"\"</c> + <c>CS1003 应输入","</c>）。
    /// 模板里写 <c>{Key:str}</c> 就会先转义再填（反斜杠、引号、换行都安全）。</para>
    /// </summary>
    internal static string EscapeForCSharpString(string? v)
    {
        string s = v ?? "";
        var sb = new StringBuilder(s.Length + 8);
        foreach (char ch in s)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\r': sb.Append("\\r"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                case '\0': sb.Append("\\0"); break;
                default: sb.Append(ch); break;
            }
        }
        return sb.ToString();
    }

    /// <summary>把一段文本里的 <c>{Key}</c> / <c>{Key}</c> 都换掉；<c>{Key}</c> 走原样，<c>{Key:str}</c> 先按 C# 字符串转义。</summary>
    private static string ReplaceFieldValue(string text, string key, string? value)
    {
        string k = (key ?? "").Trim();
        if (k.Length == 0) return text;
        text = text.Replace("{" + k + ":str}", EscapeForCSharpString(value), StringComparison.OrdinalIgnoreCase);
        return text.Replace("{" + k + "}", value ?? "", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>渲染一段模板：行内子栏位（按行产出时）→ list 块 → 页面级标量 → 条件宏。</summary>
    private static string RenderOne(string text, PluginSpec p, PluginPageSpec page,
        PluginFieldSpec? rowList, Dictionary<string, string>? row, int rowIndex)
    {
        text ??= "";
        if (rowList is not null && row is not null)
        {
            text = text
                .Replace("{index0}", rowIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
                .Replace("{index}", (rowIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
            // V0.2.374（用户反馈「不能用嵌套 list 复刻老界面」）：**一层嵌套列表**先展开。
            // 父行里那一格存的是多行文本（一行一条，子栏位按声明顺序用 | 分隔），
            // 这里按 {子列表key} … {/子列表key} 展开，块里可用子栏位 + {index} / {index0}。
            foreach (var sub in rowList.Fields.Where(x => x is not null && x.IsList && !string.IsNullOrWhiteSpace(x.Key)))
                text = ExpandRowListBlock(text, sub, PluginRegistry.RowValueOf(rowList, row, sub));
            foreach (var sub in rowList.Fields.Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Key) && !x.IsList))
                text = ReplaceFieldValue(text, sub.Key, PluginRegistry.RowValueOf(rowList, row, sub));
        }
        // V0.2.380（缺口文档第 12 节「页面间共享数据」）：跨页取值 {页面id:栏位key}
        // 例：「遭遇页」里写 {enemy:name} 就能取到「敌人页」的 name —— 不必把同一个 ID 在两个页面各填一遍。
        text = ExpandPageRefs(p, text);
        foreach (var lf in page.Fields.Where(x => x is not null && x.IsList))
            text = ExpandListBlock(text, p, page, lf);
        foreach (var f in page.Fields.Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Key) && !x.IsList))
        {
            // V0.2.378：visibleWhen 不成立的栏位按**空值**参与模板（不残留旧值）
            bool vis = PluginRegistry.FieldVisible(f, k =>
                page.Fields.FirstOrDefault(x => x is not null && string.Equals((x.Key ?? "").Trim(), k, StringComparison.OrdinalIgnoreCase)) is { } ctl
                    ? PluginRegistry.PageValueOf(p, page, ctl) : null);
            text = ReplaceFieldValue(text, f.Key, vis ? PluginRegistry.PageValueOf(p, page, f) : "");
        }
        return ExpandConditions(text, p, page, rowList, row);
    }

    /// <summary>把 target 模板渲染成实际路径（行内子栏位 + 页面级标量；值做文件名安全处理）。</summary>
    private static string RenderTarget(string target, PluginSpec p, PluginPageSpec page,
        PluginFieldSpec? rowList, Dictionary<string, string>? row, int rowIndex)
    {
        string path = (target ?? "").Replace("{id}", p.Id, StringComparison.OrdinalIgnoreCase);
        if (rowList is not null && row is not null)
        {
            path = path
                .Replace("{index0}", rowIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
                .Replace("{index}", (rowIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
            foreach (var sub in rowList.Fields.Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Key)))
                path = path.Replace("{" + sub.Key.Trim() + "}", FileSafe(PluginRegistry.RowValueOf(rowList, row, sub)), StringComparison.OrdinalIgnoreCase);
        }
        foreach (var f in page.Fields.Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Key) && !x.IsList))
            path = path.Replace("{" + f.Key.Trim() + "}",
                f.IsRef ? PluginRegistry.PageValueOf(p, page, f) : FileSafe(PluginRegistry.PageValueOf(p, page, f)),
                StringComparison.OrdinalIgnoreCase);
        return path.Replace('\\', '/').Trim();
    }

    /// <summary>
    /// 条件宏（V0.2.357）：<c>{#key}…{/key}</c> = 该字段**有值**才渲染；<c>{^key}…{/^key}</c> = 为空才渲染。
    /// 「有值」= 非空、且不是 0 / false / 否。按行产出时行内子栏位也能当条件。
    /// </summary>
    private static string ExpandConditions(string text, PluginSpec p, PluginPageSpec page,
        PluginFieldSpec? rowList, Dictionary<string, string>? row)
    {
        if (string.IsNullOrEmpty(text)) return text;
        for (int guard = 0; guard < 200; guard++)
        {
            bool did = false;
            var keys = new List<(string Key, string Value)>();
            foreach (var f in page.Fields.Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Key) && !x.IsList))
                keys.Add((f.Key.Trim(), PluginRegistry.PageValueOf(p, page, f)));
            if (rowList is not null && row is not null)
                foreach (var sub in rowList.Fields.Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Key)))
                    keys.Add((sub.Key.Trim(), PluginRegistry.RowValueOf(rowList, row, sub)));
            foreach (var (ck, cv) in keys)
            {
                foreach (bool wantTruthy in new[] { true, false })
                {
                    string open = wantTruthy ? "{#" + ck + "}" : "{^" + ck + "}";
                    string close = wantTruthy ? "{/" + ck + "}" : "{/^" + ck + "}";
                    int at = text.IndexOf(open, StringComparison.OrdinalIgnoreCase);
                    if (at < 0) continue;
                    int end = text.IndexOf(close, at + open.Length, StringComparison.OrdinalIgnoreCase);
                    if (end < 0) continue;      // 没配对：原样留着（加载时已报问题）
                    string inner = text.Substring(at + open.Length, end - at - open.Length);
                    bool keep = IsTruthy(cv) == wantTruthy;
                    text = text.Substring(0, at) + (keep ? inner : "") + text.Substring(end + close.Length);
                    did = true;
                    break;
                }
                if (did) break;
            }
            if (!did) break;
        }
        return text;
    }

    /// <summary>条件宏里的「有值」判据（空 / 0 / false / 否 都算没有）。</summary>
    private static bool IsTruthy(string? v)
    {
        string s = (v ?? "").Trim();
        if (s.Length == 0) return false;
        if (s is "0" || s == "否") return false;
        return !string.Equals(s, "false", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// V0.2.374：展开**嵌套**列表块（父行里的 <c>{子列表key} … {/子列表key}</c>）。
    /// 数据来源 = 父行那一格里存的多行文本：一行一条，子栏位按声明顺序用 <c>|</c> 分隔。
    /// 块里可用子栏位 + <c>{index}</c>（从 1 起）/ <c>{index0}</c>（从 0 起）。
    /// </summary>
    /// <summary>
    /// V0.2.380：把 <c>{页面id:栏位key}</c> 换成**那一页**里那个栏位的值（页面间共享数据）。
    /// 找不到页面 / 栏位时**原样留着**（校验器会报，不会静默变成空）。
    /// </summary>
    private static string ExpandPageRefs(PluginSpec p, string text)
    {
        if (string.IsNullOrEmpty(text) || p?.Pages is null) return text;
        return System.Text.RegularExpressions.Regex.Replace(text, @"\{([A-Za-z0-9_\-]+):([A-Za-z0-9_\-]+)\}", m =>
        {
            string pid = m.Groups[1].Value, fkey = m.Groups[2].Value;
            var target = p.Pages.FirstOrDefault(x => x is not null && string.Equals((x.Id ?? "").Trim(), pid, StringComparison.OrdinalIgnoreCase));
            if (target is null) return m.Value;
            var f = target.Fields.FirstOrDefault(x => x is not null && string.Equals((x.Key ?? "").Trim(), fkey, StringComparison.OrdinalIgnoreCase));
            if (f is null || f.IsList) return m.Value;
            return PluginRegistry.PageValueOf(p, target, f);
        });
    }

    private static string ExpandRowListBlock(string text, PluginFieldSpec listField, string raw)
    {
        string key = (listField.Key ?? "").Trim();
        if (key.Length == 0 || string.IsNullOrEmpty(text)) return text;
        string open = "{" + key + "}";
        string close = "{/" + key + "}";
        int at = text.IndexOf(open, StringComparison.OrdinalIgnoreCase);
        int guard = 0;
        while (at >= 0 && guard++ < 200)
        {
            int end = text.IndexOf(close, at + open.Length, StringComparison.OrdinalIgnoreCase);
            if (end < 0) break;
            string inner = text.Substring(at + open.Length, end - at - open.Length);
            var subRows = PluginRegistry.ParseSubRows(listField, raw);
            var sb = new StringBuilder();
            for (int idx = 0; idx < subRows.Count; idx++)
                sb.AppendLine(RenderSubRow(inner, listField, subRows[idx], idx));
            text = text.Substring(0, at) + sb.ToString() + text.Substring(end + close.Length);
            at = text.IndexOf(open, StringComparison.OrdinalIgnoreCase);
        }
        return text;
    }

    /// <summary>
    /// V0.2.376：渲染**一行**（支持任意层嵌套）：先展开这一行里的深层 list 块，再替换标量与 {index}。
    /// </summary>
    private static string RenderSubRow(string inner, PluginFieldSpec listField,
        Dictionary<string, string> row, int idx)
    {
        string one = inner;
        var subs = (listField.Fields ?? new List<PluginFieldSpec>())
            .Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Key)).ToList();
        foreach (var deep in subs.Where(x => x.IsList))
            one = ExpandRowListBlock(one, deep, row.TryGetValue(deep.Key!.Trim(), out string? rv) ? (rv ?? "") : "");
        one = one
            .Replace("{index0}", idx.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{index}", (idx + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
        foreach (var s2 in subs.Where(x => !x.IsList))
        {
            string k2 = s2.Key!.Trim();
            // V0.2.378：行内也可以 visibleWhen（条件看同一行的其它子栏位）
            bool vis = PluginRegistry.FieldVisible(s2, k => row.TryGetValue(k, out string? cv) ? cv : null);
            one = ReplaceFieldValue(one, k2, vis && row.TryGetValue(k2, out string? v2) ? (v2 ?? "") : "");
        }
        return one;
    }
    /// <summary>展开一个 list 栏位的块：<c>{key} … {/key}</c>（可能出现多次）。</summary>
    private static string ExpandListBlock(string text, PluginSpec p, PluginPageSpec page, PluginFieldSpec listField)
    {
        string key = (listField.Key ?? "").Trim();
        if (key.Length == 0 || string.IsNullOrEmpty(text)) return text;
        string open = "{" + key + "}";
        string close = "{/" + key + "}";
        int at = text.IndexOf(open, StringComparison.OrdinalIgnoreCase);
        int guard = 0;
        while (at >= 0 && guard++ < 200)
        {
            int end = text.IndexOf(close, at + open.Length, StringComparison.OrdinalIgnoreCase);
            if (end < 0) break;      // 没配对：原样留着（加载时已报问题）
            string inner = text.Substring(at + open.Length, end - at - open.Length);
            var rows = PluginRegistry.PageRowsOf(p, page, listField);
            var sb = new StringBuilder();
            for (int i = 0; i < rows.Count; i++)
            {
                string one = inner
                    .Replace("{index}", (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
                    .Replace("{index0}", i.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
                // V0.2.374：父行里的**嵌套 list** 也在这里展开（父行那一格存的是多行文本）
                foreach (var sub in listField.Fields.Where(x => x is not null && x.IsList && !string.IsNullOrWhiteSpace(x.Key)))
                    one = ExpandRowListBlock(one, sub, PluginRegistry.RowValueOf(listField, rows[i], sub));
                foreach (var sub in listField.Fields.Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Key) && !x.IsList))
                    one = ReplaceFieldValue(one, sub.Key, PluginRegistry.RowValueOf(listField, rows[i], sub));
                sb.Append(one);
            }
            string replaced = sb.ToString();
            text = text.Substring(0, at) + replaced + text.Substring(end + close.Length);
            at = text.IndexOf(open, Math.Min(text.Length, at + replaced.Length), StringComparison.OrdinalIgnoreCase);
        }
        return text;
    }
    /// <summary>这页要写进工程的相对路径（<c>{id}</c> / <c>{字段key}</c> 都会替换）。</summary>
    public static string TargetOf(PluginSpec p, PluginPageSpec page)
    {
        string path = (page.Target ?? "").Replace("{id}", p.Id, StringComparison.OrdinalIgnoreCase);
        foreach (var f in page.Fields.Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Key)))
            path = path.Replace("{" + f.Key.Trim() + "}",
                f.IsList ? "" : FileSafe(PluginRegistry.PageValueOf(p, page, f)), StringComparison.OrdinalIgnoreCase);
        return path.Replace('\\', '/').Trim();
    }

    /// <summary>
    /// V0.2.357：一页要写的全部文件（<c>(相对路径, 内容)</c>）。没有 <see cref="PluginPageSpec.Outputs"/> 就是
    /// 老的一个文件；写了 outputs 就有多个 —— 其中 <c>forEach</c> 那条会按 list 的每一行各出一个文件。
    /// 生成端（<see cref="WritePages"/>）和界面的「生成到当前工程」都走这一份，避免两边口径不一致。
    /// </summary>
    public static List<(string Target, string Content)> Renders(PluginSpec p, PluginPageSpec page)
    {
        var list = new List<(string, string)>();
        if (page.Outputs.Count > 0)
        {
            foreach (var o in page.Outputs)
            {
                if (o is null || !o.Ok) continue;
                if (o.IsRowOutput)
                {
                    var lf = page.Fields.FirstOrDefault(x => x is not null && x.IsList
                        && string.Equals((x.Key ?? "").Trim(), (o.ForEach ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
                    if (lf is null) continue;
                    var rows = PluginRegistry.PageRowsOf(p, page, lf);
                    for (int i = 0; i < rows.Count; i++)
                    {
                        string target = RenderTarget(o.Target, p, page, lf, rows[i], i);
                        if (target.Length == 0) continue;
                        list.Add((target, RenderOne(o.Emit, p, page, lf, rows[i], i).ReplaceLineEndings("\n")));
                    }
                    continue;
                }
                string one = RenderTarget(o.Target, p, page, null, null, 0);
                if (one.Length == 0) continue;
                list.Add((one, RenderOne(o.Emit, p, page, null, null, 0).ReplaceLineEndings("\n")));
            }
            return list;
        }
        string legacy = TargetOf(p, page);
        if (legacy.Length == 0) return list;
        list.Add((legacy, RenderPage(p, page)));
        return list;
    }

    /// <summary>把一页的全部文件写进工程目录；返回写成功的文件数（失败的单个文件跳过，不影响别的）。</summary>
    public static int WritePageTo(string projectRoot, PluginSpec p, PluginPageSpec page)
    {
        int n = 0;
        foreach (var (target, content) in Renders(p, page))
        {
            try
            {
                string full = Path.GetFullPath(Path.Combine(projectRoot, target.Replace('/', Path.DirectorySeparatorChar)));
                string rootFull = Path.GetFullPath(projectRoot);
                if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) continue;   // 越界，跳过
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, content, new System.Text.UTF8Encoding(false));
                n++;
            }
            catch { /* 插件是附加内容：写失败不能挡住生成 */ }
        }
        return n;
    }
    /// <summary>路径里用的值：去掉非法字符（用户可能把事件名填成中文 / 带空格）。</summary>
    private static string FileSafe(string v)
    {
        var sb = new StringBuilder();
        foreach (char c in (v ?? "").Trim())
            sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.' || c > 0x7F ? c : '_');
        return sb.ToString();
    }

    /// <summary>
    /// 把插件「自定义页」里填的值渲染成文件写进生成工程（只处理 <see cref="PluginPageSpec.Produces"/> 的页）。
    /// 生成时调一次 —— 于是这些内容随 mod 一起编译 / 打包。返回写进去的文件数。
    /// </summary>
    public static int WritePages(string projectRoot)
    {
        int n = 0;
        foreach (var pl in PluginRegistry.Plugins)
        {
            if (pl.Problems.Count > 0 || !pl.Enabled) continue;   // V0.2.358：禁用的插件不产出
            foreach (var page in pl.Pages.Where(x => x is not null && x.Produces && x.Problems.Count == 0))
            {
                // V0.2.357：一页可能产出多个文件（outputs[] / 按行）—— 统一走 WritePageTo
                n += WritePageTo(projectRoot, pl, page);
            }
        }
        return n;
    }

    /// <summary>生成时拼给模板用的上下文（每条链自己填）。</summary>
    /// <summary>
    /// 模板上下文（V0.2.338 扩充）：每条链填自己那份表达式，插件模板里的占位符就从这里换。
    /// 新加的几项都有默认值 —— 老调用点不改也能编译，只是那几个占位符在没传的链上等于默认写法。
    /// </summary>
    public readonly record struct PluginCtx(
        string Self, string Player, string Foe, string Choice,
        string CardSelf = "this", string? AmountOverride = null,
        // V0.2.338：把「上下文」也暴露给插件 —— 以前只有 amount / 目标，拿不到战斗状态、本次出牌、状态实例
        string CombatState = "base.Owner.Creature.CombatState",
        string CardPlay = "cardPlay",
        string State = "this",
        string? SpawnCardType = null,
        // V0.2.339：这一条链上「这张牌」到底是不是**真的卡牌**（卡牌链 / 卡牌上的锻造图 = true）。
        // {transformSelf:…} 宏只在这条为 true 时才「顺手把这张牌消耗掉」——
        // 遗物 / 药水 / 状态的 this 是遗物 / 药水 / 状态对象，没有 CardModel.Pile，写那句会 CS1061。
        bool CardSelfIsCard = true);
}

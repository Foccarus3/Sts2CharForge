using System.Reflection;
using System.Text;
using Sts2CharForge.Core.Effects;
using Sts2CharForge.Core.Profile;

namespace Sts2CharForge.Core.Generation;

public sealed record GenerationResult(bool Success, string ProjectRoot, List<ValidationIssue> Issues, List<string> Log);

/// <summary>把一份 profile 变成完整的、可构建的模组工程。</summary>
public static class ModGenerator
{
    /// <summary>
    /// 当前生成器版本：优先读程序集 InformationalVersion（App.csproj 的 V0.x.y），
    /// 单文件发布读不到时退回 exe 的 ProductVersion。构建日志第一行会打出来。
    /// </summary>
    public static string BuildVersion()
    {
        try
        {
            string? info = Assembly.GetEntryAssembly()?
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info)) return info.Trim();
            string? product = System.Diagnostics.Process.GetCurrentProcess().MainModule?
                .FileVersionInfo.ProductVersion;
            if (!string.IsNullOrWhiteSpace(product)) return product.Trim();
            return Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "未知";
        }
        catch { return "未知"; }
    }

    public static GenerationResult Generate(CharacterProfile profile, Action<string>? log = null)
    {
        var lines = new List<string>();
        void Log(string s) { lines.Add(s); log?.Invoke(s); }

        // V0.3.71：构建日志第一行就把生成器版本写出来。
        // 用户反馈过「日志里只有游戏版本，没有工具版本」，导致拿旧环境包生成还以为是新版。
        Log($"生成器版本：{BuildVersion()}（支持游戏 {Sts2Metadata.SupportedGameVersion}）");

        // V0.3.281：静态插件目录（效果种类 / 触发 / 页面…）必须等于当前存档选的启用集。
        // 通常打开存档时 UI 已加载好；这里兜底覆盖 CLI / 测试 / 切换选择后直接 Generate 的情况。
        try
        {
            if (Plugins.PluginRegistry.EnsureSelectionForProfile(profile))
                Log("  已按当前存档的插件启用集重新加载插件目录");
        }
        catch (Exception ex)
        {
            Log("  [警告] 按当前存档的插件启用集加载失败（继续生成）：" + ex.Message);
        }

        // 状态改名的「显示名」表：卡面/遗物/药水文字渲染都要用它（必须在校验和生成之前设好）
        EffectCatalog.SetPowerRenames(profile.VanillaPowerOverrides);

        // 锻造【效果】模块（V0.2.129）：老存档（只有老字段）先幂等迁出 EffectSpec；
        // 「用新编辑器改过」的那些再把 spec 回写成老字段 —— 生成端 / 卡面文案 / 图标收集读的都是老字段。
        // 老存档（EffectFromLegacy = true）**不会被回写**，生成结果逐字不变。
        ForgeEffectBridge.Normalize(profile);
        foreach (var fg in ForgeEffectBridge.GraphsOf(profile)) ForgeEffectBridge.SyncGraph(fg);
        // V0.2.146：「数值公式」框里填了**纯常数**（例：1）的，生成前折进固定数值
        //（校验器那边也折了一遍；这里再兜一次，保证任何入口生成出来的代码都用那个数字 —— 幂等）。
        ProfileFactory.FoldPlainConstantAmountFormulas(profile);
        // V0.3.83：一张卡 + 多份初始复制 → 展开成独立 CardModel（多人同步；
        // 只改本次生成的临时 profile，用户存档里的 StartingCopies 不变）。
        // V0.3.183：默认和本体一样「同一个类重复 N 次」（不生成副本类）。
        // 只有存档里勾了「初始卡份数拆成独立副本」（保旧存档 / 多人排障）时才走 V0.3.83 那套展开。
        if (profile.SplitStarterCopies)
        {
            profile = StarterCopyGen.Expand(profile, Log);
        }
        else if (profile.Cards.Any(c => c is not null && c.InStartingDeck && !c.IsVanillaCard && c.StartingCopies > 1))
        {
            Log("  初始卡份数按本体做法：同一个类重复 N 次（不生成 XxxCopyN 副本类；旧存档里若已有 _COPYn，请勾「初始卡份数拆成独立副本」再重建）");
        }
        // V0.3.189：变化卡牌「只变化这张卡」=「目标卡」的无效配置（把 X 变成 X）在生成前清掉。
        ProfileFactory.RepairNoOpTransformScope(profile);
        // 「生成调试日志」（V0.2.142）用的临时变量序号：整次生成从头开始
        //（「同一份存档生成两次文本逐字节相同」是既有红线，见 DebugLogGen._seq；各 Source 生成器里还会各自再归零一次）。
        DebugLogGen.Reset();
        // 自定义状态登记：卡牌/遗物/药水的「施加增益/减益」要能引用它们
        // V0.2.247：条件里那个「范围（可按组）」要靠存档查组名（卡牌/遗物/药水/状态四条链共用一处）。
        EffectCatalog.SetDisplayProfile(profile);
        // 注意：这里必须和 UI（MainWindow 的 SetCustomPowers）一样，只登记**启用**的状态。
        // 否则「停用/删除过的状态」也会被当成「存在」，校验器就放过了引用它的卡牌，
        // 而生成时又跳过它（ModGenerator 下面按 CustomPowerGen.IsActive 生成类）——
        // 结果 dotnet 直接报 CS0246 找不到类型，用户只看到一堆看不懂的编译错误。
        EffectCatalog.SetCustomPowers(profile.CustomPowers
            .Select((cp, i) => (ClassName: CustomPowerGen.ClassNameOf(profile, cp, i), cp.Name,
                AllowNegativeLayers: cp.AllowNegativeLayers, Single: cp.Single, Active: CustomPowerGen.IsActive(cp)))
            .Where(x => x.Active && !string.IsNullOrWhiteSpace(x.Name))
            .Select(x => (x.ClassName, x.Name, x.AllowNegativeLayers, x.Single)));

        // 自定义关键词登记：范围限定里的「自定义关键词那一组」要用它显示中文名
        // （正式生成走的是 SpawnFiltersFor(profile)，登记表只是给没有 profile 参数的提示文案兜底）。
        EffectCatalog.SetCustomKeywords(KeywordGen.All(profile)
            .Select(x => (x.Key, KeywordGen.DisplayName(x.Spec, x.Key))));

        // 先算出工程目录（类名表就在它上一级），再做「修引用 + 冻结类名」——
        // **必须在校验之前**：用户报的那些「引用的召唤物 / 卡牌找不到」是**错误级**的校验项，
        // 先修好引用，校验才不会把这些已经能自动修好的问题当成拦路虎。
        var n = Naming.From(profile);
        if (!string.Equals(n.ModId, profile.ModId, StringComparison.Ordinal))
            Log($"  模组 ID：{profile.ModId} → {n.ModId}（按存档名自动加后缀，避免不同存档 / 创意工坊路径互相覆盖）");
        // 遗物的「自动类名跟着序号走」（用户要求，第 11 批 ②）：先把「没填类名」的和
        // 「写着本工具以前自动生成的那个名字」的遗物，按它**现在的位置**重新编号；
        // 用户手填的类名一个字符都不动（判据见 Naming.RenumberRelicClassNames / IsAutoRelicClassName）。
        // ⚠ 必须排在 NameStabilizer 的 Freeze 之前 —— 那一步会把「留空的类名」永久写实，
        // 先写实了就轮不到「按新序号重编」了。这一步是幂等的：编号正好对上的不会被动。
        int relicRenumbered = n.RenumberRelicClassNames(profile.Relics);
        if (relicRenumbered > 0)
            Log($"  遗物英文类名已按当前顺序重新编号（自动名 / 没填类名的 {relicRenumbered} 只；手填的没动）");
        // 药水同理（用户要求第 6 条「药水方面参考遗物的优化方案」）：同一套语义、同一个位置。
        // 语义：手填的一律不动 / 工具自动生成的按当前序号重命名 / 没填的保持留空只记序号。
        // ⚠ 同样必须在 NameStabilizer 的 Freeze 之前（Freeze 会把留空的药水类名永久写实）。
        int potionRenumbered = n.RenumberPotionClassNames(profile.Potions);
        if (potionRenumbered > 0)
            Log($"  药水英文类名已按当前顺序重新编号（自动名 / 没填类名的 {potionRenumbered} 瓶；手填的没动）");
        // 卡牌同理（用户要求第 1 条《卡牌页优化.md》，拍板 Q5 = A）：
        // 序号口径 = **列表里全部行**（本体卡 / 初始打击防御也占号），自动名跟着这个号走。
        // 语义：手填的一律不动 / 工具自动生成的按当前行号重命名 / 没填的保持留空只记序号。
        // ⚠ 同样必须在 NameStabilizer 的 Freeze 之前（Freeze 会把留空的卡牌类名永久写实）。
        // ⚠ 走 NameStabilizer.RenumberCardNames 而不是 Naming.RenumberCardClassNames：
        //    卡牌是唯一一种**会被别的模型按类名引用**的东西（效果里的「目标卡」/「转化为先古卡」/
        //    锻造图的「目标卡」字段），改号的同时必须把那些引用一起改掉，否则会指向同名的新主人。
        var cardRenameNotes = new List<string>();
        int cardRenumbered = NameStabilizer.RenumberCardNames(profile, cardRenameNotes);
        if (cardRenumbered > 0)
            Log($"  卡牌英文类名已按当前序号重新编号（自动名 / 没填类名的 {cardRenumbered} 张；手填的没动）");
        foreach (string note in cardRenameNotes) Log("  " + note);
        if (string.IsNullOrWhiteSpace(profile.Paths.OutputDir))
            profile.Paths.OutputDir = Path.Combine(AppContext.BaseDirectory, "自定义角色");
        string root = ProjectRootOf(profile);
        try
        {
            var stabilize = NameStabilizer.Stabilize(profile, root);
            foreach (string note in stabilize.Notes) Log("  " + note);
            if (stabilize.Changed)
                Log($"  已固定英文类名 / 关键词键并修好失效引用（{stabilize.Notes.Count} 处）："
                    + "以后再加 / 删 / 拖动条目，已经固定的名字都不会变");
        }
        catch (Exception ex) { Log("  [警告] 类名固定 / 引用修复失败（继续生成）：" + ex.Message); }

        var issues = ProfileValidator.Validate(profile);
        if (issues.Any(i => i.IsError))
        {
            Log("配置校验未通过，已中止生成：");
            foreach (var i in issues.Where(i => i.IsError)) Log("  " + i);
            return new GenerationResult(false, "", issues, lines);
        }
        foreach (var i in issues) Log("  " + i);

        // 逐帧动画（动图拆帧）：先算一遍计划 —— 后面写 ModEntry（注册行）和写帧资源都要用它。
        // 计划里的提示行（解不开 / 没待机 / 尺寸不一致…）一起打进日志，出问题时用户能直接看到原因。
        AnimFramesGen.Plan? animPlan = null;
        if (FrameAnimGen.Needs(profile))
        {
            animPlan = AnimFramesGen.BuildPlan(profile, Log);
            foreach (string note in animPlan.Notes) Log("  " + note);
            if (!animPlan.Ok)
            {
                Log("逐帧动画：计划不可用（见上面的错误行），本次不生成任何动画资源。");
                animPlan = null;
            }
        }



        // V0.3.281：旧工程的插件快照必须在“清旧工程”之前读出来；清理完再按它删上次的插件产物。
        Plugins.PluginSnapshotDocument? previousPluginSnapshot = null;
        bool clearedExistingProject = false;

        // 每次生成都先清掉旧工程：上一次生成留下的 cs 文件（删掉的卡/状态/遗物）如果留着，
        // 会引用已经不存在的类 → 编译直接失败。清干净重新写，保证「生成出来的 = 当前配置」。
        if (Directory.Exists(root) && LooksLikeGeneratedProject(root))
        {
            try
            {
                previousPluginSnapshot = Plugins.PluginSnapshotStore.TryRead(root);
                // V0.3.10：清旧工程但保留 `plugin_assets/`（插件的图片不随构建消失，详见
                // ClearGeneratedProjectKeepingPluginAssets 的注释）。
                ClearGeneratedProjectKeepingPluginAssets(root);
                clearedExistingProject = true;
                Log("  已清掉上一次生成的工程（保留 plugin_assets：插件资产不随构建删除）");
            }
            catch (Exception ex)
            {
                // 旧工程里只要有一个带「只读 / 隐藏」属性的文件，整棵目录就删不掉（异常消息里出现的
                // 偏偏只有那个文件的文件名，用户看不出来是什么原因）。FsSafe 已经先递归清过一遍属性了，
                // 这里不再往上抛：接着写的时候 FsSafe 会逐个文件再处理，真写不进去才报带「怎么办」的错。
                Log("  [警告] 清理旧工程失败（继续生成，可能会有旧文件残留）：" + ex.Message);
            }
        }
        Directory.CreateDirectory(root);
        Log($"生成工程目录：{root}");
        // V0.3.281：快照存在 → 清掉上次属于插件生成物的具体文件（含已取消 / 卸载插件、页面 outputs）。
        // V0.3.292（EnemyForge 产物被删）：只信任“只记生成器自有文件”的新版快照；旧快照 / 无快照时
        // 保留 plugin_assets 现有内容，绝不按“已安装插件 id”把 plugin_assets/<id> 整棵删除
        //（同目录下可能有 EnemyForge 等编辑器扩展并入的产物）。
        if (clearedExistingProject)
        {
            int pluginRemoved = Plugins.PluginSnapshotStore.CleanupAfterClear(root, previousPluginSnapshot, profile, Log);
            if (pluginRemoved > 0) Log($"  已清理上次的插件生成物：{pluginRemoved} 个文件");
            if (previousPluginSnapshot is not null)
                Log("  上次插件快照：" + string.Join("、", (previousPluginSnapshot.Plugins ?? new()).Select(x => x.Id + " V" + x.Version)));
        }

        // 目标目录到底能不能写：先探一次，省得写了半个工程才在某个 png 上炸出 Access denied
        if (FsSafe.ProbeWritable(root) is string notWritable) Log("  [警告] " + notWritable);

        ProjectFilesGen.WriteText(Path.Combine(root, "project.godot"), ProjectFilesGen.ProjectGodot(n));
        ProjectFilesGen.WriteText(Path.Combine(root, n.ModId + ".csproj"), ProjectFilesGen.Csproj(n));
        ProjectFilesGen.WriteText(Path.Combine(root, n.ModId + ".sln"), ProjectFilesGen.Sln(n));
        ProjectFilesGen.WriteText(Path.Combine(root, "mod_manifest.json"), ProjectFilesGen.Manifest(profile));
        ProjectFilesGen.WriteText(Path.Combine(root, "export_presets.cfg"), ProjectFilesGen.ExportPresets());
        ProjectFilesGen.WriteText(Path.Combine(root, "export_pck.ps1"), ProjectFilesGen.ExportPckScript(n));
        ProjectFilesGen.WriteText(Path.Combine(root, "build.ps1"), ProjectFilesGen.BuildScript(n));
        Log("  工程文件（project.godot / csproj / sln / 清单 / 导出预设 / 构建脚本）");

        string cs = Path.Combine(root, "cs");
        ProjectFilesGen.WriteText(Path.Combine(cs, "GlobalUsings.cs"), CSharpCodeGen.GlobalUsings(profile));
        ProjectFilesGen.WriteText(Path.Combine(cs, n.CharClass + ".cs"), CSharpCodeGen.CharacterSource(profile));
        ProjectFilesGen.WriteText(Path.Combine(cs, n.CardPoolClass + ".cs"), CSharpCodeGen.CardPoolSource(profile));
        // 「诅咒 / 先古卡」的外观池：只在那一页给它们设了边框颜色时才生成
        // （池里没有卡，只负责让这两类牌的 FrameMaterial 有个地方取）
        if (profile.CurseStyle.Any)
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, n.CurseStylePoolClass + ".cs"),
                CSharpCodeGen.SpecialStylePoolSource(profile, profile.CurseStyle, n.CurseStylePoolClass, "诅咒",
                    CSharpCodeGen.SpecialFrameMaterialOf(profile, profile.CurseStyle, "curse")!));
            Log($"  已生成诅咒的外观池（卡框 = {profile.CurseStyle.Display}）");
        }
        if (profile.AncientStyle.Any)
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, n.AncientStylePoolClass + ".cs"),
                CSharpCodeGen.SpecialStylePoolSource(profile, profile.AncientStyle, n.AncientStylePoolClass, "先古卡",
                    CSharpCodeGen.SpecialFrameMaterialOf(profile, profile.AncientStyle, "ancient")!));
            // 先古卡不显示普通 Frame（NCard 里 _frame.Visible = 稀有度 != Ancient），
            // 所以还要一个补丁去染 AncientBorder / AncientBanner 的 modulate
            ProjectFilesGen.WriteText(Path.Combine(cs, n.CharClass + "StyledCardTint.cs"), PatchesGen.StyledCardTintSource(profile));
            Log($"  已生成先古卡的外观池（卡框 = {profile.AncientStyle.Display}）+ 先古边框染色补丁");
        }
        ProjectFilesGen.WriteText(Path.Combine(cs, n.RelicPoolClass + ".cs"), CSharpCodeGen.RelicPoolSource(profile));
        ProjectFilesGen.WriteText(Path.Combine(cs, n.PotionPoolClass + ".cs"), CSharpCodeGen.PotionPoolSource(profile));
        ProjectFilesGen.WriteText(Path.Combine(cs, "ModEntry.cs"), PatchesGen.ModEntrySource(profile, animPlan));
        ProjectFilesGen.WriteText(Path.Combine(cs, "Patches.cs"), PatchesGen.PatchesSource(profile));
        // V0.2.260（用户要求）：先古道具专属（古老牙齿 / 尘封魔典 / 欧洛巴斯之触）—— 三个勾都不勾就**一个文件都不多**
        if (AncientItemPatchGen.Needs(profile))
            ProjectFilesGen.WriteText(Path.Combine(cs, AncientItemPatchGen.File + ".cs"), AncientItemPatchGen.Source(profile));
        // 锻造节点图的运行时辅助：**只有真的用了节点图才写**（空图 = 一个文件都不多，默认档逐字不变）。
        // 「数值公式」用的是同一个运行时辅助类（公式求值器是共用的），所以卡牌上写了公式也要写这个文件；
        // V0.2.164 起遗物 / 药水 / 自定义状态的触发器上写了公式同样要（那三条链走全内联求值）。
        if (ForgeGraphGen.AnyGraphs(profile) || ForgeGraphGen.AnyCardFormula(profile) || ForgeGraphGen.AnyNonCardFormula(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, ForgeGraphGen.RuntimeFile + ".cs"), ForgeGraphGen.RuntimeSource(profile));
            // 「当遗物被点击时」要一个 Harmony 补丁（只有真的用了那条时机才写）
            string clickPatch = ForgeGraphGen.RelicClickPatchSource(profile);
            if (clickPatch.Length > 0)
                ProjectFilesGen.WriteText(Path.Combine(cs, ForgeGraphGen.RelicClickPatchFile + ".cs"), clickPatch);
        }
        // ⚠ V0.2.130：原来这里写「牌堆实时张数」的辅助文件（cs/ForgePileCountVar.cs）——
        //    用户要求整块去掉「卡面显示牌堆张数（{DrawPile}/{DiscardPile}/{ExhaustPile}）」，
        //    所以那个开关 / 那三个变量 / 这个辅助类**一起删了**（见 docs\QUEUE.md 第 17 批）。
        // 自定义状态的「覆盖血条」：只有真的配了颜色才写（不配 = 一个文件都不多，也不打那个补丁）
        if (HpBarOverlayGen.Needs(profile))
            ProjectFilesGen.WriteText(Path.Combine(cs, HpBarOverlayGen.File + ".cs"), HpBarOverlayGen.Source(profile));
        // V0.3.150：「生成卡牌时」+ 数值 0（= 一次生成行为只触发一次）用的批标记 + 前缀补丁；
        // 没用到就不写这个文件（老存档一个文件都不多）
        if (GenBatchGen.Needs(profile))
            ProjectFilesGen.WriteText(Path.Combine(cs, GenBatchGen.File + ".cs"), GenBatchGen.Source(profile));
        // 卡牌图鉴（本体 NCardLibrary）对 mod 角色的补丁：**每个存档都写** ——
        // 只要玩的是我们生成的 mod 角色，本体图鉴打开时就会 KeyNotFoundException（表里没有我们的角色），
        // 那个异常抛在 NSubmenuStack.Push 里 → 图鉴卡在打开到一半（用户实测）。
        ProjectFilesGen.WriteText(Path.Combine(cs, CardLibraryGen.File + ".cs"), CardLibraryGen.Source(profile));
        // V0.3.186（用户报「不入池的卡牌和遗物在百科中一直被锁着无法查看」）：
        // 百科只认池子里的「已解锁」集合，没进池的自有卡 / 遗物会永远锁着 —— 补两个小补丁把它们在百科里解锁。
        if (CompendiumGen.Needs(profile))
            ProjectFilesGen.WriteText(Path.Combine(cs, CompendiumGen.File + ".cs"), CompendiumGen.Source(profile));
        // V0.3.252（用户报「弃牌堆显示 0 张牌但实际有牌」）：生成卡牌进非手牌堆没有旧节点，
        // 原版不会触发 CardAddFinished，顶部计数停在旧值。补发计数事件（只影响显示计数）。
        if (GeneratedCardPileCountGen.Needs(profile))
            ProjectFilesGen.WriteText(Path.Combine(cs, GeneratedCardPileCountGen.File + ".cs"), GeneratedCardPileCountGen.Source(profile));
        // V0.3.199（用户报「无色牌没勾加入卡池，商店还是能拿到」）：无色卡池的 GetUnlockedCards 里摘掉它们。
        if (ColorlessPoolFilterGen.Needs(profile))
            ProjectFilesGen.WriteText(Path.Combine(cs, ColorlessPoolFilterGen.File + ".cs"), ColorlessPoolFilterGen.Source(profile));
        // 逐帧动画的游戏侧两个文件：只有勾了总开关而且待机有素材时才写
        if (animPlan is not null)
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, FrameAnimGen.RuntimeFile + ".cs"), FrameAnimGen.RuntimeSource(profile));
            ProjectFilesGen.WriteText(Path.Combine(cs, FrameAnimGen.PatchesFile + ".cs"), FrameAnimGen.PatchesSource(profile));
        }
        else
        {
            // 关掉总开关后重新生成时，要把上一次留下的这两个文件删掉：它们的类还在程序集里、
            // Harmony 补丁照样会被 PatchAll 打上（但注册表是空的 → 表现为「角色立绘不动」而不是报错，很难查）。
            foreach (string f in new[] { FrameAnimGen.RuntimeFile, FrameAnimGen.PatchesFile })
            {
                string stale = Path.Combine(cs, f + ".cs");
                if (File.Exists(stale)) { try { FsSafe.DeleteFile(stale); Log("  已删掉上一次生成的 " + f + ".cs（总开关关掉了）"); } catch { } }
            }
        }

        // 「引用了没声明的动态变量」的生成后自检（说明见下面那段）
        var varProblems = new List<string>();
        void AuditVars(string modelName, string src)
        {
            var missingVars = CSharpCodeGen.MissingDynamicVars(src);
            if (missingVars.Count > 0) varProblems.Add($"{modelName} → " + string.Join("、", missingVars));
        }

        // 卡牌 / 诅咒 / 先古卡：三种都生成到 cs/Cards/ 下（诅咒和先古卡也是 CardModel 的子类），
        // 只是各自的模板不同（诅咒：-1 费 + Curse 类型 + OnTurnEndInHand；先古卡：普通卡 + 稀有度 Ancient）
        int cardIndex = 0;
        foreach (var card in profile.AllCards)
        {
            // 本体卡引用（打击 / 防御）没有自己的类、没有自己的本地化，只有初始卡组里那一行
            if (card.IsVanillaCard) continue;
            string cardCls = n.CardClassName(profile, card);
            string cardSrc = card.IsCurseCard
                ? CSharpCodeGen.CurseSource(profile, card, cardIndex)
                : CSharpCodeGen.CardSource(profile, card, cardIndex);
            ProjectFilesGen.WriteText(Path.Combine(cs, "Cards", cardCls + ".cs"), cardSrc);
            AuditVars(cardCls, cardSrc);
            cardIndex++;
        }

        // ===== 生成后自检：卡池 / 初始卡组里引用的卡类，必须有对应的 cs/Cards/*.cs =====
        // 踩过这个坑：没填英文类名的卡在文件里声明成了另一个名字（列表下标 vs 自有卡序号不一致），
        // 生成出来是「SevenCard9.cs 里写着 class SevenCard11」，编译直接报
        // CS0246: 未能找到类型或命名空间名"SevenCard9"。这里提前拦住并说清楚是哪张卡。
        {
            var writtenCards = profile.AllCards.Where(c => !c.IsVanillaCard)
                .Select(c => n.CardClassName(profile, c)).ToHashSet(StringComparer.Ordinal);
            var referenced = System.Text.RegularExpressions.Regex
                .Matches(CSharpCodeGen.CardPoolSource(profile), @"ModelDb\.Card<(\w+)>\(\)")
                .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
            var missing = referenced.Where(x => !writtenCards.Contains(x)).ToList();
            if (missing.Count > 0)
            {
                issues.Add(new Generation.ValidationIssue("错误", "生成出来的卡池引用了没有生成的卡类："
                    + string.Join("、", missing) + "（这类不一致会让 dotnet 报 CS0246）。"
                    + "常见原因是两张卡取了同一个英文类名，或者卡牌英文类名留空后和别的卡撞名 —— "
                    + "到「卡牌」页给它们填上各自的英文类名再生成。"));
            }
        }

        // ===== 生成后自检：有没有「引用了、但 CanonicalVars 里没声明」的动态变量 =====
        // 本体的 DynamicVars 按名字取，取不到就抛 KeyNotFoundException —— 而且只在游戏里炸：
        // 表现是**牌组界面打不开、一片空白**（用户实测报过）。这种错编译期看不出来，所以生成后自己查。
        // AuditVars 在上面写卡牌文件时已经把每张卡的源码喂进来了（遗物 / 药水同理）。
        if (varProblems.Count > 0)
        {
            issues.Add(new Generation.ValidationIssue("错误", "生成出来的模型里引用了**没有声明**的动态变量"
                + "（本体的 DynamicVars 按名字取，取不到会在游戏里抛 KeyNotFoundException —— "
                + "表现是牌组界面打不开 / 卡面显示不出来）：" + string.Join("；", varProblems)
                + "。这是生成器的 bug，请把这条信息发给我。"));
        }
        for (int i = 0; i < profile.Relics.Count; i++)
        {
            string relicCls = n.RelicClassName(profile.Relics[i], i);
            string relicSrc = CSharpCodeGen.RelicSource(profile, profile.Relics[i], i);
            ProjectFilesGen.WriteText(Path.Combine(cs, "Relics", relicCls + ".cs"), relicSrc);
            AuditVars(relicCls, relicSrc);
        }
        for (int i = 0; i < profile.Potions.Count; i++)
        {
            string potionCls = n.PotionClassName(profile.Potions[i], i);
            string potionSrc = CSharpCodeGen.PotionSource(profile, profile.Potions[i], i);
            ProjectFilesGen.WriteText(Path.Combine(cs, "Potions", potionCls + ".cs"), potionSrc);
            AuditVars(potionCls, potionSrc);
        }

        // ===== 生成后自检：锻造节点图的标记（V0.2.134）=====
        // 「从工程恢复」唯一的依据就是产物里那行 `// CET:ForgeGraph=<版本>:<Base64>`（见 ForgeGraphGen.MarkerOf）。
        // 它必须**自己读得回来**（版本认识 + Base64 / JSON 完整），否则用户要等到存档丢了才发现没得恢复。
        // 所以这里把刚写下的卡牌 / 遗物 / 药水逐个解开验一遍：解不开就是错误级、当场说清是哪个文件。
        // ⚠ 只有**图非空**的条目才写这一行 —— 没有图的存档这条自检一条都不跑，一个字节都不多。
        foreach (string file in Directory.GetFiles(cs, "*.cs", SearchOption.AllDirectories)
                     .OrderBy(x => x, StringComparer.Ordinal))
        {
            string text = File.ReadAllText(file, Encoding.UTF8);
            if (!text.Contains(ForgeGraphGen.MarkerPrefix, StringComparison.Ordinal)) continue;
            string? problem;
            ForgeGraphGen.ReadMarker(text, out problem);
            if (problem is not null)
                issues.Add(new Generation.ValidationIssue("错误",
                    $"生成出来的 {Path.GetRelativePath(cs, file).Replace('\\', '/')} 里的锻造节点图标记自己读不回来：{problem}"
                    + "（这会让「从工程恢复」拿不回那张图 —— 这是生成器的问题，请把这条信息发给我。）"));
        }

        if (CSharpCodeGen.UsesExtraTurn(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "ExtraTurnPower.cs"), CSharpCodeGen.ExtraTurnPowerSource(profile));

            Log("  已生成「额外获得一回合」用的 ForgeExtraTurnPower");
        }

        // V0.2.291（用户要求）：四个「百分比」状态的类 —— 存档里用到哪个就写哪个（必须无条件写，不能挂在别的 if 里）
        foreach (string pct in PercentPowers.UsedIn(profile))
            ProjectFilesGen.WriteText(Path.Combine(cs, "Powers", PercentPowers.ClassOf(pct, profile) + ".cs"),
                PercentPowers.Source(profile, pct));

        // V0.3.99：「斩杀 → 获得卡牌奖励」用的悬赏状态（状态栏显示「战斗结束后获得卡牌奖励」，
        // 层数 = 还欠几次；战斗结束时挂进结算奖励）。用户要求像本体「猎杀」那样在状态里显示。
        if (CSharpCodeGen.UsesPendingCardReward(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "PendingCardRewardPower.cs"), CSharpCodeGen.PendingCardRewardPowerSource(profile));
            Log("  已生成「战斗结束后获得卡牌奖励」的悬赏状态（斩杀时挂在状态栏，打完在结算奖励里选牌）");
        }

        if (CSharpCodeGen.UsesEnergyDebt(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "EnergyDebtPower.cs"), CSharpCodeGen.EnergyDebtPowerSource(profile));
            Log("  已生成「透支能量」用的负债 Power（下回合少 N 点能量）");
        }

        if (CSharpCodeGen.UsesEnergyNextTurnDebt(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "EnergyNextTurnDebtPower.cs"), CSharpCodeGen.EnergyNextTurnDebtPowerSource(profile));
            Log("  已生成「下回合少 N 点能量」用的负债 Power（「获得能量」填了负数 + 下回合生效）");
        }

        if (CSharpCodeGen.UsesTempUpgrade(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "TempUpgradePower.cs"), CSharpCodeGen.TempUpgradePowerSource(profile));
            Log("  已生成「仅本回合升级」用的临时升级 Power（生成 / 变化出来的卡回合结束降回来）");
        }

        // 「敌人死亡计数」（用户要求：每 N 个敌人死亡触发一次）+「预见次数」（V0.2.225：条件「本回合预见过」）
        // —— 本体历史里都没有这两种记录，用到才生成那个小运行时（只有用到的那部分会写进去）
        if (CSharpCodeGen.UsesCombatCounters(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "CombatCounters.cs"), CSharpCodeGen.CombatCountersSource(profile));
            Log(CSharpCodeGen.UsesEnemyDeathCounter(profile)
                ? "  已生成敌人死亡计数器（本体战斗历史里没有死亡记录，只能自己数）"
                : "  已生成「预见次数」计数器（本体没有预见这个机制，条件「本回合预见过」靠它查）");
        }

        // 「获得的能量（本回合 / 本场战斗）」——本体没有这个读数（只有当前能量），用到才生成那个小运行时 + 补丁
        // V0.2.231「我上传的音频会被下一个自定义音频顶替」：只有勾了才有这个小助手
        //（没勾时播放代码还是原来那几句内联的 AudioStreamPlayer，一个字都不变）
        if (CSharpCodeGen.UsesSfxRegistry(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "ForgeSfx.cs"), CSharpCodeGen.SfxRegistrySource(profile));
            Log("  已生成自定义音频播放器（循环 / 顶替 / 战斗或对局结束时停止）");
        }

        if (CSharpCodeGen.UsesEnergyGainTracker(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "EnergyGainTracker.cs"), CSharpCodeGen.EnergyGainTrackerSource(profile));
            Log("  已生成「获得的能量」记录器 + PlayerCombatState.GainEnergy 补丁（本体没有这个读数）");
        }

        // 「某个状态被移除时」——本体没有全局的「状态被移除」钩子，用到才生成那个补丁 + 转发
        if (CSharpCodeGen.UsesPowerRemovedTrigger(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "PowerRemoval.cs"), CSharpCodeGen.PowerRemovalSource(profile));
            Log("  已生成「某个状态被移除时」的通知补丁（本体没有全局的「状态被移除」钩子）");
        }

        // V0.2.342：状态互相触发成环时，别让打出那张牌的 OnPlay 永远返回（现象 = 牌停在出牌位浮空、回合卡住）。
        // 只在有启用自定义状态时生成一个 12 层深度闸门，业务代码一个字都不动。
        if (RecursionGuardGen.Needed(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, RecursionGuardGen.FileName), RecursionGuardGen.Source(profile));
            Log($"  已生成触发链递归保护：cs/{RecursionGuardGen.FileName}（状态层数变化嵌套超过 {RecursionGuardGen.Limit} 层就跳过这一次）");
        }

        // V0.3.15：变量页定义的变量 → cs/<角色>Vars.cs（没建变量时一个文件都不写）
        bool needVarTriggers = CSharpCodeGen.UsesVarTriggers(profile);
        if (ForgeVarsGen.Needed(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, ForgeVarsGen.ClassName(n) + ".cs"), ForgeVarsGen.Source(profile, n, needVarTriggers));
            ProjectFilesGen.WriteText(Path.Combine(cs, ForgeVarsGen.ClassName(n) + "Reset.cs"), ForgeVarsGen.ResetPatchSource(profile, n));
            if (needVarTriggers)
            {
                ProjectFilesGen.WriteText(Path.Combine(cs, "ForgeVarTriggers.cs"), CSharpCodeGen.ForgeVarTriggersSource(profile));
                Log("  已生成变量触发事件：cs/ForgeVarTriggers.cs（变量写入时通知遗物 / 自定义状态）");
            }
            Log($"  已生成变量容器：cs/{ForgeVarsGen.ClassName(n)}.cs（{profile.Variables.Count(v => v is not null && v.Name.Length > 0)} 个变量）");
        Log($"  已生成变量重置：cs/{ForgeVarsGen.ClassName(n)}Reset.cs（战斗开始 / 战斗结束 / 新开一局）");
        }

        // 「数值公式」的卡面现算变量（用户要求：卡面要看到算出来的数字，不是「M/2」这种公式文本）
        if (CSharpCodeGen.UsesFormulaVars(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "FormulaVars.cs"), CSharpCodeGen.FormulaVarsSource(profile));
            Log("  已生成「数值公式」的动态变量（卡面显示公式算出来的数字）");
        }

        if (CSharpCodeGen.UsesShuffleCondition(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "ShuffleTracker.cs"), CSharpCodeGen.ShuffleTrackerSource(profile));
            Log("  已生成「抽牌堆洗过牌」记录器 + Hook.AfterShuffle 补丁（本体没有这个状态，条件靠它查）");
        }

        if (profile.ExtraResource.Enabled)
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "ExtraResource.cs"), CSharpCodeGen.ExtraResourceSource(profile));
            Log($"  已生成额外资源量（初始 {profile.ExtraResource.Initial}，{(profile.ExtraResource.CarryOver ? "跨战斗继承" : "每场战斗重置")}）");
        }

        // 「在游戏中隐藏那只额外资源量载体遗物」（用户要求）：勾了才生成这个补丁
        if (CSharpCodeGen.UsesHiddenCarrierRelic(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "HideCarrierRelic.cs"), CSharpCodeGen.HideCarrierRelicSource(profile));
            Log("  已生成「隐藏额外资源量载体遗物」的补丁（不进遗物栏，功能照常）");
        }

        // ===== 召唤物（本体的通用宠物 API，不需要 Harmony 补丁）=====
        if (PetGen.IsActive(profile))
        {
            var pets = PetGen.All(profile);
            ProjectFilesGen.WriteText(Path.Combine(cs, "Pet.cs"), PetGen.Source(profile));
            // 名字写进本体的 monsters 表（逐键合并，只加我们自己的键）；多只召唤物都在同一张表里。
            // **中英文两份都要写**（内容相同）：模组本地化只合并「当前语言」的同名表
            //（ModManager.cs:966-979 + LocManager.cs:468），非中文语言下缺 <ENTRY>.name 会让
            // LocTable 抛 LocException、宠物节点初始化中断 —— 英文会话里显示中文名，总比崩好。
            string petMonsters = PetGen.MonstersJson(profile);
            ProjectFilesGen.WriteText(Path.Combine(root, n.ModId, "localization", "zhs", "monsters.json"), petMonsters);
            ProjectFilesGen.WriteText(Path.Combine(root, n.ModId, "localization", "eng", "monsters.json"), petMonsters);
            // 有「伙伴攻击」卡 → 生成「把攻击者换成宠物」的扩展方法（不需要补丁，见 PetGen.AttackExtensionsSource）
            if (PetGen.UsesAttackExtension(profile))
            {
                ProjectFilesGen.WriteText(Path.Combine(cs, "PetAttackExtensions.cs"), PetGen.AttackExtensionsSource());
            }
            // 上传了宠物图 → 拷进工程 + 生成最小场景；没上传就什么都不做（回退本体的 error.png 占位）
            PetGen.GenerateVisuals(profile, root, Log);
            Log($"  已生成召唤物 {pets.Count} 只：" + string.Join("、", pets.Select(d =>
                    $"{d.ClassName}（「{d.DisplayName}」，生命 {d.Hp}，站位 {d.StandDistance}"
                    + (d.Guardian ? "，替主人承伤" : "") + "）"))
                + (pets.Any(d => d.HasImage) ? "，视觉用你上传的图" : "，视觉沿用本体的占位图（可上传自己的 PNG）"));
        }

        if (AncientPatchGen.HasDialogues(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "AncientDialoguePatch.cs"), AncientPatchGen.Source(profile));
            Log($"  已生成先古之民对话补丁（{profile.Ancients.Count(a => a.HasAnyText)} 位先古之民）");
        }

        // 初始卡组里的本体卡（打击 / 防御）跟随本模组的卡框颜色与能量图标
        if (FlavorGen.NeedsVanillaSkin(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "VanillaCardSkin.cs"), FlavorGen.VanillaSkinSource(profile));
            Log("  已生成本体卡外观补丁（初始卡组里的 "
                + string.Join("、", FlavorGen.VanillaSkinCards(profile)) + " 跟随本模组的卡框/能量图标）");
        }

        // 死亡结算文案 + 阵亡后台词
        if (FlavorGen.NeedsDeathFlavor(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "DeathFlavor.cs"), FlavorGen.DeathFlavorSource(profile));
            var bits = new List<string>();
            if (!string.IsNullOrWhiteSpace(profile.DeathText)) bits.Add("死亡结算文案");
            if (!string.IsNullOrWhiteSpace(profile.DeadBanterText)) bits.Add("阵亡后台词气泡");
            Log("  已生成死亡文本补丁（" + string.Join(" + ", bits) + "）");
        }

        // 多人联机宝箱房：自定义「拿取」手势 / 自定义催促文本（两项都是可选的，只在填了的时候生成）
        if (TreasureGestureGen.HasAny(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "TreasureGesture.cs"), TreasureGestureGen.Source(profile));
            var gestureBits = new List<string>();
            if (TreasureGestureGen.NeedsGrab(profile)) gestureBits.Add("自定义「拿取」手势");
            if (TreasureGestureGen.NeedsFightText(profile))
                gestureBits.Add($"自定义催促文本「{(profile.Art.TreasureFightText ?? "").Trim()}」");
            Log("  已生成联机宝箱房补丁（" + string.Join(" + ", gestureBits)
                + "，只在我方角色的这一局里生效，本体的本地化键不动）");
        }

        if (AncientPatchGen.HasRelicReplacements(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "AncientRelicReplace.cs"), AncientPatchGen.RelicReplacementSource(profile));
            var withReplace = profile.Ancients.Where(a => a.HasAnyRelicReplacement).ToList();
            Log($"  已生成先古之民遗物选项替换补丁（{withReplace.Count} 位先古之民："
                + string.Join("、", withReplace.Select(a => a.AncientId)) + "）");
        }

        // V0.3.266：增加能量上限（本场 / 本局跨战斗）的账本 + Hook.ModifyMaxEnergy 后缀补丁
        if (MaxEnergyGen.Needed(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, MaxEnergyGen.FileName + ".cs"), MaxEnergyGen.Source(profile));
            Log("  已生成「增加能量上限」账本与 ModifyMaxEnergy 补丁"
                + (MaxEnergyGen.NeedsGlobal(profile) ? "（含本局跨战斗的全局账本）" : ""));
        }

        // 额外资源量：外观补丁（配了名字 / 图标才需要）——上限那套单独判，见下面
        // ⚠ V0.2.176：`HasExtraResourceUi` 的前置条件里有 `ExtraResource.Enabled` —— 而
        // 「增加额外资源量上限值」在节点图上用到时也会引用 `SevenForgeStarCapPower`，
        // 那个类要在**这里**生成，否则 CS0246（真编译实测抓到）。
        bool starCap = CSharpCodeGen.NeedsStarCap(profile);
        if (CSharpCodeGen.HasExtraResourceUi(profile) || starCap
            || CSharpCodeGen.UsesRaiseResourceCap(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "ExtraResourceUi.cs"), CSharpCodeGen.ExtraResourceUiSource(profile));
            if (CSharpCodeGen.HasExtraResourceUi(profile))
                Log($"  已生成额外资源量外观补丁（名字「{LocalizationGen.ResourceName(profile)}」"
                    + (ArtGenerator.ExtraResourceIconResPath(profile) is null ? "，图标沿用本体" : "，图标用你上传的图") + "）");
            else
                Log("  已生成额外资源量配置（没填名字 / 没传图标，只用于「数量上限」）");
        }

        // 数量上限：夹数量的 Harmony 前缀 + 承载「上限加成」的隐藏状态
        // ⚠ V0.2.176：**「增加额外资源量上限值」用到时这个类必须存在**（节点图上也能用这一条）——
        // 所以这里单独再判一次，不看 `ExtraResource.Enabled`：
        // 那种配置下上限机制本身没开，但效果代码会 `PowerCmd.Apply<XxxForgeStarCapPower>` → 不生成就 CS0246。
        bool needStarCapPower = starCap || CSharpCodeGen.UsesRaiseResourceCap(profile);
        if (needStarCapPower)
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "Powers", CSharpCodeGen.StarCapPowerClass(profile) + ".cs"),
                CSharpCodeGen.StarCapPowerSource(profile));
        }
        if (starCap)
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "StarCapPatch.cs"), CSharpCodeGen.StarCapPatchSource(profile));
            int cap = Math.Max(0, profile.ExtraResource.Max);
            Log(cap > 0
                ? $"  已生成额外资源量数量上限（上限 {cap}；「增加额外资源量上限值」那个效果可以把上限再抬高）"
                : "  已生成额外资源量数量上限机制（基础上限 = 不限，只靠「增加额外资源量上限值」那个效果抬）");
        }

        var delayed = CSharpCodeGen.CollectDelayedEffects(profile).ToList();
        if (delayed.Count > 0)
            ProjectFilesGen.WriteText(Path.Combine(cs, "DelayedPowers.cs"), CSharpCodeGen.DelayedPowersSource(profile));
        if (CSharpCodeGen.UsesNextTurnBlock(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "BlockNextTurnPowers.cs"), CSharpCodeGen.NextTurnBlockPowerSource(profile));
            Log("  已生成下回合格挡的延迟 Power：cs/BlockNextTurnPowers.cs（用 ValueProp.Move + 原卡牌，吃敏捷 / 虚弱 / 臂甲）");
        }

        // 临时增益（本回合 +X，回合结束撤掉）：每个状态一个临时 Power 类
        var tempPowers = CSharpCodeGen.CollectTempPowerEffects(profile).ToList();
        if (tempPowers.Count > 0)
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "TempPowers.cs"), CSharpCodeGen.TempPowersSource(profile));
            Log($"  已生成临时增益用的 Power {tempPowers.Count} 个（本回合 +X，回合结束撤掉）："
                + string.Join("、", tempPowers.Select(e => EffectCatalog.PowerName(e.PowerId))));
        }

        // V0.2.249（用户要求「减少指定卡牌类别的费用（类似腐化，刺破帷幕），加在效果种类里」）：
        // 一条带载荷的内部状态，覆写本体的 TryModifyEnergyCostInCombatLate
        if (CSharpCodeGen.NeedsCostDownPower(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "CostDownPower.cs"), CSharpCodeGen.CostDownPowerSource(profile));
            Log("  已生成「减少卡牌费用」用的状态（腐化 / 刺破帷幕同一个钩子：TryModifyEnergyCostInCombatLate）");
        }

        // 「抽到就减费」：在 N 回合内，每次抽到的牌本场战斗的费用 -1（我们自己生成的 Power）
        if (CSharpCodeGen.NeedsDrawCostPower(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "DrawCostPower.cs"), CSharpCodeGen.DrawCostPowerSource(profile));
            Log("  已生成「抽到就减费」用的 Power（每次抽到的牌费用 -1，层数 = 持续回合数）");
        }

        // 「禁止目标回复生命」：自造状态 + 一条把 CreatureCmd.Heal 治疗量清零的 Harmony 前缀
        if (CSharpCodeGen.NeedsNoHealPower(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "NoHealPower.cs"), CSharpCodeGen.NoHealPowerSource(profile));
            Log("  已生成「禁止目标回复生命」用的状态 + 治疗量清零补丁");
        }

        // 强化指定卡牌（像本体「精准」对「小刀」）：每个「目标卡 + 伤害/格挡」一个 Power 类
        var boosts = CSharpCodeGen.CollectBoostEffects(profile).ToList();
        if (boosts.Count > 0)
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "BoostPowers.cs"), CSharpCodeGen.BoostPowersSource(profile));
            Log($"  已生成「强化指定卡牌」用的 Power {boosts.Count} 个（像本体「精准」：只给指定的那张卡加伤害 / 格挡）："
                + string.Join("、", boosts.Select(e => (e.SpawnCardId ?? "?") + (e.BoostStat == "Block" ? "（格挡）" : "（伤害）"))));
        }

        // 「给予卡牌关键词」：临时关键词用的 Power + 「给自定义关键词」的注册表与两个补丁
        if (CSharpCodeGen.UsesTempKeywordPower(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "TempKeywordPower.cs"), CSharpCodeGen.TempKeywordPowerSource(profile));
            Log("  已生成「临时关键词」用的 Power（回合结束时把临时给出的关键词摘掉）");
        }
        if (CSharpCodeGen.UsesGivenCustomKeyword(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "GivenKeywords.cs"), CSharpCodeGen.GivenKeywordPatchSource(profile));
            Log("  已生成「给予自定义关键词」的运行时支持（注册表 + 卡面文字 / 悬停说明两个补丁）");
        }

        // 「回合结束时自动打出」：挂一个记住那几张牌的内置 Power，回合结束时逐张 AutoPlay
        if (CSharpCodeGen.UsesTurnEndPlay(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "TurnEndPlayPower.cs"), CSharpCodeGen.TurnEndPlayPowerSource(profile));
            Log("  已生成「回合结束时自动打出」用的 Power（BeforeSideTurnEnd 里逐张 AutoPlay，然后自毁）");
        }

        // 本体「缓慢」数值助手：只有配了「直接把缓慢设成 N%」才生成
        if (CSharpCodeGen.NeedsSlowPowerHelper(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "SlowPowerHelper.cs"), CSharpCodeGen.SlowPowerHelperSource(profile));
            int nSlow = CSharpCodeGen.SlowPercentEffects(profile).Count();
            Log($"  已生成「缓慢」数值助手（{nSlow} 条效果直接设百分比：本体「缓慢」显示/生效的是每打出一张牌 +10%，跟层数无关）");
        }

        // 「生成调试日志」（V0.2.142，默认关）不需要任何额外文件：生成端只是**往前后另加几行**
        // `Godot.GD.Print(...) // CET:DebugLog`（原本那几条语句一个字符都不改）。
        // 关着时一行都不写 —— 生成文本与加这个开关之前逐字节一致（红线①）。

        // 自定义状态（能力牌用）：每个状态一个 PowerModel 子类
        int powerCount = 0;
        for (int i = 0; i < profile.CustomPowers.Count; i++)
        {
            var cp = profile.CustomPowers[i];
            if (!CustomPowerGen.IsActive(cp)) continue;
            string cls = CustomPowerGen.ClassNameOf(profile, cp, i);
            ProjectFilesGen.WriteText(Path.Combine(cs, "Powers", cls + ".cs"), CustomPowerGen.Source(profile, cp, i));
            powerCount++;
        }
        if (powerCount > 0)
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, PowerHoverPatchGen.FileName + ".cs"), PowerHoverPatchGen.Source(n.Namespace));
            Log("  已生成自定义状态 tooltip 补丁（按当前层数重建描述）");
            Log($"  已生成自定义状态（能力）{powerCount} 个："
                + string.Join("、", CustomPowerGen.Active(profile).Select((cp, k) => cp.Name)));
        }

        if (VanillaPowerGen.NeedsCosmeticPatch(profile))
        {
            ProjectFilesGen.WriteText(Path.Combine(cs, "VanillaPowerOverride.cs"), VanillaPowerGen.Source(profile));
            int nVanilla = VanillaPowerGen.Active(profile).Count;
            Log($"  已生成状态外观补丁（本体状态改写 {nVanilla} 个"
                + (powerCount > 0 ? $" + 自定义状态 {powerCount} 个" : "") + "）");
        }

        Log($"  C# 源码：角色 1 + 池 3 + 卡牌 {profile.Cards.Count(c => !c.IsVanillaCard)}"
            + (profile.Cards.Any(c => c.IsVanillaCard) ? $"（另有本体卡引用 {profile.Cards.Count(c => c.IsVanillaCard)} 条，不生成类）" : "")
            + (profile.Curses.Count > 0 ? $" + 诅咒 {profile.Curses.Count}" : "")
            + (profile.AncientCards.Count > 0 ? $" + 先古卡 {profile.AncientCards.Count}" : "")
            + $" + 遗物 {profile.Relics.Count} + 药水 {profile.Potions.Count} + 自定义状态 {powerCount}"
            + $" + 延迟 Power {delayed.Count} + 临时 Power {tempPowers.Count}");

        string locRoot = Path.Combine(root, n.ModId, "localization", "zhs");
        // 本体状态改名：本体卡牌/遗物/药水描述里写的旧名字一起换掉（用户要求：卡面描述也得跟着改）
        var vanillaText = VanillaPowerGen.VanillaTextReplacements(profile).ToList();
        if (vanillaText.Count > 0)
            Log($"  本体状态改名：顺带覆盖了 {vanillaText.Count} 条本体本地化条目"
                + $"（卡牌 {vanillaText.Count(t => t.Table == "cards")} / 遗物 {vanillaText.Count(t => t.Table == "relics")} / 药水 {vanillaText.Count(t => t.Table == "potions")}）");
        // 本体关键词改名：同样要把本体卡面描述里写着的旧关键词名（比如「消耗」两个字）换掉
        var keywordText = VanillaKeywordGen.KeywordTextReplacements(profile).ToList();
        if (keywordText.Count > 0)
        {
            vanillaText.AddRange(keywordText);
            Log($"  本体关键词改名：顺带覆盖了 {keywordText.Count} 条本体本地化条目"
                + $"（卡牌 {keywordText.Count(t => t.Table == "cards")} / 遗物 {keywordText.Count(t => t.Table == "relics")} / 药水 {keywordText.Count(t => t.Table == "potions")}）");
        }

        ProjectFilesGen.WriteText(Path.Combine(locRoot, "characters.json"), LocalizationGen.CharactersJson(profile));
        ProjectFilesGen.WriteText(Path.Combine(locRoot, "cards.json"),
            LocalizationGen.MergeVanillaText(LocalizationGen.CardsJson(profile), vanillaText, "cards"));
        ProjectFilesGen.WriteText(Path.Combine(locRoot, "relics.json"),
            LocalizationGen.MergeVanillaText(LocalizationGen.RelicsJson(profile), vanillaText, "relics"));
        ProjectFilesGen.WriteText(Path.Combine(locRoot, "potions.json"),
            LocalizationGen.MergeVanillaText(LocalizationGen.PotionsJson(profile), vanillaText, "potions"));
        ProjectFilesGen.WriteText(Path.Combine(locRoot, "ancients.json"), LocalizationGen.AncientsJson(profile));
        // 注意「透支能量 / 额外获得一回合」也要算进来：它们各自的 Power 会挂在状态栏上，
        // 不写 powers.json 的话游戏只能把原始键名印出来（用户实测报过「打出透支后状态描述不正常」）。
        bool needPowersLoc = delayed.Count > 0 || VanillaPowerGen.LocEntries(profile).Any() || powerCount > 0
            || tempPowers.Count > 0 || CSharpCodeGen.UsesEnergyDebt(profile) || CSharpCodeGen.UsesExtraTurn(profile);
        if (needPowersLoc)
            ProjectFilesGen.WriteText(Path.Combine(locRoot, "powers.json"), LocalizationGen.PowersJson(profile));
        // 额外资源量的名字 / 悬停提示：写进**我们自己的键**（`<角色>_EXTRA_RESOURCE.title/.description`），
        // 由生成的计数器补丁在「这个计数器归我方角色」时换上去（见 ExtraResourceUi.ApplyHoverTip）。
        // ⚠ 以前这里写的是本体的 STAR_COUNT.title / .description —— 那两个键是全局的，多个角色模组共存时
        //   互相覆盖（联机时两个人看到的资源名可能不一样，见 LocalizationGen.StaticHoverTipsJson 的说明）。
        string hoverTips = LocalizationGen.StaticHoverTipsJson(profile);
        if (hoverTips.Contains("_EXTRA_RESOURCE", StringComparison.Ordinal))
            ProjectFilesGen.WriteText(Path.Combine(locRoot, "static_hover_tips.json"), hoverTips);
        // 「资源不够、这张牌打不出去」那句系统提示：本体键里写死了「辉星」，我们写自己的键 +
        // 生成一个只在玩我方角色时替换它的补丁（见 CSharpCodeGen 的 ForgeNotEnoughMessage）。
        if (profile.ExtraResource.Enabled)
            ProjectFilesGen.WriteText(Path.Combine(locRoot, "combat_messages.json"),
                LocalizationGen.CombatMessagesJson(profile));
        // 自定义关键词 / 本体关键词改名 / 内置的「临时保留·临时奇巧」：都写进本体的 card_keywords 表（逐键合并）。
        // 有其中任何一样就必须写这个文件 —— 不生成的话，改的名字 / 卡面那行字在游戏里根本不生效。
        bool needKeywordsLoc = VanillaKeywordGen.HasAny(profile);
        if (needKeywordsLoc)
            ProjectFilesGen.WriteText(Path.Combine(locRoot, "card_keywords.json"), LocalizationGen.KeywordsJson(profile));
        // V0.3.179：关键词的「隐藏卡面文字」开关不属于本地化文案（卡面那行字被去掉了，工程里看不出来），
        // 单独写一份元数据给「从工程恢复存档」用 —— 没有隐藏关键词时不生成这个文件。
        {
            string kwMeta = KeywordGen.HiddenMetaSource(profile);
            if (kwMeta.Length > 0)
                ProjectFilesGen.WriteText(Path.Combine(cs, "KeywordMeta.cs"), kwMeta);
        }
        Log("  本地化：characters / cards / relics / potions / ancients"
            + (needPowersLoc ? " / powers" : "")
            + (needKeywordsLoc ? " / card_keywords（自定义关键词 / 本体关键词改名 / 临时保留·临时奇巧）" : "")
            + (PetGen.IsActive(profile) ? " / monsters（召唤物的名字）" : ""));

        ArtGenerator.Generate(profile, root, Log);

        // 逐帧动画的帧资源：放在美术生成之后（它要读「美术资源」页那张战斗立绘的高度来算自动缩放）。
        if (animPlan is not null)
        {
            var afterAnim = AnimFramesGen.Generate(profile, root, Log, animPlan);
            foreach (string note in afterAnim.Notes) Log("  " + note);
            Log($"  逐帧动画：{afterAnim.Anims.Count} 个动作 / {afterAnim.Anims.Sum(x => x.FrameCount)} 帧"
                + $"，裁剪框 {afterAnim.CropX0},{afterAnim.CropY0}~{afterAnim.CropX1},{afterAnim.CropY1}"
                + $"，缩放 {afterAnim.Scale:0.###}、Y 偏移 {afterAnim.YOffset:0.###}");
        }
        // 图集精灵补丁必须在美术生成**之后**写：它要按刚写出来的药水图标实际尺寸算区域。
        // 为什么改成这样：以前每个模组都往工程里塞一份完整的 ui_atlas.tpsheet（本体 102 条 + 自己那条），
        // 而模组的 pck 同路径只有一个能生效（后挂载的盖掉前面的）—— 同时装两个自建角色时，
        // 另一个角色的能量图标就变成 "Missing sprite 'card/energy_xxx' in ui_atlas"，游戏里图标直接消失
        //（ui_atlas 在图集加载器里没有回退路径）。现在改成运行时把「我们自己的精灵」直接供给 AtlasManager，
        // 纹理文件名每个模组唯一，永远不会互相覆盖。
        ProjectFilesGen.WriteText(Path.Combine(cs, "AtlasSpritePatch.cs"), ArtGenerator.AtlasSpritePatchSource(profile, root));
        Log($"  已生成图集精灵补丁：能量图标 + 药水图标由本模组自己的图供给（{ArtGenerator.AtlasSpriteEntries(profile, root).Count} 条，不再改本体的图集精灵表）");
        ProjectFilesGen.CopyLocalDependencies(profile, root, Log);
        // V0.2.315：插件自带的文件也进工程（CsFiles → cs/Plugins/<插件 id>/ 一起编译；
        // AssetFiles → plugin_assets/<插件 id>/），于是它们和 mod 一起打包（需求③）。没插件时一行不写。
        int pluginFiles = Plugins.PluginGen.CopyInto(root, profile);
        if (pluginFiles > 0)
            Log($"  插件自带文件：{pluginFiles} 个已拷进工程（cs/Plugins/<插件 id>/ 与 plugin_assets/<插件 id>/）");
        // V0.2.319：插件「自定义页」里填的值按模板渲染成文件写进工程（随 mod 一起编译 / 打包）
        int pluginPages = Plugins.PluginGen.WritePages(root);
        // V0.3.78：自定义页产出的 .cs 里也可能调用旧插件 API（`CardSelectCmd.PushSelector` /
        // `Rng.Shuffle` 这类本体 v0.113 挪走的静态方法）。`CopyInto` 里的兼容层只处理了它拷进来的
        // 那些文件，**自定义页写出来的文件是在它之后才写的**，于是漏改 → 编译期
        // `CS0117 "CardSelectCmd" 未包含 "PushSelector" 的定义`
        //（用户实测报过：`cs\Plugins\takeover\TakeoverPower.cs(142,35)`，那份文件正是自定义页产出的）。
        // 这里对写完的工程再扫一遍（Rewrite 是幂等的，重复跑不会改坏）。
        if (pluginPages > 0) PluginCompatGen.Apply(root);
        // 插件自定义页产出的 .cs 也是插件代码：同样包进唯一命名空间（CopyInto 已处理自带 .cs）
        if (pluginPages > 0) PluginCompatGen.WrapPluginNamespaces(root);
        if (pluginPages > 0)
            Log($"  插件自定义页：{pluginPages} 个文件已按页面里填的值生成进工程");
        // V0.3.293（用户报 naiyi_story 构建缺 STS2RitsuLib）：插件生成的 C# 可能引用 RitsuLib。
        // 若检测到 STS2RitsuLib，就从本机已安装的 RitsuLib 包取编译引用并写前置；
        // 找不到时生成阶段直接报清楚，而不是让用户对着一堆 CS0246 猜。
        if (!RitsuLibSupport.TryEnsure(profile, root, Log, out string? ritsuError) && ritsuError is not null)
            issues.Add(new("错误", ritsuError));
        // V0.3.281：这次生成的插件集与文件清单落成工程快照（.forge/plugin_snapshot.json，PCK exclude）。
        // 下次生成先按它清理旧产物；打开存档 / 选择变化时可以对比它是不是过期。
        Plugins.PluginSnapshotStore.Write(root, profile);
        Log("  插件快照已写入：" + Plugins.PluginSnapshotStore.RelativePath
            + "（" + Plugins.PluginRegistry.ActivePlugins.Count() + " 个启用插件）");
        ProjectFilesGen.WriteText(Path.Combine(root, "README.md"), Readme(profile, n));

        Log("生成完成 ✅");
        // 生成后自检如果发现了错误（例如卡池引用了没生成的卡类），就不能装作成功 ——
        // 让界面弹框说明原因，而不是等 dotnet 抛一句看不懂的 CS0246。
        bool okAfterGen = !issues.Any(i => i.IsError);
        if (!okAfterGen)
        {
            Log("生成后自检没通过，已按失败处理：");
            foreach (var i in issues.Where(i => i.IsError)) Log("  " + i);
        }
        return new GenerationResult(okAfterGen, root, issues, lines);
    }

    /// <summary>
    /// 这个配置会生成到哪个工程目录。
    /// 目录名用**存档文件名**（不是 ModId）：两个存档即使 ModId 相同也是各自的目录，
    /// 不会互相覆盖生成文件（用户报过「存档之间互相影响 / 改了存档名就构建失败」）。
    /// 注意：**别再自己拼 `OutputDir\ModId`** —— 存档名和 ModId 不一样时那是个不存在的目录
    /// （踩过：`dotnet build` 报 MSB1009 项目文件不存在 → 界面显示「构建失败」）。
    /// </summary>
    public static string ProjectRootOf(CharacterProfile profile)
    {
        var n = Naming.From(profile);
        string outputDir = string.IsNullOrWhiteSpace(profile.Paths.OutputDir)
            ? Path.Combine(AppContext.BaseDirectory, "自定义角色")
            : profile.Paths.OutputDir;
        return Path.Combine(outputDir, SafeFolderName(profile.SaveName) ?? n.ModId);
    }

    /// <summary>存档名 → 安全的目录名（去掉路径非法字符；空/非法就返回 null 让调用方退回 ModId）。</summary>
    private static string? SafeFolderName(string? saveName)
    {
        string s = (saveName ?? "").Trim();
        if (s.Length == 0) return null;
        foreach (char bad in Path.GetInvalidFileNameChars()) s = s.Replace(bad, '_');
        s = s.Trim().TrimEnd('.');
        return s.Length == 0 ? null : s;
    }

    /// <summary>
    /// V0.3.10：清掉上一次生成的工程，但**保留 `plugin_assets/`**。
    /// V0.3.281 起紧随其后的 PluginSnapshotStore.CleanupAfterClear 会按可信快照逐个清理
    /// **生成器自己写入**的旧插件文件（含 plugin_assets/&lt;id&gt;/ 下的自有副本）；
    /// V0.3.292 起不再按插件 id 整棵删除目录，编辑器扩展并入同一 plugin_assets/&lt;id&gt;/ 的文件保留。
    ///
    /// <para>插件的图片 / 资产（敌人生成器这类）是插件自己的数据，不该被「清理旧工程」删掉 ——
    /// 插件作者实测「点击构建后，工程里放图片的文件夹直接消失」。约定：原图放
    /// <c>plugins/&lt;插件id&gt;/assets/</c>（永久），工程里的 <c>plugin_assets/&lt;插件id&gt;/</c>
    /// 是每次生成重新拷出来的副本；清工程时保留它，避免「清一次就永久丢图」。</para>
    /// </summary>
    public static void ClearGeneratedProjectKeepingPluginAssets(string root)
    {
        if (!Directory.Exists(root)) return;
        foreach (string child in Directory.GetFileSystemEntries(root))
        {
            if (string.Equals(Path.GetFileName(child), "plugin_assets", StringComparison.OrdinalIgnoreCase)) continue;
            if (Directory.Exists(child)) FsSafe.DeleteTree(child);
            else FsSafe.DeleteFile(child);
        }
    }

    /// <summary>这个目录看着像「本工具生成过的工程」吗？（清理旧工程前的安全阀，别把随便一个目录删了）</summary>
    private static bool LooksLikeGeneratedProject(string dir)
    {
        try
        {
            return File.Exists(Path.Combine(dir, "project.godot"))
                   || File.Exists(Path.Combine(dir, "mod_manifest.json"))
                   || Directory.Exists(Path.Combine(dir, "cs"));
        }
        catch { return false; }
    }
    /// <summary>README / 日志里那句「初始卡组」的说明（本体卡引用按「打击 ×5」这种写法列出来）。</summary>
    public static string InitialDeckSummary(CharacterProfile p)
    {
        var parts = new List<string>();
        foreach (var c in p.Cards.Where(c => c.IsVanillaCard))
            parts.Add($"{c.Name}（本体 {c.ClassName}）×{Math.Max(1, c.StartingCopies)}");
        var own = p.Cards.Where(c => !c.IsVanillaCard && c.InStartingDeck)
            .Select(c => $"{c.Name}×{Math.Max(1, c.StartingCopies)}").ToList();
        if (own.Count > 0) parts.Add("自定义初始牌：" + string.Join("、", own));
        return parts.Count == 0 ? "（只有后面重新抽到/获得的牌，开局是空的）" : string.Join(" + ", parts);
    }

    /// <summary>
    /// 角色 README 摘要里的「· 能量 N」（V0.2.172）。
    ///
    /// <para><b>为什么只在不是 3 的时候印</b>：3 是本体 <c>CharacterModel.MaxEnergy</c> 的默认值，
    /// 等于 3 时生成的角色类里**一个 MaxEnergy override 都不写**（硬红线：默认配置的生成结果必须和
    /// 老基线逐字一致）。README 跟着同一口径 —— 默认角色那份 README 也和基线逐字一致。</para>
    /// </summary>
    private static string EnergySummary(CharacterProfile p) => p.MaxEnergy == 3 ? "" : $" · 能量 {p.MaxEnergy}";

    private static string Readme(CharacterProfile p, Naming n) => $"""
# {n.ModId} —— 自定义角色「{p.DisplayName}」

> 由 **Sts2CharForge** 生成。改配置后重新生成会覆盖 `cs/` 与本地化文件，手改请另存。

## 角色
- 类名 / 模型 ID：`{n.CharClass}` / `{n.CharEntry}`
- 生命 {p.StartingHp} · 金币 {p.StartingGold}{EnergySummary(p)} · 性别 {p.Gender}
- 初始卡组：{InitialDeckSummary(p)}
- 初始遗物：{(p.Relics.Any(r => r.IsStartingRelic) ? "自定义遗物" : (p.ExtraResource.Enabled ? "隐藏的资源量遗物（额外资源量用）" : "无（开局不带遗物）"))}

## 自定义内容
| 类型 | 数量 |
|---|---|
| 卡牌 | {p.Cards.Count(c => !c.IsVanillaCard)} |
| 诅咒 | {p.Curses.Count} |
| 先古卡 | {p.AncientCards.Count} |
| 遗物 | {p.Relics.Count} |
| 药水 | {p.Potions.Count} |

## 构建 / 安装
```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
powershell -ExecutionPolicy Bypass -File build.ps1 -Install "{p.Paths.InstallDir}"
```

## 内置的本体兼容补丁（别删）
1. 文本资源不转二进制（`project.godot` 的 `[editor]` 段）——否则导出时场景丢引用变空壳；
2. 精英 / Boss 结算保护 —— 本体按 6 个官方角色硬编码判断，自定义角色会抛异常导致不结算；
3. 建筑师通关对话注入 —— 缺了会通关结算空引用；
4. 音效 / 成就重定向到铁甲战士；
5. 能量图标 tpsheet 补丁 —— 让自己命名的 `card/energy_{n.EnergyColor}` 能被图集找到。

## 美术资源路径（未上传时用铁甲战士占位）
- 战斗立绘：`scenes/creature_visuals/{n.CharSlug}.tscn`（Spine 骨骼动画，当前引用铁甲战士的骨骼）
- 头像：`images/ui/top_panel/character_icon_{n.CharSlug}.png`
- 选人立绘：`images/packed/character_select/char_select_{n.CharSlug}.png`
- 能量图标：`images/atlases/ui_atlas.sprites/card/energy_{n.EnergyColor}.tres` + tpsheet 条目
- 卡面：`images/packed/card_portraits/{n.PoolTitle}/<卡牌ID小写>.png`（普通卡 / 诅咒建议 1000×760 横图；
  **先古卡建议 606×852 竖图** —— 本体先古卡的卡面框是竖的，素材也都是 606×852）
- ⚠ **无色卡**的卡面在 `images/packed/card_portraits/colorless/<卡牌ID小写>.png`：
  它的模型登记进的是**本体的无色卡池**（`ColorlessCardPool.Title = "colorless"`），
  而本体就是按「卡所在池的 Title」去找卡面的（`CardModel.PortraitPngPath`）

## 构建环境
- 解包工程：`{p.Paths.VanillaProject}`
- 游戏 data：`{p.Paths.GameDataDir}`
- Godot：`{p.Paths.GodotExe}`
""";
}

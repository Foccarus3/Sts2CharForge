using System.IO.Compression;
using System.Text.Json.Nodes;
using Sts2CharForge.Core.Effects;
using Sts2CharForge.Core.Profile;

namespace Sts2CharForge.Core.Generation;

/// <summary>美术资源：没上传的槽位默认生成中性占位图（不含本体美术），也可选用铁甲战士素材占位；用户上传的图片覆盖对应槽位。</summary>
public static class ArtGenerator
{
    /// <summary>各槽位的建议尺寸（取自本体原图，用户没提供占位图时按这个尺寸生成中性图）。</summary>
    public static readonly (string Slot, string Suggest, int W, int H)[] SlotSpecs =
    [
        ("顶部头像",        "PNG-32 RGBA，88×88（方图，建议 176×176 或 512×512 等比）", 88, 88),
        ("头像描边",        "PNG-32 RGBA，与头像同尺寸 88×88",                          88, 88),
        ("选人界面立绘",    "PNG-32 RGBA，132×195（竖版 ≈0.677:1，建议 396×585 等比）", 132, 195),
        ("选人立绘（未解锁）", "PNG-32 RGBA，与选人立绘同尺寸 132×195（一般是剪影）",      132, 195),
        ("地图标记",        "PNG-32 RGBA，49×64（建议 98×128 等比）",                   49, 64),
        ("能量图标",        "PNG-32 RGBA，74×74（会写进 ui_atlas.tpsheet，方形）",        74, 74),
        ("选人过场贴图",    "PNG 灰度/RGBA，2560×1200（白=显示、黑=透明）",             2560, 1200),
        ("卡面（每张卡）",  "PNG，1000×760（宽屏横版，本体铁甲卡面就是 24bit 无 alpha）", 1000, 760),
        ("遗物图标（每个）", "PNG-32 RGBA，256×256（方图）",                            256, 256),
        ("多人手势（选择 / 剪刀 / 石头 / 布）", "PNG-32 RGBA，422×1200（本体就是四张 422×1200 的竖图，手从画面下沿伸进来）", 422, 1200),
        ("多人手势（拿取）",       "PNG-32 RGBA，422×1200（本体没有这张：它是「布→石头」两步糊出来的，我们单独给它一张）", 422, 1200),
    ];

    private static IEnumerable<(string Src, string Dst, Func<ArtSpec, string?>? Upload)> AssetMap()
    {
        // 说明：战斗立绘 / 商店立绘 / 篝火立绘 / 选人背景这 4 个场景原本是 Spine 骨骼动画，
        // 现已改为「静态图场景」（见 WriteStaticCharacterScenes），不再从这里复制。
        yield return ("scenes/ui/character_icons/ironclad_icon.tscn", "scenes/ui/character_icons/{slug}_icon.tscn", null);
        yield return ("scenes/combat/energy_counters/ironclad_energy_counter.tscn", "scenes/combat/energy_counters/{slug}_energy_counter.tscn", null);
        yield return ("scenes/vfx/card_trail_ironclad.tscn", "scenes/vfx/card_trail_{slug}.tscn", null);

        yield return ("images/ui/top_panel/character_icon_ironclad.png", "images/ui/top_panel/character_icon_{slug}.png", a => a.Icon);
        yield return ("images/ui/top_panel/character_icon_ironclad_outline.png", "images/ui/top_panel/character_icon_{slug}_outline.png", a => a.IconOutline);
        yield return ("images/packed/character_select/char_select_ironclad.png", "images/packed/character_select/char_select_{slug}.png", a => a.SelectIcon);
        yield return ("images/packed/character_select/char_select_ironclad_locked.png", "images/packed/character_select/char_select_{slug}_locked.png", a => a.SelectIconLocked);
        yield return ("images/packed/map/icons/map_marker_ironclad.png", "images/packed/map/icons/map_marker_{slug}.png", a => a.MapMarker);
        // 多人联机宝箱房的四只手（本体 CharacterModel 的 ArmPointingTexture / ArmRock / ArmPaper / ArmScissors）。
        // ⚠ 这四张是**功能必需**的资源：本体按固定路径读，缺文件那只手就没了（联机时对面也在等）。
        //   所以它们和其它槽位一样有「占位」，但占位是否借用本体铁甲战士的手，仍然听 UseVanillaPlaceholders
        //   那个勾（不勾 = 中性色块，联机能玩但很怪）—— 这也是「美术资源」页上必须写清楚的一句话，
        //   校验器里另有一条提示（见 ProfileValidator 的宝箱房手势检查）。
        yield return ("images/ui/hands/multiplayer_hand_ironclad_point.png", "images/ui/hands/multiplayer_hand_{slug}_point.png", a => a.GesturePoint);
        yield return ("images/ui/hands/multiplayer_hand_ironclad_rock.png", "images/ui/hands/multiplayer_hand_{slug}_rock.png", a => a.GestureRock);
        yield return ("images/ui/hands/multiplayer_hand_ironclad_paper.png", "images/ui/hands/multiplayer_hand_{slug}_paper.png", a => a.GesturePaper);
        yield return ("images/ui/hands/multiplayer_hand_ironclad_scissors.png", "images/ui/hands/multiplayer_hand_{slug}_scissors.png", a => a.GestureScissors);
        yield return ("images/ui/transitions/ironclad_transition.png", "images/ui/transitions/{slug}_transition.png", a => a.Transition);
    }

    public static void Generate(CharacterProfile p, string projectRoot, Action<string>? log = null)
    {
        var n = Naming.From(p);
        int copied = 0, uploaded = 0, missing = 0, neutral = 0;

        // ===== V0.2.155：用户上传的音频 → 工程里的 audio/ =====
        // 「播放音频文件（我上传的）」那个效果种类靠这里把文件搬进工程：
        //   ① 效果里存的是 AudioAssetSpec.Key（= 显示名去非法字符 + 原扩展名）；
        //   ② 导出预设是 export_filter="all_resources"，所以 audio/ 下的东西会一起打进 PCK；
        //   ③ 运行时由生成的代码 GD.Load<AudioStream>("res://audio/<Key>") 播（不走 FMOD）。
        foreach (AudioAssetSpec asset in p.AudioAssets.Where(a => a is not null))
        {
            string key = asset.Key;
            if (string.IsNullOrWhiteSpace(asset.File) || !File.Exists(asset.File))
            {
                log?.Invoke("  [警告] 上传的音频文件不存在，已跳过：" + (string.IsNullOrWhiteSpace(asset.File) ? asset.Name : asset.File));
                continue;
            }
            if (!AudioAssetSpec.IsSupportedAudio(asset.File))
                log?.Invoke($"  [警告] 音频「{asset.Name}」的扩展名 Godot 不认（{Path.GetExtension(asset.File)}）——"
                    + "只支持 .ogg / .mp3 / .wav，这一条可能加载不出来。");
            string audioDst = Path.Combine(projectRoot, "audio", key);
            Directory.CreateDirectory(Path.GetDirectoryName(audioDst)!);
            FsSafe.Copy(asset.File, audioDst, overwrite: true);
            ++uploaded;
            log?.Invoke($"  音频：{Path.GetFileName(asset.File)} → audio/{key}（{asset.Name}）");
        }

        // 场景文件里引用的是本体图片路径 → 改写成我们自己的文件，否则上传的图不会生效
        var rewrite = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (srcTemplate, dstTemplate, _) in AssetMap())
            if (dstTemplate.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                rewrite["res://" + srcTemplate.Replace('\\', '/')] =
                    "res://" + dstTemplate.Replace("{slug}", n.CharSlug).Replace('\\', '/');
        rewrite["res://images/packed/sprite_fonts/ironclad_energy_icon.png"] =
            $"res://images/packed/sprite_fonts/{n.EnergyColor}_energy_icon.png";

        // 模组预览图：本体模组界面按**固定路径**找它 —— res://<模组ID>/mod_image.png
        //（NModInfoContainer.cs:39：找不到就把右侧那块留空，只显示名字/作者/版本/说明）。
        // 落点和 localization 同级（<工程>\<模组ID>\），会一起打进 PCK。
        if (!string.IsNullOrWhiteSpace(p.Art.ModImage))
        {
            if (File.Exists(p.Art.ModImage))
            {
                string modImageDst = Path.Combine(projectRoot, n.ModId, "mod_image.png");
                Directory.CreateDirectory(Path.GetDirectoryName(modImageDst)!);
                FsSafe.Copy(p.Art.ModImage!, modImageDst, overwrite: true);
                log?.Invoke("  模组预览图：已放到 " + n.ModId + "/mod_image.png（游戏「模组」界面右侧显示）");
            }
            else
            {
                log?.Invoke("  [警告] 模组预览图文件不存在，已跳过：" + p.Art.ModImage);
            }
        }

        foreach (var (srcTemplate, dstTemplate, upload) in AssetMap())
        {
            string src = Path.Combine(p.Paths.VanillaProject, srcTemplate);
            string dst = Path.Combine(projectRoot, dstTemplate.Replace("{slug}", n.CharSlug));

            string? userFile = upload?.Invoke(p.Art);
            if (!string.IsNullOrWhiteSpace(userFile) && File.Exists(userFile))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                FsSafe.Copy(userFile, dst, overwrite: true);
                uploaded++;
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);

            if (dst.EndsWith(".tscn", StringComparison.OrdinalIgnoreCase))
            {
                // 场景没法用图片代替，仍然来自本体（里面还引用本体的骨骼/VFX）
                if (!File.Exists(src)) { missing++; log?.Invoke($"  [警告] 本体缺少占位场景：{srcTemplate}"); continue; }
                string text = File.ReadAllText(src);
                // V0.3.273：卡牌拖尾颜色。场景里的 modulate / particle color_ramp 是铁甲战士的红橙色；
                // 用户填了颜色就把这些彩色值按 HSV 换到目标色相（保留原来的层次 / alpha）。留空 = 原样复制。
                if (srcTemplate == "scenes/vfx/card_trail_ironclad.tscn")
                    text = RecolorCardTrailScene(text, p.TrailColor);
                foreach (var (from, to) in rewrite) text = text.Replace(from, to);
                // 去掉顶层 uid，避免与本体资源 uid 冲突（文本原样进 pck）
                text = System.Text.RegularExpressions.Regex.Replace(text, " uid=\"uid://[^\"]+\"", "");
                FsSafe.WriteAllText(dst, text, ProjectFilesGen.Utf8NoBom);
                copied++;
                continue;
            }

            if (p.Art.UseVanillaPlaceholders)
            {
                if (!File.Exists(src)) { missing++; log?.Invoke($"  [警告] 本体缺少占位资源：{srcTemplate}"); continue; }
                FsSafe.Copy(src, dst, overwrite: true);
                copied++;
            }
            else
            {
                // 中性占位图：纯色带边框，尺寸照本体原图（读不到就用 256×256）
                var (w, h) = File.Exists(src) ? ReadPngSize(src, 256, 256) : (256, 256);
                WriteNeutralPng(dst, w, h);
                neutral++;
            }
        }

        log?.Invoke($"  美术：占位复制 {copied} 个 / 用户上传 {uploaded} 个 / 中性占位 {neutral} 个 / 缺失 {missing} 个");

        WriteOutlineFromColor(p, projectRoot, log);
        WriteCardFrameMaterial(p, projectRoot, log);
        WriteEnergyCounterRecolor(p, projectRoot, log);

        WriteEnergyIcon(p, projectRoot, log);
        WriteExtraResourceIcon(p, projectRoot, log);
        WriteVanillaPowerIcons(p, projectRoot, log);
        WriteGeneratedPowerIcons(p, projectRoot, log);
        WritePercentPowerIcons(p, projectRoot, log);   // V0.2.289：百分比状态的图标染紫
        WriteStaticCharacterScenes(p, projectRoot, log);
        WriteSelectBackgroundVideo(p, projectRoot, log);
        WriteGrabGesture(p, projectRoot, log);
        WriteTransitionMaterial(p, projectRoot);
        WriteCardPortraits(p, projectRoot, log);
        WriteRelicIcons(p, projectRoot, log);
        WriteYummyCookieIcon(p, projectRoot, log);
        WritePotionIcons(p, projectRoot, log);
        // 注意：这里**不再**写 ui_atlas.tpsheet / potion_atlas.tpsheet ——
        // 那份图集精灵表每个模组各带一份、同路径只有一个能生效（后挂载的盖掉前面的），
        // 两个自建角色一起装就会有一个的能量图标消失。改成由生成的 AtlasSpritePatch 运行时供给。
    }

    /// <summary>
    /// 遗物图标：大图 res://images/relics/&lt;id&gt;.png，裁切纹理
    /// res://images/atlases/relic_atlas.sprites/&lt;id&gt;.tres（描边版放 relic_outline_atlas.sprites）。
    /// 找不到对应资源时游戏会自动回退到大图，所以三个文件都要给。
    /// </summary>
    private static void WriteRelicIcons(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        var n = Naming.From(p);

        // 占位用本体遗物图标（燃烧之血）
        string placeholder = Path.Combine(p.Paths.VanillaProject, "images/relics/burning_blood.png");
        if (!File.Exists(placeholder))
        {
            string dir = Path.Combine(p.Paths.VanillaProject, "images/relics");
            placeholder = Directory.Exists(dir)
                ? Directory.GetFiles(dir, "*.png").FirstOrDefault() ?? ""
                : "";
        }

        for (int i = 0; i < p.Relics.Count; i++)
        {
            var r = p.Relics[i];
            string entry = Naming.EntryOf(n.RelicClassName(r, i)).ToLowerInvariant();

            string? baseSrc = !string.IsNullOrWhiteSpace(r.Icon) && File.Exists(r.Icon) ? r.Icon
                : (p.Art.UseVanillaPlaceholders && File.Exists(placeholder) ? placeholder : null);

            string? outlineSrc = !string.IsNullOrWhiteSpace(r.IconOutline) && File.Exists(r.IconOutline)
                ? r.IconOutline : baseSrc;

            string bigDst = Path.Combine(projectRoot, "images/relics", entry + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(bigDst)!);
            if (baseSrc is not null) FsSafe.Copy(baseSrc, bigDst, overwrite: true);
            else WriteNeutralPng(bigDst, 256, 256);           // 中性占位遗物图标
            var (w, h) = ReadPngSize(bigDst, 256, 256);

            ProjectFilesGen.WriteText(Path.Combine(projectRoot, "images/atlases/relic_atlas.sprites", entry + ".tres"), $"""
[gd_resource type="AtlasTexture" load_steps=2 format=3]

[ext_resource type="Texture2D" path="res://images/relics/{entry}.png" id="1_relic"]

[resource]
atlas = ExtResource("1_relic")
region = Rect2(0, 0, {w}, {h})
""");

            string outlineDst = Path.Combine(projectRoot, "images/relics", entry + "_outline.png");
            if (outlineSrc is not null) FsSafe.Copy(outlineSrc, outlineDst, overwrite: true);
            else WriteNeutralPng(outlineDst, 256, 256);
            var (ow, oh) = ReadPngSize(outlineDst, w, h);
            ProjectFilesGen.WriteText(Path.Combine(projectRoot, "images/atlases/relic_outline_atlas.sprites", entry + ".tres"), $"""
[gd_resource type="AtlasTexture" load_steps=2 format=3]

[ext_resource type="Texture2D" path="res://images/relics/{entry}_outline.png" id="1_relic"]

[resource]
atlas = ExtResource("1_relic")
region = Rect2(0, 0, {ow}, {oh})
""");
        }
        if (p.Relics.Count > 0)
            log?.Invoke($"  遗物图标：{p.Relics.Count} 个（未上传的用本体遗物图标占位）");
    }

    /// <summary>
    /// V0.3.127：替换本体遗物「美味饼干」（YummyCookie）的图标。
    /// 不直接改本体的图集，而是生成自己的 PNG + AtlasTexture，再用 Harmony 只把
    /// YummyCookie 的 IconBaseName 换掉；小图标 / 大图标 / 遗物弹窗都会走这一条。
    /// </summary>
    private static void WriteYummyCookieIcon(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        if (string.IsNullOrWhiteSpace(p.Art.YummyCookieIcon)) return;
        if (!File.Exists(p.Art.YummyCookieIcon))
        {
            log?.Invoke("  [警告] 「美味饼干」图标文件不存在，已跳过：" + p.Art.YummyCookieIcon);
            return;
        }
        var n = Naming.From(p);
        string stem = n.ModId.ToLowerInvariant() + "_yummy_cookie";
        string bigRel = $"images/relics/{stem}.png";
        string bigPath = Path.Combine(projectRoot, bigRel);
        Directory.CreateDirectory(Path.GetDirectoryName(bigPath)!);
        FsSafe.Copy(p.Art.YummyCookieIcon!, bigPath, overwrite: true);
        var (w, h) = ReadPngSize(bigPath, 128, 128);
        void WriteAtlas(string rel)
        {
            ProjectFilesGen.WriteText(Path.Combine(projectRoot, rel), $"""
[gd_resource type="AtlasTexture" load_steps=2 format=3]

[ext_resource type="Texture2D" path="res://{bigRel}" id="1_icon"]

[resource]
atlas = ExtResource("1_icon")
region = Rect2(0, 0, {w}, {h})
""");
        }
        WriteAtlas($"images/atlases/relic_atlas.sprites/{stem}.tres");
        // 描边图集也放一张同图（小图标在选中 / 高亮时会找这个路径，缺了会回退成 missing）
        WriteAtlas($"images/atlases/relic_outline_atlas.sprites/{stem}.tres");
        string patch = $$"""
// <auto-generated> V0.3.127：只把本体遗物「美味饼干」的图标换成模组自己的图 </auto-generated>
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;

namespace {{n.Namespace}};

[HarmonyPatch(typeof(MegaCrit.Sts2.Core.Models.Relics.YummyCookie), "IconBaseName", MethodType.Getter)]
public static class {{n.CharClass}}YummyCookieIconPatch
{
    static bool Prefix(MegaCrit.Sts2.Core.Models.Relics.YummyCookie __instance, ref string __result)
    {
        // V0.3.218（用户报「美味饼干图标暴力替换所有角色」）：只替换属于本模组角色的那一个。
        // 规范模型（图鉴 / 奖励预览等）没有 Owner，直接交回本体（本体自己按随机角色 / 铁甲战士兜底）。
        if (__instance.IsCanonical) return true;
        if (__instance.Owner?.Character is not {{n.CharClass}}) return true;
        __result = "{{stem}}";
        return false;
    }
}
""";
        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "cs", "YummyCookieIconPatch.cs"), patch);
        log?.Invoke($"  遗物「美味饼干」图标：{Path.GetFileName(p.Art.YummyCookieIcon)} → {stem}.png（只替换这一只遗物）");
    }

    /// <summary>
    /// 药水图标（和遗物同样的做法）。本体查的是：
    ///   · 小图标/物品栏：atlases/potion_atlas.sprites/&lt;id&gt;.tres（AtlasTexture）
    ///   · 描边高亮：      atlases/potion_outline_atlas.sprites/&lt;id&gt;.tres（可选）
    ///   · 大图（弹窗）：  potions/large/&lt;id&gt;.png
    /// </summary>
    private static void WritePotionIcons(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        if (p.Potions.Count == 0) return;
        var n = Naming.From(p);

        // 占位：优先本体某张药水大图，找不到就用 missing_potion.png
        string placeholder = Path.Combine(p.Paths.VanillaProject, "images/potions/large/attack_potion.png");
        if (!File.Exists(placeholder))
        {
            string dir = Path.Combine(p.Paths.VanillaProject, "images/potions/large");
            placeholder = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.png").FirstOrDefault() ?? "" : "";
        }
        if (!File.Exists(placeholder))
            placeholder = Path.Combine(p.Paths.VanillaProject, "images/potions/missing_potion.png");

        for (int i = 0; i < p.Potions.Count; i++)
        {
            var s = p.Potions[i];
            string entry = Naming.EntryOf(n.PotionClassName(s, i)).ToLowerInvariant();

            string? baseSrc = !string.IsNullOrWhiteSpace(s.Icon) && File.Exists(s.Icon) ? s.Icon
                : (p.Art.UseVanillaPlaceholders && File.Exists(placeholder) ? placeholder : null);
            string? outlineSrc = !string.IsNullOrWhiteSpace(s.IconOutline) && File.Exists(s.IconOutline)
                ? s.IconOutline : baseSrc;

            // V0.2.199：每瓶药水各自一行日志 —— 用户报过「上传的图标怎么在每一个药水都会显示」，
            // 光看「X 个药水图标」这种汇总根本查不出哪瓶是哪张图（真凶其实是工具里的预览没刷新，
            // 见 MainWindow.SyncDetail）。这里把「哪瓶 → 哪个文件」直接写进构建日志，对得上就是各自一份。
            log?.Invoke($"    · 药水「{s.Name}」→ images/potions/large/{entry}.png ← "
                + (s.Icon is { Length: > 0 } own && File.Exists(own) ? Path.GetFileName(own) : "占位图（没上传）"));

            // 大图（本体 LargeImagePath = images/potions/large/<id>.png）
            string bigDst = Path.Combine(projectRoot, "images/potions/large", entry + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(bigDst)!);
            if (baseSrc is not null) FsSafe.Copy(baseSrc, bigDst, overwrite: true);
            else WriteNeutralPng(bigDst, 128, 128);
            var (w, h) = ReadPngSize(bigDst, 128, 128);

            // 物品栏小图标（AtlasTexture 指向我们自己的大图）
            ProjectFilesGen.WriteText(Path.Combine(projectRoot, "images/atlases/potion_atlas.sprites", entry + ".tres"), $"""
[gd_resource type="AtlasTexture" load_steps=2 format=3]

[ext_resource type="Texture2D" path="res://images/potions/large/{entry}.png" id="1_potion"]

[resource]
atlas = ExtResource("1_potion")
region = Rect2(0, 0, {w}, {h})
""");

            // 描边（选中/高亮用，可选）
            string outlineDst = Path.Combine(projectRoot, "images/potions/large", entry + "_outline.png");
            if (outlineSrc is not null) FsSafe.Copy(outlineSrc, outlineDst, overwrite: true);
            else WriteNeutralPng(outlineDst, w, h);
            var (ow, oh) = ReadPngSize(outlineDst, w, h);
            ProjectFilesGen.WriteText(Path.Combine(projectRoot, "images/atlases/potion_outline_atlas.sprites", entry + ".tres"), $"""
[gd_resource type="AtlasTexture" load_steps=2 format=3]

[ext_resource type="Texture2D" path="res://images/potions/large/{entry}_outline.png" id="1_potion"]

[resource]
atlas = ExtResource("1_potion")
region = Rect2(0, 0, {ow}, {oh})
""");
        }
        int uploadedCount = p.Potions.Count(s => !string.IsNullOrWhiteSpace(s.Icon) && File.Exists(s.Icon));
        log?.Invoke($"  药水图标：{p.Potions.Count} 个（{uploadedCount} 个用你上传的图，其余用占位图；"
            + "每瓶一张、互不共用，游戏按各自 Id 找各自的 .tres / .png）");
    }

    /// <summary>
    /// 「未上传的槽位用本体素材占位」时，静态立绘用本体哪几张图。
    /// 本体这四个场景本来是 Spine 骨骼动画，但骨骼里用的就是这几张 PNG（解包工程 animations\ 下），
    /// 拿它们当静态立绘，游戏里看起来就是铁甲战士本人。
    /// </summary>
    private const string VanillaBattleArt = @"animations/characters/ironclad/ironclad.png";
    private const string VanillaShopArt = @"animations/merchant/ironclad/ironclad_shop.png";
    private const string VanillaRestArt = @"animations/rest_site/ironclad/restsite_ironclad.png";

    /// <summary>把本体某张立绘拷成我们的文件；本体工程里没有这张图时返回 false（调用方自己回退）。</summary>
    private static bool TryCopyVanillaPortrait(string? vanillaProject, string relPath, string dstPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(vanillaProject)) return false;
            string src = Path.Combine(vanillaProject, relPath.Replace('\\', Path.DirectorySeparatorChar));
            if (!File.Exists(src)) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(dstPath)!);
            FsSafe.Copy(src, dstPath, overwrite: true);
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// 立绘摆位：按图片高度缩放（高了缩到 ~340px，和本体角色差不多高），并让 Sprite2D 的底边落在 y = 0。
    /// 返回（缩放比例、缩放后高度、场景里那行 scale）。
    /// </summary>
    /// <summary>立绘摆位用的缩放（高了缩到 ~340px；V0.2.347 起预览也复用这一条，别各写一份）。</summary>
    public static (double Scale, int SpriteH, string ScaleLine) SpriteFit(int w, int h)
    {
        double scale = h > 400 ? 340.0 / h : 1.0;
        if (scale < 0.05) scale = 0.05;
        int spriteH = (int)Math.Round(h * scale);
        string line = Math.Abs(scale - 1.0) < 0.001
            ? ""
            : $"scale = Vector2({scale.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}, {scale.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)})";
        return (scale, spriteH, line);
    }
    /// <summary>
    /// 「未上传的槽位用本体素材占位」时，这四个场景直接借用本体铁甲战士的场景
    /// （Spine 骨骼动画 + 粒子），游戏里看到的就是铁甲战士本人。
    /// 之前的做法是把本体的立绘 PNG 当静态图用 —— 但那几张其实是 Spine 图集
    /// （animations/characters/ironclad/ironclad.png 是 1329×269 的图集页），
    /// 画出来是一堆散件、看着就像「人都看不到」，所以改成借场景。
    /// 元组：本体场景、我们的场景、本体根节点名、我们的根节点名、中文用途。
    /// </summary>
    private static IEnumerable<(string Src, string Dst, string SrcRoot, string DstRoot, string What)> VanillaScenes(Naming n)
    {
        yield return ("scenes/creature_visuals/ironclad.tscn",
                      $"scenes/creature_visuals/{n.CharSlug}.tscn",
                      "Ironclad", n.CharClass, "战斗立绘");
        yield return ("scenes/merchant/characters/ironclad_merchant.tscn",
                      $"scenes/merchant/characters/{n.CharSlug}_merchant.tscn",
                      "IroncladMerchant", n.CharClass + "Merchant", "商店立绘");
        yield return ("scenes/rest_site/characters/ironclad_rest_site.tscn",
                      $"scenes/rest_site/characters/{n.CharSlug}_rest_site.tscn",
                      "IroncladRestSite", n.CharClass + "RestSite", "篝火立绘");
        yield return ("scenes/screens/char_select/char_select_bg_ironclad.tscn",
                      $"scenes/screens/char_select/char_select_bg_{n.CharSlug}.tscn",
                      "IroncladBg", n.CharClass + "Bg", "选人背景");
    }

    /// <summary>
    /// 本体那张「干净的单张立绘」（132×195 的选择界面小立绘）。
    /// 只在拿不到本体场景时当兜底用 —— 别拿 animations\ 下那几张 Spine 图集当立绘（会看不出人形）。
    /// </summary>
    private const string VanillaPortraitArt = "images/packed/character_select/char_select_ironclad.png";

    /// <summary>
    /// 把本体某个场景搬成我们的场景：改写里面的图片引用、去掉 uid（避免和本体资源 uid 撞车）、
    /// 顺便把根节点名换成我们的角色名。本体资源（Spine 数据、图集、VFX）都在游戏自己的 pck 里，不用我们带。
    /// </summary>
    private static bool CopyVanillaSceneAsOurs(string? vanillaProject, string srcRel, string projectRoot, string dstRel,
        string srcRoot, string dstRoot, IReadOnlyDictionary<string, string> rewrite, Action<string>? log, string what)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(vanillaProject)) return false;
            string src = Path.Combine(vanillaProject, srcRel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(src)) { log?.Invoke($"  [警告] 本体缺少{what}场景：{srcRel}"); return false; }

            string text = File.ReadAllText(src);
            foreach (var (from, to) in rewrite) text = text.Replace(from, to);
            text = System.Text.RegularExpressions.Regex.Replace(text, " uid=\"uid://[^\"]+\"", "");
            if (srcRoot != dstRoot) text = text.Replace($"name=\"{srcRoot}\"", $"name=\"{dstRoot}\"");
            string dst = Path.Combine(projectRoot, dstRel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            FsSafe.WriteAllText(dst, text, ProjectFilesGen.Utf8NoBom);
            return true;
        }
        catch (Exception ex)
        {
            log?.Invoke($"  [警告] 复制本体{what}场景失败：{ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// V0.3.210：选人界面背景视频。把转好的 .ogv 拷进工程 video/，并生成 VideoStreamPlayer 补丁。
    /// 没配 / 文件丢了就跳过（静态背景图照旧可用）。
    /// </summary>
    private static void WriteSelectBackgroundVideo(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        string? src = p.Art.SelectBackgroundVideo;
        if (string.IsNullOrWhiteSpace(src)) return;
        if (!File.Exists(src))
        {
            log?.Invoke($"  [警告] 选人背景视频文件不存在：{src}（跳过视频，继续用静态背景图）");
            return;
        }
        var n = Naming.From(p);
        string rel = $"video/{n.CharSlug}_select_bg.ogv";
        string dest = Path.Combine(projectRoot, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        string copyFrom = src;
        if (!string.Equals(Path.GetExtension(src), ".ogv", StringComparison.OrdinalIgnoreCase))
        {
            // 手改 JSON / 老存档可能直接存 MP4：生成时兜底转码（UI 里已经转过的话不会走到这里）。
            try
            {
                copyFrom = VideoTranscode.ToOgv(src, out bool hasAudio);
                p.Art.SelectVideoHasAudio = hasAudio;
                log?.Invoke($"  选人背景视频：源不是 .ogv，已转码到 {copyFrom}");
            }
            catch (Exception ex)
            {
                log?.Invoke($"  [警告] 选人背景视频转码失败：{ex.Message}（跳过视频）");
                return;
            }
        }
        try
        {
            File.Copy(copyFrom, dest, overwrite: true);
        }
        catch (Exception ex)
        {
            log?.Invoke($"  [警告] 复制选人背景视频失败：{ex.Message}（跳过视频）");
            return;
        }
        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "cs", SelectBackgroundVideoGen.File + ".cs"),
            SelectBackgroundVideoGen.Source(p));
        log?.Invoke($"  选人背景视频：已复制到 {rel}（循环={(p.Art.SelectVideoLoop ? "开" : "关")}，"
            + $"静音={(p.Art.SelectVideoMute ? "开" : "关")}，速率={p.Art.SelectVideoSpeed:0.###}x）");
    }

    /// <summary>
    /// 生成四个角色场景：战斗立绘 / 商店立绘 / 篝火立绘 / 选人背景。
    /// 默认用「静态图场景」（本工具的模板 + zwt.png 占位图，用户上传的图也走这条）；
    /// 勾了「未上传的槽位用本体素材占位」且没上传立绘时，直接借本体铁甲战士的那四个场景（Spine 动画）。
    /// </summary>
    private static void WriteStaticCharacterScenes(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        var n = Naming.From(p);

        // 勾了本体占位、而且立绘/背景都没自己传 → 四个场景全用本体的（Spine 骨骼动画，能看到人）
        bool selfPortraits = (!string.IsNullOrWhiteSpace(p.Art.CharacterStatic) && File.Exists(p.Art.CharacterStatic))
                          || (!string.IsNullOrWhiteSpace(p.Art.CharacterStaticCombat) && File.Exists(p.Art.CharacterStaticCombat))
                          || (!string.IsNullOrWhiteSpace(p.Art.CharacterStaticMerchant) && File.Exists(p.Art.CharacterStaticMerchant))
                          || (!string.IsNullOrWhiteSpace(p.Art.CharacterStaticRest) && File.Exists(p.Art.CharacterStaticRest))
                          || (!string.IsNullOrWhiteSpace(p.Art.CharacterStaticDeath) && File.Exists(p.Art.CharacterStaticDeath))
                          || (!string.IsNullOrWhiteSpace(p.Art.SelectBackground) && File.Exists(p.Art.SelectBackground));
        if (p.Art.UseVanillaPlaceholders && !selfPortraits)
        {
            var rewrite0 = new Dictionary<string, string>(StringComparer.Ordinal);
            var done = new List<string>();
            foreach (var (srcRel, dstRel, srcRoot, dstRoot, what) in VanillaScenes(n))
                if (CopyVanillaSceneAsOurs(p.Paths.VanillaProject, srcRel, projectRoot, dstRel, srcRoot, dstRoot, rewrite0, log, what))
                    done.Add(what);
            if (done.Count == VanillaScenes(n).Count())
            {
                log?.Invoke($"  角色场景：用本体铁甲战士的场景占位（{string.Join(" / ", done)}，Spine 动画，游戏里就是铁甲战士）");
                return;
            }
            log?.Invoke($"  角色场景：只有 {done.Count} 个能借本体的，剩下的走静态图（{string.Join(" / ", done)}）");
        }
        else if (p.Art.UseVanillaPlaceholders)
        {
            log?.Invoke("  角色场景：你上传了立绘/背景，按上传的来（不借本体场景）");
        }

        // V0.3.127：战斗 / 商店 / 篝火 / 死亡四张分开；旧存档的 CharacterStatic 继续当通用回退。
        string? Existing(string? x) => !string.IsNullOrWhiteSpace(x) && File.Exists(x) ? x : null;
        string? userArt = Existing(p.Art.CharacterStatic);
        string? combatSrc = Existing(p.Art.CharacterStaticCombat) ?? userArt;
        string? merchantSrc = Existing(p.Art.CharacterStaticMerchant) ?? userArt;
        string? restSrc = Existing(p.Art.CharacterStaticRest) ?? userArt;
        string? deathSrc = Existing(p.Art.CharacterStaticDeath);

        string rel = $"images/characters/{n.CharSlug}_static_combat.png";
        string merchantTexRel = $"images/characters/{n.CharSlug}_static_merchant.png";
        string restTexRel = $"images/characters/{n.CharSlug}_static_rest.png";
        string deathRel = $"images/characters/{n.CharSlug}_static_death.png";
        var (w, h) = WriteStaticImage(combatSrc, rel, "战斗静态立绘", 281, 235);
        var (mw, mh) = WriteStaticImage(merchantSrc, merchantTexRel, "商店静态立绘", 281, 235);
        var (rw, rh) = WriteStaticImage(restSrc, restTexRel, "篝火静态立绘", 281, 235);
        bool hasDeath = !string.IsNullOrWhiteSpace(deathSrc) && File.Exists(deathSrc);
        var (dw, dh) = hasDeath ? WriteStaticImage(deathSrc, deathRel, "死亡倒地立绘", 400, 200) : (0, 0);

        string tex = $"res://{rel}";
        string merchantTex = $"res://{merchantTexRel}";
        string restTex = $"res://{restTexRel}";
        string deathTex = $"res://{deathRel}";
        string scene = n.CharSlug;

        // 关键：立绘要「脚踩地面」。
        // 本体 fallback 的固定坐标只适合它那张小图；用户上传的立绘往往高达上千像素，
        // 若仍居中画在 (4,-119)，图会有一大半落到地面线以下（看起来就是「人物不见了」）。
        // 所以：① 按图片高度缩放（高了缩到 ~340px，和本体角色差不多高）；
        //       ② 让 Sprite2D 的底边落在 y = 0（战斗中的地面线）。
        double scale = h > 400 ? 340.0 / h : 1.0;
        if (scale < 0.05) scale = 0.05;
        int spriteH = (int)Math.Round(h * scale);
        int spriteW = (int)Math.Round(w * scale);
        string scaleLine = Math.Abs(scale - 1.0) < 0.001
            ? ""
            : $"scale = Vector2({scale.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}, {scale.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)})";
        (double mScale, int mSpriteH, string mScaleLine) = SpriteFit(mw, mh);
        (double rScale, int rSpriteH, string rScaleLine) = SpriteFit(rw, rh);
        (double dScale, int dSpriteH, string dScaleLine) = SpriteFit(dw, dh);

        // 战斗 / 商店 / 篝火 / 死亡各用各的图；没上传的槽位用通用图 / 本体小图 / 自带占位图。
        (int W, int H) WriteStaticImage(string? src, string relPath, string what, int fallbackW, int fallbackH)
        {
            string path = Path.Combine(projectRoot, relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (!string.IsNullOrWhiteSpace(src) && File.Exists(src))
            {
                FsSafe.Copy(src, path, overwrite: true);
                log?.Invoke($"  {what}：使用上传的图片 {Path.GetFileName(src)}");
            }
            else if (p.Art.UseVanillaPlaceholders && TryCopyVanillaPortrait(p.Paths.VanillaProject, VanillaPortraitArt, path))
            {
                log?.Invoke($"  {what}：用本体铁甲战士的立绘占位（{VanillaPortraitArt}，132×195，会放大显示）");
            }
            else if (TryWriteBundledPlaceholder(path))
            {
                log?.Invoke($"  {what}：使用工具自带的占位图（zwt.png），可在「美术资源」里换成自己的图");
            }
            else
            {
                WriteNeutralPng(path, fallbackW, fallbackH);
                log?.Invoke($"  {what}：未找到上传图片与自带占位图 → 生成中性占位图");
            }
            return ReadPngSize(path, fallbackW, fallbackH);
        }

        // ① 战斗立绘：Node2D + NCreatureVisuals.cs，节点名照本体 fallback.tscn
        string deathExt = hasDeath
            ? $"[ext_resource type=\"Texture2D\" path=\"{deathTex}\" id=\"3_dead\"]"
            : "";
        // ⚠ V0.3.247：DeadVisuals 不要再写 z_index = 1！
        // GlobalUi 是 z_as_relative=false、z=0 的 Control，排在 RoomContainer 之后；
        // 多人模式里某位玩家死亡后，死者的视觉效果会一直留在战场（本体不播 GameOverScreen），
        // 如果 DeadVisuals 的 z_index=1，它会画到队友的选牌 overlay（NOverlayStack）/ 其它 GlobalUi 上面。
        // 本体角色的死亡视觉 z_index 是 0，GlobalUi 才能把它盖住；结算画面本来就靠 CreatureContainer
        // 的子节点顺序画在 backstop 之上，不需要靠 z_index 抢层。
        string deathNode = hasDeath
            ? $"""

[node name="DeadVisuals" type="Sprite2D" parent="."]
visible = false
position = Vector2(0, -{dSpriteH / 2})
{dScaleLine}
texture = ExtResource("3_dead")
"""
            : "";
        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "scenes/creature_visuals", scene + ".tscn"), $"""
[gd_scene load_steps={(hasDeath ? 4 : 3)} format=3]

[ext_resource type="Script" path="res://src/Core/Nodes/Combat/NCreatureVisuals.cs" id="1_visuals"]
[ext_resource type="Texture2D" path="{tex}" id="2_tex"]
{deathExt}

[node name="{n.CharClass}Visuals" type="Node2D"]
script = ExtResource("1_visuals")

[node name="FormVfx" type="Control" parent="."]
unique_name_in_owner = true
layout_mode = 3
anchors_preset = 0

[node name="Visuals" type="Sprite2D" parent="."]
unique_name_in_owner = true
position = Vector2(0, -{spriteH / 2})
{scaleLine}
texture = ExtResource("2_tex")
{deathNode}
[node name="Bounds" type="Control" parent="."]
unique_name_in_owner = true
layout_mode = 3
anchors_preset = 15
anchor_right = 1.0
anchor_bottom = 1.0
offset_left = {-spriteW / 2 - 20}
offset_top = -{spriteH + 40}
offset_right = {spriteW / 2 + 20}
offset_bottom = -1.0
grow_horizontal = 2
grow_vertical = 2
mouse_filter = 2

[node name="CenterPos" type="Marker2D" parent="."]
unique_name_in_owner = true
position = Vector2(-1, -{spriteH / 2})

[node name="IntentPos" type="Marker2D" parent="."]
unique_name_in_owner = true
position = Vector2(2, -{spriteH + 60})
""");

        // ② 商店立绘：根节点必须带 NMerchantCharacter 脚本（本体 Instantiate<NMerchantCharacter>），
        //    第 0 个子节点放静态图；NMerchantCharacter 会等 Spine 就绪，等不到就只打一条警告，不会崩。
        //    同样按尺寸缩放并让底边贴近原点，避免大图跑出画面。
        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "scenes/merchant/characters", scene + "_merchant.tscn"), $"""
[gd_scene load_steps=3 format=3]

[ext_resource type="Script" path="res://src/Core/Nodes/Screens/Shops/NMerchantCharacter.cs" id="1_merchant"]
[ext_resource type="Texture2D" path="{merchantTex}" id="2_tex"]

[node name="{n.CharClass}Merchant" type="Node2D"]
script = ExtResource("1_merchant")

[node name="Visuals" type="Sprite2D" parent="."]
position = Vector2(0, -{mSpriteH / 2})
{mScaleLine}
texture = ExtResource("2_tex")
""");

        // ③ 篝火立绘：必须保留 ControlRoot 与 %Hitbox / %SelectionReticle / %ThoughtBubbleLeft / %ThoughtBubbleRight
        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "scenes/rest_site/characters", scene + "_rest_site.tscn"), $"""
[gd_scene load_steps=4 format=3]

[ext_resource type="Script" path="res://src/Core/Nodes/RestSite/NRestSiteCharacter.cs" id="1_rest"]
[ext_resource type="Texture2D" path="{restTex}" id="2_tex"]
[ext_resource type="PackedScene" path="res://scenes/ui/selection_reticle.tscn" id="3_reticle"]

[node name="{n.CharClass}RestSite" type="Node2D"]
position = Vector2(-2, 42)
scale = Vector2(0.76, 0.76)
script = ExtResource("1_rest")

[node name="Visuals" type="Sprite2D" parent="."]
position = Vector2(0, -{rSpriteH / 2})
{rScaleLine}
texture = ExtResource("2_tex")

[node name="ControlRoot" type="Control" parent="."]
layout_mode = 3
anchors_preset = 0

[node name="SelectionReticle" parent="ControlRoot" instance=ExtResource("3_reticle")]
unique_name_in_owner = true
offset_left = -153.0
offset_top = -350.0
offset_right = 267.0
offset_bottom = 320.0

[node name="Hitbox" type="Control" parent="ControlRoot"]
unique_name_in_owner = true
layout_mode = 3
anchors_preset = 0
offset_left = -155.0
offset_top = -351.0
offset_right = 266.0
offset_bottom = 332.0

[node name="ThoughtBubbleRight" type="Control" parent="ControlRoot"]
unique_name_in_owner = true
layout_mode = 3
anchors_preset = 0
offset_left = 209.209
offset_top = -317.103
offset_right = 209.209
offset_bottom = -317.103

[node name="ThoughtBubbleLeft" type="Control" parent="ControlRoot"]
unique_name_in_owner = true
layout_mode = 3
anchors_preset = 0
offset_left = -73.6836
offset_top = -324.997
offset_right = -73.6836
offset_bottom = -324.997
""");

        // ④ 选人背景：本体是「Spine 立绘 + 光点粒子」。静态版显示一张大图：
        //    优先用「选人界面背景立绘」槽位，留空则用静态立绘那张图，都没有就空场景。
        //
        //    注意：这里必须用 TextureRect 而不是 Sprite2D —— Sprite2D 作为 Control 的子节点时
        //    坐标原点是 Control 的左上角，图会跑到画面外（只看到右下四分之一）。
        //    TextureRect + 全屏锚点 + stretch_mode=5（保持比例居中）会以图片中心为基准铺满并对齐屏幕，
        //    和本体 scenes/ui/character_icons/*_icon.tscn 的写法一致。
        string bgRel = $"images/characters/{n.CharSlug}_selectbg.png";
        bool hasBg = false;
        string? bgSrc = !string.IsNullOrWhiteSpace(p.Art.SelectBackground) && File.Exists(p.Art.SelectBackground)
            ? p.Art.SelectBackground
            : (!string.IsNullOrWhiteSpace(combatSrc) && File.Exists(combatSrc) ? combatSrc : null);
        if (bgSrc is not null)
        {
            try { FsSafe.Copy(bgSrc, Path.Combine(projectRoot, bgRel), overwrite: true); hasBg = true; } catch { hasBg = false; }
        }

        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "scenes/screens/char_select", "char_select_bg_" + scene + ".tscn"),
            hasBg
                ? $"""
[gd_scene load_steps=3 format=3]

[ext_resource type="Texture2D" path="res://{bgRel}" id="1_bg"]

[node name="{n.CharClass}Bg" type="Control"]
layout_mode = 3
anchors_preset = 15
anchor_right = 1.0
anchor_bottom = 1.0
grow_horizontal = 2
grow_vertical = 2

[node name="Visuals" type="TextureRect" parent="."]
layout_mode = 1
anchors_preset = 15
anchor_right = 1.0
anchor_bottom = 1.0
grow_horizontal = 2
grow_vertical = 2
mouse_filter = 2
texture = ExtResource("1_bg")
expand_mode = 1
stretch_mode = 5
"""
                : $"""
[gd_scene format=3]

[node name="{n.CharClass}Bg" type="Control"]
layout_mode = 3
anchors_preset = 15
anchor_right = 1.0
anchor_bottom = 1.0
grow_horizontal = 2
grow_vertical = 2
""");

        log?.Invoke($"  已生成 4 个静态立绘场景（无 Spine，用 {rel}，{w}×{h}"
            + (hasBg ? $"，选人背景用 {bgRel}" : "，选人背景为空（该槽位未上传）") + "）");
        if (hasDeath)
        {
            string patch = $$"""
// <auto-generated> V0.3.127：静态立绘没有本体的 Spine「死亡」动画，死亡时切到 DeadVisuals </auto-generated>
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace {{n.Namespace}};

[HarmonyPatch(typeof(NCreature), nameof(NCreature.StartDeathAnim))]
public static class {{n.CharClass}}StaticDeathPortrait
{
    static void Prefix(NCreature __instance)
    {
        try
        {
            if (__instance.HasSpineAnimation) return;
            // V0.3.274：逐帧动画有真正的 die 帧时，死亡由 FrameAnimDeathPatch 负责播完定格。
            // 这里如果把 Visuals 隐藏、显示 DeadVisuals，会把挂在 Visuals 子节点下的 AnimatedSprite2D 一起隐藏
            //（日志里 die 在播、用户看到的却一直是静态倒地图）。没有 die 帧时仍走原来的静态倒地图。
            Godot.Node? frameAnim = __instance.Visuals.GetNodeOrNull<Godot.Node>("__FrameAnimPlayer");
            if (frameAnim is not null
                && frameAnim.GetType().GetProperty("HasDeathAnimation")?.GetValue(frameAnim) is true)
                return;
            Godot.Sprite2D? dead = __instance.Visuals.GetNodeOrNull<Godot.Sprite2D>("DeadVisuals");
            if (dead is null) return;
            Godot.Sprite2D? normal = __instance.Visuals.GetNodeOrNull<Godot.Sprite2D>("Visuals");
            if (normal is not null) normal.Visible = false;
            dead.Visible = true;
        }
        catch { }
    }
}

/// <summary>结算画面是把战斗里的 NCreatureVisuals 直接搬过去，不走 StartDeathAnim；
/// 这里在搬完之后同样切到倒地图。</summary>
[HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen.NGameOverScreen), "MoveCreaturesToDifferentLayerAndDisableUi")]
public static class {{n.CharClass}}GameOverStaticDeathPortrait
{
    static void Postfix(MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen.NGameOverScreen __instance)
    {
        try
        {
            Godot.Control? container = __instance.GetNodeOrNull<Godot.Control>("%CreatureContainer");
            if (container is null) return;
            foreach (Godot.Node node in container.GetChildren())
            {
                if (node is not NCreatureVisuals visuals) continue;
                Godot.Node? frameAnim = visuals.GetNodeOrNull<Godot.Node>("__FrameAnimPlayer");
                if (frameAnim is not null
                    && frameAnim.GetType().GetProperty("HasDeathAnimation")?.GetValue(frameAnim) is true)
                    continue;
                Godot.Sprite2D? dead = visuals.GetNodeOrNull<Godot.Sprite2D>("DeadVisuals");
                if (dead is null) continue;
                Godot.Sprite2D? normal = visuals.GetNodeOrNull<Godot.Sprite2D>("Visuals");
                if (normal is not null) normal.Visible = false;
                dead.Visible = true;
            }
        }
        catch { }
    }
}
""";
            ProjectFilesGen.WriteText(Path.Combine(projectRoot, "cs", "StaticDeathPortrait.cs"), patch);
            log?.Invoke("  死亡倒地立绘：死亡时切换到静态倒地图（只对没有 Spine 的本模组角色生效）");
        }
        else
        {
            // V0.3.209（用户要求）：静态立绘没有死亡图 / 死亡动画时，死亡后让原立绘淡出 + 缩小消散。
            string dissolve = """
// <auto-generated> V0.3.209：静态立绘没有死亡图时，死亡后播放消散动画 </auto-generated>
using System;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;

namespace @@NS@@;

[HarmonyPatch(typeof(NCreature), nameof(NCreature.StartDeathAnim))]
public static class @@CHAR@@StaticDeathDissolve
{
    static void Postfix(NCreature __instance, ref float __result)
    {
        try
        {
            if (__instance.HasSpineAnimation) return;
            if (__instance.Entity?.Player?.Character is not @@CHAR@@) return;
            NCreatureVisuals visuals = __instance.Visuals;
            if (visuals.GetNodeOrNull<Sprite2D>("DeadVisuals") is not null) return;
            if (visuals.GetNodeOrNull<Node>("__FrameAnimPlayer") is not null) return;
            Sprite2D? sprite = visuals.GetNodeOrNull<Sprite2D>("Visuals");
            if (sprite is null) return;
            Dissolve(sprite);
            if (__result < 0.65f) __result = 0.65f;
        }
        catch { }
    }

    /// <summary>结算画面是把战斗里的 NCreatureVisuals 搬过去，不走 StartDeathAnim。</summary>
    [HarmonyPatch(typeof(NGameOverScreen), "MoveCreaturesToDifferentLayerAndDisableUi")]
    public static class GameOverPatch
    {
        static void Postfix(NGameOverScreen __instance)
        {
            try
            {
                Control? container = __instance.GetNodeOrNull<Control>("%CreatureContainer");
                if (container is null) return;
                foreach (Node node in container.GetChildren())
                {
                    if (node is not NCreatureVisuals visuals) continue;
                    if (visuals.GetNodeOrNull<Sprite2D>("DeadVisuals") is not null) continue;
                    if (visuals.GetNodeOrNull<Node>("__FrameAnimPlayer") is not null) continue;
                    Sprite2D? sprite = visuals.GetNodeOrNull<Sprite2D>("Visuals");
                    if (sprite is not null && IsOurs(sprite)) Dissolve(sprite);
                }
            }
            catch { }
        }
    }

    private static bool IsOurs(Sprite2D sprite) =>
        sprite.Texture is { } tex && string.Equals(tex.ResourcePath, "@@TEX@@", StringComparison.Ordinal);

    private static void Dissolve(Sprite2D sprite)
    {
        if (!sprite.IsInsideTree()) return;
        Tween tween = sprite.CreateTween();
        tween.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(sprite, "modulate:a", 0.0f, 0.65f);
        tween.Parallel().TweenProperty(sprite, "scale", sprite.Scale * 0.86f, 0.65f);
        tween.Parallel().TweenProperty(sprite, "position", sprite.Position + new Vector2(0f, -28f), 0.65f);
    }
}
""".Replace("@@NS@@", n.Namespace).Replace("@@CHAR@@", n.CharClass).Replace("@@TEX@@", tex);
            ProjectFilesGen.WriteText(Path.Combine(projectRoot, "cs", "StaticDeathDissolve.cs"), dissolve);
            log?.Invoke("  静态立绘没有死亡图：死亡后播放淡出 / 缩小消散动画");
        }
    }

    /// <summary>
    /// 顶部头像描边：填了颜色就按这个颜色生成描边图（用头像的透明通道做剪影），
    /// 省掉自己画一张描边 PNG。留空则保留前面复制/上传的结果。
    /// </summary>
    private static void WriteOutlineFromColor(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        string hex = CardColorSpec.NormalizeHex(p.Art.IconOutlineColor);
        if (hex.Length == 0) return;

        var n = Naming.From(p);
        string iconPath = Path.Combine(projectRoot, "images/ui/top_panel", $"character_icon_{n.CharSlug}.png");
        string outlinePath = Path.Combine(projectRoot, "images/ui/top_panel", $"character_icon_{n.CharSlug}_outline.png");
        if (!File.Exists(iconPath)) { log?.Invoke("  [警告] 找不到头像，跳过描边上色"); return; }

        var (r, g, b) = HexToRgb(hex);
        if (PngUtil.Silhouette(iconPath, outlinePath, r, g, b))
            log?.Invoke($"  头像描边：已按 #{hex} 自动生成（用头像的透明通道做剪影）");
        else
            log?.Invoke("  [警告] 头像 PNG 格式不支持自动上色（只支持 8bit RGB/RGBA），描边保持原样");
    }

    /// <summary>把工具自带的静态立绘占位图写到目标路径：优先用程序集内嵌的那份，其次找 exe 旁的 Assets\ 目录。</summary>
    private static bool TryWriteBundledPlaceholder(string dstPath)
    {
        try
        {
            const string resName = "Sts2CharForge.Core.Assets.placeholder_character.png";
            using Stream? s = typeof(ArtGenerator).Assembly.GetManifestResourceStream(resName);
            if (s is not null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dstPath)!);
                using var fs = FsSafe.Create(dstPath);
                s.CopyTo(fs);
                return true;
            }
        }
        catch { /* 落到下面的文件方式 */ }

        string bundled = Path.Combine(AppContext.BaseDirectory, "Assets", "placeholder_character.png");
        if (File.Exists(bundled))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dstPath)!);
            FsSafe.Copy(bundled, dstPath, overwrite: true);
            return true;
        }
        return false;
    }

    /// <summary>把十六进制拆成 RGB。</summary>
    private static (byte R, byte G, byte B) HexToRgb(string hex)
    {
        string s = CardColorSpec.NormalizeHex(hex);
        if (s.Length < 6) return (255, 255, 255);
        return (System.Convert.ToByte(s.Substring(0, 2), 16),
                System.Convert.ToByte(s.Substring(2, 2), 16),
                System.Convert.ToByte(s.Substring(4, 2), 16));
    }

    /// <summary>
    /// 卡牌边框颜色：本体的边框材质是 hsv.gdshader 的 ShaderMaterial（h/s/v 三个参数）。
    /// 填了自定义颜色就按它的 HSV 生成一份自己的材质，CardFrameMaterialPath 指过去即可。
    /// </summary>
    private static void WriteCardFrameMaterial(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        var n = Naming.From(p);
        string hex = CardColorSpec.NormalizeHex(p.Colors.CardFrameColor);
        if (hex.Length > 0)
        {
            WriteFrameMaterialFile(projectRoot, $"{n.CharSlug}_frame", hex);
            var (r, g, b) = HexToRgb(hex);
            PngUtil.RgbToHsv(r / 255.0, g / 255.0, b / 255.0, out double hh, out double ss, out double vv);
            log?.Invoke($"  卡牌边框：按 #{hex} 生成自定义材质（HSV {hh:0.###}/{ss:0.###}/{vv:0.###}）");
        }
        // 「诅咒 / 先古卡」页给这两类牌单独设的颜色：各自生成一份材质（池子指过去）
        WriteSpecialFrameMaterial(p, projectRoot, p.CurseStyle, "curse", "诅咒", log);
        WriteSpecialFrameMaterial(p, projectRoot, p.AncientStyle, "ancient", "先古卡", log);
    }

    /// <summary>「诅咒 / 先古卡」某一类的自定义边框材质（选了本体框色 / 没设样式时什么都不写）。</summary>
    private static void WriteSpecialFrameMaterial(CharacterProfile p, string projectRoot,
        SpecialCardStyleSpec style, string stem, string what, Action<string>? log)
    {
        if (!style.Any || !style.IsCustomFrame) return;
        string hex = CardColorSpec.NormalizeHex(style.FrameColor);
        if (hex.Length == 0) return;
        var n = Naming.From(p);
        string mat = n.SpecialFrameMaterial(stem);
        WriteFrameMaterialFile(projectRoot, mat, hex);
        var (r, g, b) = HexToRgb(hex);
        PngUtil.RgbToHsv(r / 255.0, g / 255.0, b / 255.0, out double hh, out double ss, out double vv);
        log?.Invoke($"  {what}边框：按 #{hex} 生成自定义材质 {mat}（HSV {hh:0.###}/{ss:0.###}/{vv:0.###}）");
    }

    /// <summary>
    /// 一份「按颜色染色」的卡框材质：本体边框用的是 hsv.gdshader 的 ShaderMaterial（h/s/v 三个参数），
    /// 所以只写这三个参数就能得到任意颜色的卡框（角色配色 / 诅咒 / 先古卡共用这一份生成逻辑）。
    /// </summary>
    private static void WriteFrameMaterialFile(string projectRoot, string name, string hex)
    {
        var (r, g, b) = HexToRgb(hex);
        PngUtil.RgbToHsv(r / 255.0, g / 255.0, b / 255.0, out double hh, out double ss, out double vv);
        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "materials/cards/frames", name + "_mat.tres"), $"""
[gd_resource type="ShaderMaterial" load_steps=2 format=3]

[ext_resource type="Shader" path="res://shaders/hsv.gdshader" id="1_hsv"]

[resource]
resource_local_to_scene = true
shader = ExtResource("1_hsv")
shader_parameter/h = {hh.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}
shader_parameter/s = {ss.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}
shader_parameter/v = {vv.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)}
""");
    }

    /// <summary>
    /// 左侧能量球配色：**跟着卡牌能量图标的颜色走**（不再跟着描边色）。
    /// 上传了能量图标 → 取它的主色相，把本体 5 层能量球贴图与粒子光效转到同一色相；
    /// 没上传 → 卡牌能量图标用的就是本体图，能量球也保持本体配色，完全不动。
    /// </summary>
    private static void WriteEnergyCounterRecolor(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        var n = Naming.From(p);
        string sceneDst = Path.Combine(projectRoot, "scenes/combat/energy_counters", $"{n.CharSlug}_energy_counter.tscn");
        if (!File.Exists(sceneDst)) return;                        // 场景本身缺失就跳过

        string? icon = p.Art.EnergyIcon;
        if (string.IsNullOrWhiteSpace(icon) || !File.Exists(icon))
            return;                                                // 没上传图标 → 保持本体配色

        // 灰阶 / 太透明的图标取不到主色相 —— 以前这里直接 return，结果左侧能量球继续用本体
        // 铁甲战士的橙色球（用户实测：「卡牌能量图标正常，左侧还是战士图标」）。
        // 现在改成：颜色转不了就**不转色**，但球体贴图仍然换成用户上传的这张图。
        bool hasHue = PngUtil.TryGetDominantHue(icon, out double hue);
        if (!hasHue)
            log?.Invoke("  左侧能量球：能量图标是灰阶/太透明，取不到主色相 → 球体直接用这张图，粒子光效隐藏");

        string srcDir = Path.Combine(p.Paths.VanillaProject, "images/ui/combat/energy_counters/ironclad");
        string dstDir = Path.Combine(projectRoot, "images/ui/combat/energy_counters", n.CharSlug);
        bool canShift = hasHue && Directory.Exists(srcDir);
        if (hasHue && !canShift)
            log?.Invoke("  [警告] 找不到本体能量球贴图，左侧能量球只替换球体、不做色相");

        string sceneText = File.ReadAllText(sceneDst);
        int done = 0;
        if (canShift)
        {
            foreach (string src in Directory.GetFiles(srcDir, "*.png"))
            {
                string file = Path.GetFileName(src);
                string dst = Path.Combine(dstDir, file);
                if (PngUtil.HueShiftTo(src, dst, hue)) done++;
                else FsSafe.Copy(src, dst, overwrite: true);
                sceneText = sceneText.Replace($"res://images/ui/combat/energy_counters/ironclad/{file}",
                                              $"res://images/ui/combat/energy_counters/{n.CharSlug}/{file}");
            }
        }

        // 能量球周围的粒子 VFX 里颜色也是写死的橙色 → 一起转到目标色相，否则球变蓝了光还是橙的。
        // 灰阶图标没有目标色相：直接把 VFX 收掉，别留一圈橙色光。
        int vfx = 0;
        if (hasHue)
        {
            foreach (var (srcRel, dstRel) in new[]
            {
                ("scenes/vfx/energy/ironclad/ironclad_energy_vfx_back.tscn",  $"scenes/vfx/energy/{n.CharSlug}/{n.CharSlug}_energy_vfx_back.tscn"),
                ("scenes/vfx/energy/ironclad/ironclad_energy_vfx_front.tscn", $"scenes/vfx/energy/{n.CharSlug}/{n.CharSlug}_energy_vfx_front.tscn"),
            })
            {
                string srcFile = Path.Combine(p.Paths.VanillaProject, srcRel);
                if (!File.Exists(srcFile)) continue;
                string text = HueShiftColorsInScene(File.ReadAllText(srcFile), hue);
                ProjectFilesGen.WriteText(Path.Combine(projectRoot, dstRel), text);
                sceneText = sceneText.Replace("res://" + srcRel, "res://" + dstRel);
                vfx++;
            }
        }
        else
        {
            sceneText = HideSceneNode(sceneText, "EnergyVfxBack");
            sceneText = HideSceneNode(sceneText, "EnergyVfxFront");
        }

        // 只改色相是不够的（用户给的图标要是本来就偏橙，改完跟本体球几乎一样，看着就像「还是本体美术」）。
        // 上传了能量图标就把球本身换成这张图：Layer1 用上传的图，其余 4 层（含会自转的 2 层）隐藏。
        string orbRel = $"images/ui/combat/energy_counters/{n.CharSlug}/{n.CharSlug}_energy_orb.png";
        string orbDst = Path.Combine(projectRoot, orbRel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(orbDst)!);
        bool orbOk = PngUtil.Resize(icon, orbDst, 128, 128);
        if (!orbOk) FsSafe.Copy(icon, orbDst, overwrite: true);

        string layer1 = $"res://images/ui/combat/energy_counters/{n.CharSlug}/ironclad_orb_layer_1.png";
        if (!sceneText.Contains(layer1, StringComparison.Ordinal))
            layer1 = "res://images/ui/combat/energy_counters/ironclad/ironclad_orb_layer_1.png";
        if (sceneText.Contains(layer1, StringComparison.Ordinal))
        {
            sceneText = sceneText.Replace(layer1, "res://" + orbRel);
            sceneText = HideSceneNode(sceneText, "RotationLayers");
            sceneText = HideSceneNode(sceneText, "Layer4");
            sceneText = HideSceneNode(sceneText, "Layer5");
            FsSafe.WriteAllText(sceneDst, sceneText, ProjectFilesGen.Utf8NoBom);
            log?.Invoke(hasHue
                ? $"  左侧能量球：球体贴图换成了你上传的能量图标（128×128，本体的另外 4 层已隐藏），粒子光效按色相 {hue:0.###} 着色"
                : "  左侧能量球：球体贴图换成了你上传的能量图标（128×128，本体的另外 4 层与粒子光效已隐藏）");
            return;
        }

        FsSafe.WriteAllText(sceneDst, sceneText, ProjectFilesGen.Utf8NoBom);
        log?.Invoke(hasHue
            ? $"  左侧能量球：{done} 层贴图 + {vfx} 个粒子光效已按能量图标的颜色（色相 {hue:0.###}）重新着色"
            : "  左侧能量球：球体贴图已换成上传图标");
    }

    /// <summary>给场景文本里某个节点加一行 visible = false（节点名对不上就原样返回）。</summary>
    private static string HideSceneNode(string sceneText, string nodeName)
    {
        string header = $"[node name=\"{nodeName}\"";
        int at = sceneText.IndexOf(header, StringComparison.Ordinal);
        if (at < 0) return sceneText;
        int lineEnd = sceneText.IndexOf('\n', at);
        if (lineEnd < 0) return sceneText;
        return sceneText.Insert(lineEnd + 1, "visible = false\n");
    }

    /// <summary>把场景文本里写死的颜色（Color(...) 与 PackedColorArray(...)）转到目标色相；近灰白的不动。</summary>
    private static string HueShiftColorsInScene(string text, double targetHue)
    {
        string Shift(string nums)
        {
            var parts = nums.Split(',');
            if (parts.Length < 3) return nums;
            var vals = new double[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!double.TryParse(parts[i].Trim(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out vals[i])) return nums;

            PngUtil.RgbToHsv(Math.Clamp(vals[0], 0, 1), Math.Clamp(vals[1], 0, 1), Math.Clamp(vals[2], 0, 1),
                out _, out double s, out double v);
            if (s <= 0.08) return nums;     // 灰/白不染色
            PngUtil.HsvToRgb(targetHue, s, v, out double r, out double g, out double b);

            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.Append(r.ToString("0.####", inv)).Append(", ").Append(g.ToString("0.####", inv)).Append(", ").Append(b.ToString("0.####", inv));
            for (int i = 3; i < parts.Length; i++) sb.Append(',').Append(parts[i]);
            return sb.ToString();
        }

        // Color(r, g, b, a)
        text = System.Text.RegularExpressions.Regex.Replace(text, @"Color\(([^()]*)\)",
            m => "Color(" + Shift(m.Groups[1].Value) + ")");

        // PackedColorArray(...)：每 4 个一组
        text = System.Text.RegularExpressions.Regex.Replace(text, @"PackedColorArray\(([^()]*)\)", m =>
        {
            var vals = m.Groups[1].Value.Split(',');
            if (vals.Length % 4 != 0) return m.Value;
            var outVals = new List<string>();
            for (int i = 0; i + 3 < vals.Length; i += 4)
                outVals.Add(Shift(string.Join(",", vals.Skip(i).Take(3))));
            for (int i = 3; i < vals.Length; i += 4) outVals.Add(vals[i].Trim());
            // 重新按 每组4个 的顺序拼回去
            var sb = new System.Text.StringBuilder("PackedColorArray(");
            for (int g = 0; g < vals.Length / 4; g++)
            {
                if (g > 0) sb.Append(", ");
                sb.Append(outVals[g]).Append(", ").Append(vals[g * 4 + 3].Trim());
            }
            return sb.Append(')').ToString();
        });
        return text;
    }

    /// <summary>
    /// 多人联机宝箱房「拿取」那只手在工程里的相对路径（res:// 下）。
    ///
    /// 本体**没有**这第 5 张图：它是「布（伸手）→ 石头（拳头攥住）」两步糊出来的
    /// （<c>NHandImage.GrabRelic</c>，见 cs/TreasureGesture.cs 的说明）。
    /// 所以这张图不带 `multiplayer_hand_&lt;角色&gt;_&lt;手势&gt;` 那套命名，也不会被本体自动读到 ——
    /// 只有我们自己生成的补丁会 `GD.Load` 它。
    /// </summary>
    public static string GrabTextureRelPath(CharacterProfile p)
    {
        var n = Naming.From(p);
        return $"images/ui/hands/multiplayer_hand_{n.CharSlug}_grab.png";
    }

    /// <summary>「拿取」那只手的 res:// 路径（没上传时返回 null = 不生成补丁、保持本体表现）。</summary>
    public static string? GrabTextureResPath(CharacterProfile p) =>
        string.IsNullOrWhiteSpace(p.Art.GestureGrab) ? null : "res://" + GrabTextureRelPath(p);

    /// <summary>额外资源量自定义图标在工程里的相对路径（res:// 下）。</summary>
    public static string ExtraResourceIconRelPath(CharacterProfile p)
    {
        var n = Naming.From(p);
        return $"images/ui/combat/{n.CharSlug}_extra_resource_icon.png";
    }

    /// <summary>
    /// 「拿取」那只手：本体没有这个槽位，所以这张图**不进** <see cref="AssetMap"/>（也就不会有
    /// 「占位」这一说）—— 没上传就一个字节都不写，游戏里保持本体表现（布 → 石头）。
    /// 上传了就原样拷进 pck，由 cs/TreasureGesture.cs 那个补丁在我方角色的这一局里换上。
    /// </summary>
    private static void WriteGrabGesture(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        string? src = p.Art.GestureGrab;
        if (string.IsNullOrWhiteSpace(src)) return;
        if (!File.Exists(src))
        {
            log?.Invoke($"  [警告] 宝箱房「拿取」手势文件不存在，已跳过（游戏里保持本体表现）：{src}");
            return;
        }
        string dst = Path.Combine(projectRoot, GrabTextureRelPath(p).Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
        FsSafe.Copy(src, dst, overwrite: true);
        var (w, h) = ReadPngSize(dst, 0, 0);
        log?.Invoke($"  宝箱房「拿取」手势：已生成 {GrabTextureRelPath(p)}（{(w > 0 ? $"{w}×{h}" : "尺寸没读出来")}）"
            + "，并只在我方角色的这一局里把「攥住」那一步换成它");
    }
    /// <summary>额外资源量自定义图标的 res:// 路径（没上传时返回 null）。</summary>
    public static string? ExtraResourceIconResPath(CharacterProfile p) =>
        string.IsNullOrWhiteSpace(p.ExtraResource.Icon)
            ? null
            : "res://" + ExtraResourceIconRelPath(p);

    /// <summary>本地化文字里内联引用的资源图标（24×24，和本体 star_icon.png 同尺寸）。</summary>
    public static string ExtraResourceIconInlineRelPath(CharacterProfile p)
    {
        var n = Naming.From(p);
        return $"images/packed/sprite_fonts/{n.CharSlug}_extra_resource_icon.png";
    }

    /// <summary>文字内联版资源图标的 res:// 路径（没上传时返回 null，调用方回退到原本体星星）。</summary>
    public static string? ExtraResourceIconInlineResPath(CharacterProfile p) =>
        string.IsNullOrWhiteSpace(p.ExtraResource.Icon)
            ? null
            : "res://" + ExtraResourceIconInlineRelPath(p);

    /// <summary>
    /// 额外资源量的自定义图标：
    ///   · 计数器 / 遗物栏用的大图：原样拷进 pck（计数器是 128×128 的方框，游戏自己缩放）
    ///   · 文字里内联的小图：**必须缩成 24×24**（本体 sprite_fonts 里的 star_icon.png 就是 24×24），
    ///     否则悬停描述 / 卡牌描述里的 [img] 会按原图尺寸撑爆排版，字体被自适应缩得极小。
    /// 没上传就什么都不做，计数器继续用本体的星星图标。
    /// </summary>
    private static void WriteExtraResourceIcon(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        if (!p.ExtraResource.Enabled) return;
        string? src = p.ExtraResource.Icon;
        bool hasUserIcon = !string.IsNullOrWhiteSpace(src) && File.Exists(src);
        if (!string.IsNullOrWhiteSpace(src) && !hasUserIcon)
            log?.Invoke($"  [警告] 额外资源量图标不存在：{src}");

        // 没上传（或文件没了）时用本体的星星图标当占位：遗物栏那个格子总得有图，
        // 不给文件的话日志会报 Missing sprite 'xxx_extra_resource_relic'、格子显示紫色占位。
        if (!hasUserIcon)
        {
            string star = Path.Combine(p.Paths.VanillaProject, "images/packed/sprite_fonts/star_icon.png");
            if (!File.Exists(star))
            {
                string dir = Path.Combine(p.Paths.VanillaProject, "images/packed/sprite_fonts");
                star = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.png").FirstOrDefault() ?? "" : "";
            }
            WriteExtraResourceRelicFallback(p, projectRoot, File.Exists(star) ? star : null);
            log?.Invoke("  额外资源量图标：没上传（或文件不存在），计数器 / 遗物栏沿用本体的星星图标");
            return;
        }

        string dst = Path.Combine(projectRoot, ExtraResourceIconRelPath(p).Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
        FsSafe.Copy(src!, dst, overwrite: true);

        string inlineRel = ExtraResourceIconInlineRelPath(p);
        string inlineDst = Path.Combine(projectRoot, inlineRel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(inlineDst)!);
        if (!PngUtil.Resize(src!, inlineDst, 24, 24))
        {
            // V0.3.107：用户图标可能是 16bit / 隔行 / 调色板 PNG，极简 PngUtil 解不开。
            // 以前这里会 fallback 成「原图直接拷进 sprite_fonts」—— [img] 按原尺寸画，
            // 悬停说明里就会出现一张巨大的图标。改为 24×24 透明占位，宁可暂时没图也不能撑爆排版。
            PngUtil.WriteRgba(inlineDst, 24, 24, new byte[24 * 24 * 4]);
            log?.Invoke("  [警告] 额外资源量图标不是 8bit 非隔行 RGB/RGBA，文字内联图标已用 24×24 透明占位（计数器大图仍用原图）");
        }

        WriteExtraResourceRelicFallback(p, projectRoot, src);

        // 方图最好看（计数器是个 128×128 的方框），顺便提醒一下
        var size = PngUtil.Decode(src!);
        string hint = size is { } s && s.W != s.H ? $"，[警告] 这张图是 {s.W}×{s.H}，不是方图，建议换成方图" : "";
        string small = size is { } s2 && (s2.W != 24 || s2.H != 24) ? $"；文字里的内联图标已自动缩成 24×24（原图 {s2.W}×{s2.H}）" : "";
        log?.Invoke($"  额外资源量图标：已使用你上传的图 {Path.GetFileName(src)}{hint}{small}");
    }

    /// <summary>
    /// 「额外资源量」那个隐藏起始遗物的图标文件。
    ///
    /// 它也在遗物栏里显示，图标路径是本体规则 <c>relic_atlas.sprites/&lt;entry&gt;.tres</c>；
    /// 图集里没有这个精灵时，AtlasResourceLoader 会回退到 <c>images/relics/&lt;entry&gt;.png</c>。
    /// <b>不给这个文件</b>，遗物栏那个格子就是 missing_power（紫色占位）+ 日志里
    /// <c>Missing sprite 'xxx_extra_resource_relic'</c>（用户实测报过）。
    /// </summary>
    private static void WriteExtraResourceRelicFallback(CharacterProfile p, string projectRoot, string? src)
    {
        string relicEntry = Naming.EntryOf(Naming.From(p).ExtraResourceRelicClass).ToLowerInvariant();
        string relicDst = Path.Combine(projectRoot, "images/relics", relicEntry + ".png");
        Directory.CreateDirectory(Path.GetDirectoryName(relicDst)!);
        if (src is not null && File.Exists(src))
        {
            if (!PngUtil.Resize(src, relicDst, 128, 128))
                FsSafe.Copy(src, relicDst, overwrite: true);
        }
        else if (!PngUtil.Resize(relicDst, relicDst, 128, 128) && !File.Exists(relicDst))
        {
            WriteNeutralPng(relicDst, 128, 128);
        }
        var (rw, rh) = ReadPngSize(relicDst, 128, 128);
        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "images/atlases/relic_atlas.sprites", relicEntry + ".tres"), $"""
[gd_resource type="AtlasTexture" load_steps=2 format=3]

[ext_resource type="Texture2D" path="res://images/relics/{relicEntry}.png" id="1_relic"]

[resource]
atlas = ExtResource("1_relic")
region = Rect2(0, 0, {rw}, {rh})
""");
    }

    /// <summary>
    /// 生成出来的那几个 Power（透支能量 / 额外回合 / 下回合生效 / 临时增益）也要有图标。
    ///
    /// 走的是本体自己的**回退路径**：<c>PowerModel.PackedIconPath</c> 是
    /// <c>res://images/atlases/power_atlas.sprites/&lt;entry&gt;.tres</c>，本体的 AtlasResourceLoader
    /// 在图集里找不到这个精灵时会回退到 <c>res://images/powers/&lt;entry&gt;.png</c>；
    /// 没有这个文件就报 "Missing sprite" 并显示 missing_power（紫色占位）。
    /// <c>PowerModel.BigIcon</c>（施加 / 闪烁那张大图）本来就直接读这个路径。
    /// 所以只要把这张 PNG 放进工程，小图标和大图标就都有了 —— 不需要补丁。
    ///
    /// 图从本体 <c>images/powers/</c> 里挑一张语义最接近的：
    ///   · 透支能量 → <c>energy_next_turn_power.png</c>（本体「下回合能量」，就是同一件事）
    ///   · 额外回合 → <c>borrowed_time_power.png</c>（本体「借来的时间」，时钟那张）
    ///   · 下回合生效 / 临时增益 → 那个状态**自己**的图标（照样能一眼看出是哪个状态）
    /// 这里**不看**「用本体素材占位」那个勾选项：它是管角色立绘 / 背景的，而状态图标没有「中性占位」这种
    /// 说法（一个纯色方块还不如本体图直观）。本体里找不到那张图（没解包工程）才写中性占位图。
    /// </summary>
    /// <summary>
    /// V0.2.289（用户要求「用原版易伤/虚弱/力量/敏捷的图标，但渲成紫色」）：
    /// 把上面刚复制过来的那四张本体图标**就地染成紫色**。
    ///
    /// <para>目标文件名必须和本体一致：<c>images/powers/&lt;Id.Entry&gt;.png</c>（= slug(类名) 小写），
    /// 否则游戏里是「Missing sprite ... in power_atlas」+ 紫色占位问号。</para>
    ///
    /// <para>染色失败（格式不认识）就保持原色，不产出坏图。</para>
    /// </summary>
    private static void WritePercentPowerIcons(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        var used = PercentPowers.UsedIn(p);
        if (used.Count == 0) return;
        int tinted = 0;
        foreach (string id in used)
        {
            string cls = PercentPowers.ClassOf(id, p)!;
            string icon = PercentPowers.VanillaIconOf(id);
            string src = Path.Combine(p.Paths.VanillaProject, "images", "powers", icon + "_power.png");
            string dst = Path.Combine(projectRoot, "images", "powers", EffectCatalog.SlugFor(cls).ToLowerInvariant() + ".png");
            if (!File.Exists(src)) { log?.Invoke($"⚠ 找不到本体图标 {icon}_power.png → 这个状态图标没法染紫"); continue; }
            byte[]? bytes = PngTint.Purple(File.ReadAllBytes(src));
            if (bytes is null) { log?.Invoke($"⚠ {icon}_power.png 格式不认识 → 图标保持原色"); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.WriteAllBytes(dst, bytes);
            tinted++;
        }
        if (tinted > 0) log?.Invoke($"  百分比状态图标：{tinted} 张已染成紫色");
    }

    private static void WriteGeneratedPowerIcons(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        var n = Naming.From(p);
        var wanted = new List<(string Entry, string VanillaIcon, string Why)>();

        if (CSharpCodeGen.UsesEnergyDebt(p))
            wanted.Add((n.EnergyDebtPowerClass, "energy_next_turn_power.png", "透支能量"));
        if (CSharpCodeGen.UsesEnergyNextTurnDebt(p))
            wanted.Add((n.EnergyNextTurnDebtPowerClass, "energy_next_turn_power.png", "下回合少能量"));
        if (CSharpCodeGen.UsesTempUpgrade(p))
            // 本体没有「升级」主题的状态图，用「学习 / 掌握」这张最接近的（imitation_learning 那张书页）
            wanted.Add((n.TempUpgradePowerClass, "imitation_learning_power.png", "仅本回合升级"));
        if (CSharpCodeGen.UsesExtraTurn(p))
            wanted.Add((n.ExtraTurnPowerClass, "borrowed_time_power.png", "额外回合"));
        // V0.3.99：「战斗结束后获得卡牌奖励」的悬赏状态 —— 直接用本体「猎杀」(TheHunt) 那张状态图
        if (CSharpCodeGen.UsesPendingCardReward(p))
            wanted.Add((n.PendingCardRewardPowerClass, "the_hunt_power.png", "战斗结束后获得卡牌奖励"));

        string IconOfPower(string? powerId)
        {
            string png = EffectCatalog.SlugFor(powerId).ToLowerInvariant() + ".png";
            return File.Exists(Path.Combine(p.Paths.VanillaProject, "images", "powers", png))
                ? png
                : "energy_next_turn_power.png";     // 那个状态在本体里没有单独的图（例如自定义状态）：用能量图兜底
        }

        foreach (var e in CSharpCodeGen.CollectDelayedEffects(p))
            wanted.Add((n.DelayedPowerClass(e), IconOfPower(e.PowerId), "下回合：" + EffectCatalog.PowerName(e.PowerId)));
        foreach (var e in CSharpCodeGen.CollectTempPowerEffects(p))
            wanted.Add((n.TempPowerClass(e), IconOfPower(e.PowerId), "临时：" + EffectCatalog.PowerName(e.PowerId)));
        if (CSharpCodeGen.UsesNextTurnBlock(p))
            wanted.Add((CSharpCodeGen.NextTurnBlockPowerClass(p), "block_next_turn_power.png", "下回合格挡"));
        // 强化指定卡牌：伤害用本体「精准」那张、格挡用「敏捷」那张（就是同一件事：给某张卡加数值）
        foreach (var e in CSharpCodeGen.CollectBoostEffects(p))
            wanted.Add((n.BoostPowerClass(e),
                e.BoostStat == "Block" ? "dexterity_power.png" : "accuracy_power.png",
                "强化：" + (e.SpawnCardId ?? "?")));

        // ⚠ V0.2.185（用户实测报的「状态在血条上的显示好像有问题，没显示出来」）：
        // **自定义状态**也要走这条回退路径。
        // 以前只给上面那几个「工具自己生成的状态」写图标；用户自定义的状态只有「上传过图标」或
        // 「设过层数颜色」才进 VanillaPowerCosmetic 那张补丁表 —— 一个都没设时补丁什么都不做，
        // 于是游戏回到 PowerModel.Icon 这条**没有兜底**的路径：
        //     public Texture2D Icon => ResourceLoader.Load<Texture2D>(PackedIconPath, null, Reuse);
        // 图集里没有那个 sprite、回退 PNG 也不存在 → 落到本体的 missing_power.png（紫色问号占位）
        //（日志里就是 `Missing sprite 'white_cloak_power_frozen_monitor' in power_atlas`，
        //  一个存档一次能刷七八条 —— 状态挂上了却看不出是哪个状态）。
        // 这里按已有的「中性占位」口径补一张（和卡面 / 遗物 / 状态大图一个做法）：
        // 想换就直接上传自己的图标 —— 上传的那个优先（下面 File.Exists(dst) 那行会跳过，不会被覆盖）。
        // 本体里没有「通用状态图」这种东西（只有缺图占位），所以语义上挑不出来 —— 走中性占位。
        foreach (var cp in p.CustomPowers)
        {
            if (cp is null || !CustomPowerGen.IsActive(cp)) continue;
            wanted.Add((CustomPowerGen.EntryOf(p, cp, p.CustomPowers.IndexOf(cp)), "",
                "状态：" + (string.IsNullOrWhiteSpace(cp.Name) ? cp.ClassName : cp.Name)));
        }

        // V0.2.289（用户要求）：四个「百分比」状态 —— 图标先用本体那四张（易伤/虚弱/力量/敏捷），
        // 下面复制完之后由 WritePercentPowerIcons 就地染成紫色。
        foreach (string pctId in PercentPowers.UsedIn(p))
            wanted.Add((PercentPowers.ClassOf(pctId, p)!, PercentPowers.VanillaIconOf(pctId) + "_power.png", "百分比：" + pctId));

        int copied = 0, neutral = 0, customNeutral = 0;
        foreach (var (entry, vanillaIcon, why) in wanted.DistinctBy(w => w.Entry))
        {
            // 文件名必须是**本体的 Id.Entry**（= 类名按本体规则 slugify，带下划线）：
            // 本体找的是 res://images/powers/<Id.Entry 小写>.png，例如 sparkle_forge_energy_debt_power.png。
            // 直接用「类名小写」（sparkleforgeenergydebtpower.png）**游戏找不到** ——
            // 日志里就是 "Missing sprite 'sparkle_forge_energy_debt_power' in power_atlas" + 紫占位（用户实测）。
            string fileName = EffectCatalog.SlugFor(entry).ToLowerInvariant() + ".png";
            string dst = Path.Combine(projectRoot, "images", "powers", fileName);
            if (File.Exists(dst)) continue;                     // 用户自己的图标（自定义状态）优先，别覆盖
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);

            // 没给「用哪张本体图」= 自定义状态（本体里没有语义对得上的通用状态图）→ 直接中性占位
            string src = vanillaIcon.Length == 0
                ? ""
                : Path.Combine(p.Paths.VanillaProject, "images", "powers", vanillaIcon);
            if (src.Length > 0 && File.Exists(src))
            {
                FsSafe.Copy(src, dst, overwrite: true);
                copied++;
            }
            else
            {
                WriteNeutralPng(dst, 256, 256);
                if (src.Length == 0) customNeutral++;
                else neutral++;
            }
        }
        if (copied + neutral + customNeutral > 0)
            log?.Invoke($"  生成出来的状态的图标：{copied} 个用本体图（透支=下回合能量 / 额外回合=借来的时间 / 下回合·临时=那个状态自己的图）"
                + (neutral > 0 ? $"，{neutral} 个中性占位（本体里找不到那张图：要指定解包工程目录）" : "")
                + (customNeutral > 0 ? $"，{customNeutral} 个自定义状态用中性占位（没上传图标；想要自己的图就在「自定义状态」页上传，上传的不会被覆盖）" : "")
                + "（放 res://images/powers/<本体 Id.Entry 小写>.png，本体在图集里找不到精灵时会回退到它）");

        // 没上传图标的那些自定义状态，图集占位 .tres 也补一份（上传过图标的那条路走的是
        // WriteCustomPowerAtlasFallback，那里会写；这里补上「没上传」的情况，两条路的文件集合保持一致）。
        foreach (var cp in p.CustomPowers)
        {
            if (cp is null || !CustomPowerGen.IsActive(cp)) continue;
            if (!string.IsNullOrWhiteSpace(cp.Icon)) continue;      // 上传过图标的已经在 WriteCustomPowerAtlasFallback 里写过
            WriteCustomPowerAtlasStub(projectRoot, CustomPowerGen.EntryOf(p, cp, p.CustomPowers.IndexOf(cp)));
        }
    }

    /// <summary>
    /// 只写 res://images/atlases/power_atlas.sprites/&lt;entry&gt;.tres 这个占位（图集精灵由本体的
    /// ResourceFormatLoader 按路径解析、内容只为兼容），图片本身已经在 images/powers/&lt;entry&gt;.png 里了。
    /// </summary>
    private static void WriteCustomPowerAtlasStub(string projectRoot, string entry)
    {
        entry = entry.ToLowerInvariant();
        string png = Path.Combine(projectRoot, "images", "powers", entry + ".png");
        if (!File.Exists(png)) return;
        var (w, h) = ReadPngSize(png, 256, 256);
        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "images/atlases/power_atlas.sprites", entry + ".tres"), $"""
[gd_resource type="AtlasTexture" load_steps=2 format=3]

[ext_resource type="Texture2D" path="res://images/powers/{entry}.png" id="1_power"]

[resource]
atlas = ExtResource("1_power")
region = Rect2(0, 0, {w}, {h})
""");
    }

    /// <summary>
    /// 「本体状态改写」的自定义图标：原样拷进 pck（res://images/powers_override/&lt;状态&gt;_icon.png）。
    /// 本体状态栏那个小图标是 64×64 上下的方图，这里不强制改尺寸（游戏会自己缩放），只是不是方图时提醒一句。
    /// </summary>
    private static void WriteVanillaPowerIcons(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        foreach (var o in VanillaPowerGen.Active(p))
        {
            if (string.IsNullOrWhiteSpace(o.Icon)) continue;
            if (!File.Exists(o.Icon)) { log?.Invoke($"  [警告] 本体状态「{o.PowerId}」的图标不存在：{o.Icon}"); continue; }

            string dst = Path.Combine(projectRoot, VanillaPowerGen.IconRelPath(p, o).Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            FsSafe.Copy(o.Icon, dst, overwrite: true);

            var size = PngUtil.Decode(o.Icon);
            string hint = size is { } s && s.W != s.H ? $"，[警告] 这张图是 {s.W}×{s.H}，不是方图，建议换成方图" : "";
            log?.Invoke($"  本体状态图标：{o.PowerId} → 已使用你上传的图 {Path.GetFileName(o.Icon)}{hint}");
        }

        // 自定义状态（能力牌用）的图标：放同一个目录
        for (int i = 0; i < p.CustomPowers.Count; i++)
        {
            var cp = p.CustomPowers[i];
            if (!CustomPowerGen.IsActive(cp) || string.IsNullOrWhiteSpace(cp.Icon)) continue;
            if (!File.Exists(cp.Icon)) { log?.Invoke($"  [警告] 自定义状态「{cp.Name}」的图标不存在：{cp.Icon}"); continue; }

            string dst = Path.Combine(projectRoot, CustomPowerGen.IconRelPath(p, cp, i).Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            FsSafe.Copy(cp.Icon, dst, overwrite: true);

            // 还要放一份「本体自己会去找」的路径：res://images/powers/<状态>.png
            // 本体的 PowerModel.PackedIconPath = atlases/power_atlas.sprites/<entry>.tres，
            // AtlasResourceLoader 在图集里找不到这个精灵时会回退到 images/powers/<entry>.png；
            // 没有这个文件就会报 "Missing sprite 'xxx' in power_atlas" 并显示 missing_power（紫色占位）。
            // PowerModel.BigIcon（施加/闪烁特效那张大图）本来就直接读 images/powers/<entry>.png，也一起有了。
            WriteCustomPowerAtlasFallback(p, cp, i, projectRoot);

            var size = PngUtil.Decode(cp.Icon);
            string hint = size is { } s && s.W != s.H ? $"，[警告] 这张图是 {s.W}×{s.H}，不是方图，建议换成方图" : "";
            log?.Invoke($"  自定义状态图标：{cp.Name} → 已使用你上传的图 {Path.GetFileName(cp.Icon)}{hint}");
        }
    }

    /// <summary>
    /// 自定义状态图标再放一份到 res://images/powers/&lt;状态&gt;.png：
    /// 这是本体 AtlasResourceLoader 给 power_atlas 准备的「回退路径」（GetPowerFallbackPath），
    /// 也是 PowerModel.BigIcon 直接读的路径。只放 powers_override/ 那份的话，
    /// 凡是绕过 PowerModel.Icon 直接按路径取图的地方都会报 Missing sprite 并显示紫色占位图。
    /// </summary>
    private static void WriteCustomPowerAtlasFallback(CharacterProfile p, CustomPowerSpec cp, int index, string projectRoot)
    {
        string entry = CustomPowerGen.EntryOf(p, cp, index).ToLowerInvariant();
        string dst = Path.Combine(projectRoot, "images/powers", entry + ".png");
        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
        FsSafe.Copy(cp.Icon, dst, overwrite: true);
        var (w, h) = ReadPngSize(dst, 64, 64);

        // 图集精灵占位文件（本体用 ResourceFormatLoader 接管 .sprites/*.tres，内容按路径解析，这里只为兼容）
        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "images/atlases/power_atlas.sprites", entry + ".tres"), $"""
[gd_resource type="AtlasTexture" load_steps=2 format=3]

[ext_resource type="Texture2D" path="res://images/powers/{entry}.png" id="1_power"]

[resource]
atlas = ExtResource("1_power")
region = Rect2(0, 0, {w}, {h})
""");
    }

    /// <summary>一条「由我们自己供给」的图集精灵（本体 AtlasManager 里的精灵表不会有它）。</summary>
    public readonly record struct AtlasSpriteEntry(string Atlas, string Sprite, string TexturePath, int X, int Y, int W, int H);

    /// <summary>
    /// 能量图标（卡面费用 / 能量悬停提示那个）的图片来源：本体 ui_atlas 里的能量精灵是 74×74。
    /// 三种情况（和 <see cref="WriteEnergyIcon"/> 写出来的文件一一对应）：
    ///   · 上传了图标   → 我们自己的图集页 <c>&lt;color&gt;_energy_page_0.png</c>（缩成 74×74）
    ///   · 用本体素材占位 → 直接引用本体 ui_atlas_0.png 里铁甲战士那一块（1440,1948,74,74）
    ///   · 中性占位     → 我们自己的 <c>&lt;color&gt;_neutral_atlas_0.png</c>
    /// </summary>
    public static AtlasSpriteEntry EnergySpriteEntry(CharacterProfile p)
    {
        var n = Naming.From(p);
        bool userIcon = !string.IsNullOrWhiteSpace(p.Art.EnergyIcon) && File.Exists(p.Art.EnergyIcon);
        bool neutral = !userIcon && !p.Art.UseVanillaPlaceholders;
        string tex = neutral ? $"res://images/atlases/{n.EnergyColor}_neutral_atlas_0.png"
            : userIcon ? $"res://images/atlases/{n.EnergyColor}_energy_page_0.png"
            : "res://images/atlases/ui_atlas_0.png";
        return new AtlasSpriteEntry("ui_atlas", $"card/energy_{n.EnergyColor}", tex,
            userIcon || neutral ? 0 : 1440, userIcon || neutral ? 0 : 1948, 74, 74);
    }

    /// <summary>
    /// 本模组需要「自己供给」的全部图集精灵：能量图标 1 条 + 每支药水 2 条（普通 / 描边）。
    /// 必须在美术生成**之后**调用（药水图标的区域要按刚写出来的 PNG 实际尺寸算）。
    /// </summary>
    public static IReadOnlyList<AtlasSpriteEntry> AtlasSpriteEntries(CharacterProfile p, string projectRoot)
    {
        var n = Naming.From(p);
        var list = new List<AtlasSpriteEntry> { EnergySpriteEntry(p) };
        for (int i = 0; i < p.Potions.Count; i++)
        {
            string entry = Naming.EntryOf(n.PotionClassName(p.Potions[i], i)).ToLowerInvariant();
            string bigRel = $"images/potions/large/{entry}.png";
            string outlineRel = $"images/potions/large/{entry}_outline.png";
            var (w, h) = ReadPngSize(Path.Combine(projectRoot, bigRel.Replace('/', Path.DirectorySeparatorChar)), 77, 78);
            var (ow, oh) = ReadPngSize(Path.Combine(projectRoot, outlineRel.Replace('/', Path.DirectorySeparatorChar)), w, h);
            list.Add(new AtlasSpriteEntry("potion_atlas", entry, "res://" + bigRel, 0, 0, w, h));
            list.Add(new AtlasSpriteEntry("potion_outline_atlas", entry, "res://" + outlineRel, 0, 0, ow, oh));
        }
        return list;
    }

    /// <summary>
    /// 「图集精灵由我们自己供给」的补丁。
    ///
    /// 为什么需要它（用户实测）：本体查能量图标 / 药水图标是
    /// <c>AtlasResourceLoader</c> → <c>AtlasManager.GetSprite(atlas, sprite)</c>，
    /// 而精灵名只存在于图集的 <c>.tpsheet</c> 里 —— 每个模组各带一份 <c>ui_atlas.tpsheet</c> 时，
    /// 同一个路径只会生效一份（后挂载的 pck 盖掉前面的），于是另一个角色的能量图标变成
    /// <c>Missing sprite 'card/energy_xxx' in ui_atlas</c>，游戏里图标直接消失
    ///（<c>ui_atlas</c> 在图集加载器里**没有**回退路径，找不到就是没有）。
    ///
    /// 所以生成时不再写任何 tpsheet，改成在运行时给 AtlasManager 挂前后缀：
    /// 我们自己的精灵直接返回我们自己的纹理 —— 文件名每个模组唯一，永远不会互相覆盖。
    ///
    /// <b>写这个文件必须注意两件事（都踩过）</b>：
    ///   ① <c>[HarmonyPatch]</c> 必须写在**类上**（类级注解）。写在方法上时
    ///      <c>PatchAll</c> 会**静默跳过**整个类 —— 模组加载日志一切正常、补丁却完全没生效
    ///      （实测：方法级注解的补丁不会被打上，且不报任何错）。
    ///   ② 参数用 <c>__args</c> 拿，不依赖本体方法的形参名字（名字对不上会静默失效）。
    /// </summary>
    public static string AtlasSpritePatchSource(CharacterProfile p, string projectRoot)
    {
        var n = Naming.From(p);
        var entries = AtlasSpriteEntries(p, projectRoot);
        var w = new CodeWriter();
        w.Line("// <auto-generated> 能量 / 药水图标：由本模组自己的图直接供给 AtlasManager（不改本体的图集精灵表） </auto-generated>")
         .Line($"namespace {n.Namespace};")
         .Line()
         .Line("/// <summary>")
         .Line("/// 本体查图集精灵走 AtlasManager.GetSprite / HasSprite。")
         .Line("/// 如果去改本体的 ui_atlas.tpsheet：每个模组各带一份、同路径只能生效一份，")
         .Line("/// 同时装两个自建角色时其中一个的能量图标就会 Missing sprite（用户实测）。")
         .Line("/// 所以这里把「我们自己的精灵」在内存里直接供给本体，纹理用各自模组独有的文件。")
         .Line("///")
         .Line("/// 注意：[HarmonyPatch] 一律写在**类上**（写在方法上 PatchAll 会静默跳过整个类）。")
         .Line("/// </summary>")
         .Open($"internal static class {n.AtlasSpritePatchClass}")
         .Line("// (图集, 精灵) → (纹理路径, 区域)。键就是图集精灵表里的 filename（本体查的时候会去掉 .png）")
         .Line("private static readonly Dictionary<(string Atlas, string Sprite), (string Path, Rect2 Region)> Table = new()")
         .Line("{");
        foreach (var e in entries)
            w.Line($"    [({Lit.Str(e.Atlas)}, {Lit.Str(e.Sprite)})] = ({Lit.Str(e.TexturePath)}, new Rect2({e.X}, {e.Y}, {e.W}, {e.H})),");
        w.Line("};")
         .Line()
         .Line("private static readonly Dictionary<(string Atlas, string Sprite), AtlasTexture> Cache = new();")
         .Line()
         .Line("/// <summary>本体问的这两个参数就是 (图集名, 精灵名)；不是我们表里的就返回 false，交回本体。</summary>")
         .Open("internal static bool TryGet(object[] args, out AtlasTexture? texture)")
         .Line("texture = null;")
         .Line("if (args is not { Length: >= 2 } || args[0] is not string atlasName || args[1] is not string spriteName) return false;")
         .Line("string sprite = spriteName.EndsWith(\".png\", StringComparison.OrdinalIgnoreCase) ? spriteName[..^4] : spriteName;")
         .Line("if (!Table.TryGetValue((atlasName, sprite), out var e)) return false;")
         .Open("lock (Cache)")
         .Open("if (Cache.TryGetValue((atlasName, sprite), out AtlasTexture? cached) && GodotObject.IsInstanceValid(cached))")
         .Line("texture = cached;")
         .Line("return true;")
         .Close()
         .Line("Texture2D? tex = ResourceLoader.Load<Texture2D>(e.Path, null, ResourceLoader.CacheMode.Reuse);")
         .Line("if (tex is null) return false;   // 自己的图没打进 pck：交回本体（至少不会崩）")
         .Line("var made = new AtlasTexture { Atlas = tex, Region = e.Region };")
         .Line("Cache[(atlasName, sprite)] = made;")
         .Line("texture = made;")
         .Line("return true;")
         .Close()
         .Close()
         .Close()
         .Line()
         .Line("/// <summary>_Exists 走的是 HasSprite：不拦这一下，本体连 _Load 都不会调用。</summary>")
         .Line("[HarmonyLib.HarmonyPatch(typeof(MegaCrit.Sts2.Core.Assets.AtlasManager), nameof(MegaCrit.Sts2.Core.Assets.AtlasManager.HasSprite))]")
         .Open($"internal static class {n.AtlasSpritePatchClass}ExistsPatch")
         .Line("[HarmonyLib.HarmonyPrefix]")
         .Open("private static bool Prefix(object[] __args, ref bool __result)")
         .Line($"if (!{n.AtlasSpritePatchClass}.TryGet(__args, out _)) return true;   // 不是我们的精灵：交回本体")
         .Line("__result = true;")
         .Line("return false;")
         .Close()
         .Close()
         .Line()
         .Line("/// <summary>真正取精灵：命中我们自己的表就直接返回我们自己的纹理。</summary>")
         .Line("[HarmonyLib.HarmonyPatch(typeof(MegaCrit.Sts2.Core.Assets.AtlasManager), nameof(MegaCrit.Sts2.Core.Assets.AtlasManager.GetSprite))]")
         .Open($"internal static class {n.AtlasSpritePatchClass}LoadPatch")
         .Line("[HarmonyLib.HarmonyPrefix]")
         .Open("private static bool Prefix(object[] __args, ref AtlasTexture? __result)")
         .Line($"if (!{n.AtlasSpritePatchClass}.TryGet(__args, out AtlasTexture? texture)) return true;   // 不是我们的精灵：交回本体")
         .Line("__result = texture;")
         .Line("return false;")
         .Close()
         .Close();
        return w.ToString();
    }

    private static void WriteEnergyIcon(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        var n = Naming.From(p);
        bool userIcon = !string.IsNullOrWhiteSpace(p.Art.EnergyIcon) && File.Exists(p.Art.EnergyIcon);
        bool neutral = !userIcon && !p.Art.UseVanillaPlaceholders;
        var sprite = EnergySpriteEntry(p);

        // 74×74 的那张图（卡面费用 / 悬停提示用）。
        // **不再**去改本体的 ui_atlas.tpsheet：那份表每个模组各带一份、同路径只有一个能生效，
        // 两个自建角色一起装就会有一个的能量图标消失（用户实测）。现在由生成的
        // AtlasSpritePatch 直接把这张图供给本体（见 AtlasSpritePatchSource）。
        if (neutral)
        {
            WriteNeutralPng(Path.Combine(projectRoot, "images/atlases", $"{n.EnergyColor}_neutral_atlas_0.png"), 74, 74);
        }
        else if (userIcon)
        {
            // 本体这张精灵就是 74×74：原样塞大图会让卡面上的能量图标尺寸失控（描述 / 布局一起变形）
            string pagePath = Path.Combine(projectRoot, "images/atlases", $"{n.EnergyColor}_energy_page_0.png");
            Directory.CreateDirectory(Path.GetDirectoryName(pagePath)!);
            if (!PngUtil.Resize(p.Art.EnergyIcon!, pagePath, 74, 74))
                FsSafe.Copy(p.Art.EnergyIcon!, pagePath, overwrite: true);
            log?.Invoke($"  能量图标：用上传的图片缩成 74×74 存成自己的图集页 {Path.GetFileName(pagePath)}（文字内联图标另存 24×24）");
        }
        // 用本体素材占位时不写自己的页：直接引用本体的 ui_atlas_0.png（铁甲战士那一块）

        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "images/atlases/ui_atlas.sprites/card", $"energy_{n.EnergyColor}.tres"), $"""
[gd_resource type="AtlasTexture" load_steps=2 format=3]

[ext_resource type="Texture2D" path="{sprite.TexturePath}" id="1_ui"]

[resource]
atlas = ExtResource("1_ui")
region = Rect2({sprite.X}, {sprite.Y}, {sprite.W}, {sprite.H})
""");

        string dst = Path.Combine(projectRoot, "images/packed/sprite_fonts", $"{n.EnergyColor}_energy_icon.png");
        string? user = userIcon ? p.Art.EnergyIcon : null;
        string? src = user ?? (p.Art.UseVanillaPlaceholders
            ? Path.Combine(p.Paths.VanillaProject, "images/packed/sprite_fonts/ironclad_energy_icon.png")
            : null);
        if (src is not null && File.Exists(src))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            // 这个文件是卡牌描述里 [img] 内联引用的图标，本体是 24×24（内联图按原图尺寸画）。
            // 上传的大图（比如 512×512）必须缩到 24×24，否则会把卡牌描述撑爆、
            // 游戏的自适应字号就把整段描述缩成蚂蚁字（用户报过「大奖」那张牌）。
            if (!PngUtil.Resize(src, dst, 24, 24))
                FsSafe.Copy(src, dst, overwrite: true);
        }
        else
        {
            WriteNeutralPng(dst, 24, 24);   // 中性占位（本体 sprite_font 版就是 24×24）
        }
    }

    private static void WriteTransitionMaterial(CharacterProfile p, string projectRoot)
    {
        var n = Naming.From(p);
        ProjectFilesGen.WriteText(Path.Combine(projectRoot, "materials/transitions", $"{n.CharSlug}_transition_mat.tres"), $$"""
[gd_resource type="ShaderMaterial" load_steps=3 format=3]

[ext_resource type="Texture2D" path="res://images/ui/transitions/{{n.CharSlug}}_transition.png" id="1_trans"]

[sub_resource type="Shader" id="Shader_forge"]
code = "shader_type canvas_item;

uniform sampler2D transitionTex;
uniform float threshold : hint_range(0,1);

void fragment() {
    float falloff = 1.0 - texture(transitionTex, UV).r;
    float remap  = mix(-0.1, 1.1, threshold);
    falloff = step(falloff, remap);
    COLOR.a = falloff;
}
"

[resource]
resource_local_to_scene = true
shader = SubResource("Shader_forge")
shader_parameter/threshold = 0.332
shader_parameter/transitionTex = ExtResource("1_trans")
""");
    }

    /// <summary>
    /// 「卡面缩小档」的候选（界面下拉框 + <see cref="Profile.ArtSpec.CardArtShrink"/> 的合法值）。
    /// 空字符串 = 原样拷贝（默认，老行为逐字不变）。
    /// </summary>
    public static IReadOnlyList<(string Id, string Label)> CardArtShrinkModes { get; } = new[]
    {
        ("", "原样拷贝（不缩）"),
        ("2x", "缩到显示尺寸的 2 倍（500×380，推荐）"),
        ("1x", "缩到显示尺寸（250×190，1080p 满屏最锐利）"),
        ("4x", "缩到显示尺寸的 4 倍（1000×760，本体素材口径）"),
    };

    /// <summary>
    /// 卡面在游戏里**实际画出来多大**（游戏单位）：普通卡 <c>card.tscn</c> 的 <c>%Portrait</c> 是 250×190；
    /// 先古卡 <c>%AncientPortrait</c> 是 598×842 但节点 <c>scale = 0.5</c> ⇒ 299×421。
    /// 本体素材：普通卡给 1000×760（= 4×）、先古卡给 606×852（≈ 2×）。
    /// </summary>
    public static (int W, int H) CardFaceDisplaySize(bool ancient) => ancient ? (299, 421) : (250, 190);

    /// <summary>
    /// 生效的缩小档：<c>""</c> = 原样；<c>"1x"</c> / <c>"2x"</c> / <c>"4x"</c> = 缩到显示尺寸的 N 倍。
    /// 老存档的 <see cref="Profile.ArtSpec.FitCardArtToFrame"/>=true（V0.2.228 那个勾选框，缩到 1000×760）
    /// 按 <c>2x</c> 处理 —— 实测 4× 和「不缩」完全等价（探针 imgcmp：RMSE 3.42 vs 3.42，等于那个勾选框没有可见作用）。
    /// </summary>
    public static string EffectiveCardArtShrink(Profile.ArtSpec art)
    {
        string mode = (art.CardArtShrink ?? "").Trim().ToLowerInvariant();
        if (mode is "1x" or "2x" or "4x") return mode;
        return art.FitCardArtToFrame ? "2x" : "";
    }

    /// <summary>
    /// 把「比目标尺寸大」的卡面缩到目标尺寸（V0.2.229）。
    ///
    /// 目标 = 游戏实际绘制尺寸 × 倍率（见 <see cref="CardFaceDisplaySize"/> / <see cref="EffectiveCardArtShrink"/>）。
    /// 目标和游戏一致（TextureRect 是 <c>KEEP_ASPECT_CENTERED</c>，先古卡节点还带 0.5 缩放）：
    /// 按 <c>scale = max(targetW/w, targetH/h)</c> 算（保持比例、至少盖满目标那一块），
    /// 用 <see cref="PngUtil.Resize"/> 的面积平均（alpha 加权，不是最近邻）。**只缩不放大**。
    /// 缩不了（不是 8bit RGB/RGBA PNG）就保持原样并在日志里说明，不影响生成。
    /// </summary>
    private static void ShrinkCardArt(string pngPath, (int W, int H) target, string entry, Action<string>? log)
    {
        try
        {
            if (PngUtil.Decode(pngPath) is not { } img) return;
            var (w, h) = (img.W, img.H);
            if (w <= 0 || h <= 0 || target.W <= 0 || target.H <= 0) return;
            if (w <= target.W && h <= target.H) return;          // 不比目标大就不动（绝不上采样）
            double scale = Math.Max((double)target.W / w, (double)target.H / h);
            int nw = Math.Max(1, (int)Math.Round(w * scale, MidpointRounding.AwayFromZero));
            int nh = Math.Max(1, (int)Math.Round(h * scale, MidpointRounding.AwayFromZero));
            if (nw == w && nh == h) return;
            if (!PngUtil.Resize(pngPath, pngPath, nw, nh))
            {
                log?.Invoke($"  [提示] 卡面 {entry} 缩不了（不是 8bit RGB/RGBA PNG），按原图 {w}×{h} 拷进工程");
                return;
            }
            log?.Invoke($"  卡面 {entry}：{w}×{h} → {nw}×{nh}"
                + $"（缩到游戏显示尺寸 {target.W}×{target.H} 内，面积平均，原图不动）");
        }
        catch (Exception ex)
        {
            // 缩不了就用原图 —— 生成不能因为这个失败
            log?.Invoke($"  [提示] 卡面 {entry} 缩小失败（{ex.Message}），按原图拷进工程");
        }
    }

    private static void WriteCardPortraits(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        var n = Naming.From(p);
        string placeholder = Path.Combine(p.Paths.VanillaProject, "images/packed/card_portraits/ironclad/strike_ironclad.png");
        if (!File.Exists(placeholder))
            placeholder = Path.Combine(p.Paths.VanillaProject, "images/packed/card_portraits/ironclad/bash.png");
        // 先古卡的卡面框是**竖的**：本体的先古卡素材都是 606×852（节点 %AncientPortrait 是 598×842，
        // 而且游戏里直接拉满、不保持比例）。拿 1000×760 的横图去占位会被拉成一坨，所以先古卡单独占位。
        string ancientPlaceholder = Path.Combine(p.Paths.VanillaProject, "images/packed/card_portraits/ancient_beta.png");

        // 卡面素材目录跟**模型所在的卡池**走（Pool.Title）—— 诅咒 / 先古卡也在你自己的卡池里，
        // 所以它们的卡面同样放 images/packed/card_portraits/<你的角色>/ 下
        // （诅咒的 VisualCardPool 只是让卡框显示成本体的灰色，不影响素材路径）。
        foreach (var c in p.AllCards)
        {
            // 本体卡引用（打击 / 防御）：卡面用本体自己的图，不用我们生成占位图
            if (c.IsVanillaCard) continue;
            bool ancient = c.IsAncientCard;
            (int W, int H) size = ancient ? (606, 852) : (1000, 760);
            string cls = n.CardClassName(p, c);
            string entry = Naming.EntryOf(cls).ToLowerInvariant();
            // ⚠ 卡面素材目录跟**卡所在的那个池**走（本体 CardModel.PortraitPngPath / PortraitPath 用的就是
            // `Pool.Title.ToLowerInvariant()`）—— 而**无色卡**的模型是靠
            // `ModHelper.AddModelToPool<ColorlessCardPool, T>()` 登记进**本体的无色卡池**的
            //（见 PatchesGen；工具也特意没把它放进我们自己的池，所以 CardModel.Pool 只会解析到无色池），
            // 那个池的 Title 是 `colorless`。
            // 以前这里一律写到我们自己的池目录里 → 无色卡在游戏里按 `card_portraits/colorless/<entry>.png`
            // 去找，找不到就是「卡面丢失」（用户报的）。
            // V0.3.290（用户更正）：衍生卡登记进本体的衍生池 TokenCardPool（Title = "token"），
            // 所以卡面 / atlas 也必须写到 token/ 下去（无论有没有同时勾「无色卡」）。
            // 普通无色卡仍走 ColorlessCardPool（Title = "colorless"）；其余自有卡走本角色池。
            // 否则 CardModel.Pool.Title 与素材目录对不上，卡面又丢。
            string poolTitle = c.UsesDerivedPool ? "token" : (c.UsesColorlessPool ? "colorless" : n.PoolTitle);
            string pngDst = Path.Combine(projectRoot, "images/packed/card_portraits", poolTitle, entry + ".png");
            string tresDst = Path.Combine(projectRoot, "images/atlases/card_atlas.sprites", poolTitle, entry + ".tres");

            string? userArt = p.Art.CardPortraits.TryGetValue(cls, out string? up) ? up : null;
            Directory.CreateDirectory(Path.GetDirectoryName(pngDst)!);
            string? vanillaPlaceholder = ancient && File.Exists(ancientPlaceholder) ? ancientPlaceholder : placeholder;
            if (!string.IsNullOrWhiteSpace(userArt) && File.Exists(userArt))
            {
                FsSafe.Copy(userArt, pngDst, overwrite: true);
                // V0.2.229（V0.2.228 那个「缩到 1000×760」的勾选框实测**和没缩一样**）：
                // 工具本身是原样拷贝、不压缩；卡面在游戏里只画 250×190（先古 299×421），而且没有 mipmap，
                // 引擎双线性缩小 4 倍时 16 个纹素只采样 4 个 → 细节直接丢。预缩到「显示尺寸 × N」才真的有效：
                // 2× 时引擎刚好用满 4 个纹素（实测 RMSE 0.27 vs 直接缩 3.42）。默认不缩 = 逐字老行为。
                string shrink = EffectiveCardArtShrink(p.Art);
                if (shrink.Length > 0)
                {
                    var display = CardFaceDisplaySize(ancient);
                    int mult = shrink == "1x" ? 1 : shrink == "4x" ? 4 : 2;
                    ShrinkCardArt(pngDst, (display.W * mult, display.H * mult), entry, log);
                }
            }
            else if (p.Art.UseVanillaPlaceholders && File.Exists(vanillaPlaceholder))
            {
                FsSafe.Copy(vanillaPlaceholder, pngDst, overwrite: true);
            }
            else
            {
                WriteNeutralPng(pngDst, size.W, size.H);   // 中性占位卡面（先古卡是竖的）
            }

            var (w, h) = ReadPngSize(pngDst, size.W, size.H);
            ProjectFilesGen.WriteText(tresDst, $"""
[gd_resource type="AtlasTexture" load_steps=2 format=3]

[ext_resource type="Texture2D" path="res://images/packed/card_portraits/{poolTitle}/{entry}.png" id="1_card"]

[resource]
atlas = ExtResource("1_card")
region = Rect2(0, 0, {w}, {h})
""");
        }
    }

    /// <summary>
    /// 图集精灵表来自 .tpsheet（TexturePacker JSON）；xxx.sprites/*.tres 只是占位。
    /// 让自己命名的能量图标生效就必须往 tpsheet 里加一条 sprite（否则报 Missing sprite）。
    /// </summary>
    private static void PatchUiAtlasSheet(CharacterProfile p, string projectRoot, Action<string>? log)
    {
        var n = Naming.From(p);
        string src = Path.Combine(p.Paths.VanillaProject, "images/atlases/ui_atlas.tpsheet");
        if (!File.Exists(src)) { log?.Invoke("  [警告] 找不到 ui_atlas.tpsheet，能量图标可能显示为占位图"); return; }

        var node = JsonNode.Parse(File.ReadAllText(src))!;
        var textures = node["textures"]!.AsArray();
        string spriteName = $"card/energy_{n.EnergyColor}.png";
        string outPath = Path.Combine(projectRoot, "images/atlases/ui_atlas.tpsheet");

        foreach (var tex in textures)
            foreach (var sprite in tex!["sprites"]!.AsArray())
                if (string.Equals((string?)sprite!["filename"], spriteName, StringComparison.Ordinal))
                {
                    ProjectFilesGen.WriteText(outPath, node.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
                    return;
                }

        string? userIcon = p.Art.EnergyIcon;
        if (!string.IsNullOrWhiteSpace(userIcon) && File.Exists(userIcon))
        {
            // 本体这张精灵就是 74×74：原样塞大图会让卡面上的能量图标尺寸失控（描述 / 布局一起变形）
            string pageName = $"{n.EnergyColor}_energy_page_0.png";
            string pagePath = Path.Combine(projectRoot, "images/atlases", pageName);
            Directory.CreateDirectory(Path.GetDirectoryName(pagePath)!);
            if (!PngUtil.Resize(userIcon, pagePath, 74, 74))
                FsSafe.Copy(userIcon, pagePath, overwrite: true);
            int w = 74, h = 74;
            textures.Add(new JsonObject
            {
                ["image"] = pageName,
                ["size"] = new JsonObject { ["w"] = w, ["h"] = h },
                ["sprites"] = new JsonArray(new JsonObject
                {
                    ["filename"] = spriteName,
                    ["region"] = new JsonObject { ["x"] = 0, ["y"] = 0, ["w"] = w, ["h"] = h },
                    ["margin"] = new JsonObject { ["x"] = 0, ["y"] = 0, ["w"] = 0, ["h"] = 0 },
                }),
            });
            log?.Invoke($"  能量图标：用上传的图片缩成 74×74 新建了图集页 {pageName}（文字内联图标另存 24×24）");
        }
        else
        {
            bool done = false;
            foreach (var tex in textures)
            {
                foreach (var sprite in tex!["sprites"]!.AsArray())
                {
                    if (string.Equals((string?)sprite!["filename"], "card/energy_ironclad.png", StringComparison.Ordinal))
                    {
                        var clone = sprite.DeepClone().AsObject();
                        clone["filename"] = spriteName;
                        tex["sprites"]!.AsArray().Add(clone);
                        done = true;
                        break;
                    }
                }
                if (done) break;
            }
            if (!done) log?.Invoke("  [警告] tpsheet 里找不到 card/energy_ironclad.png，能量图标可能异常");
        }

        ProjectFilesGen.WriteText(outPath, node.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>写一张中性占位 PNG（纯色 + 深色边框），不含任何本体素材。</summary>
    public static void WriteNeutralPng(string path, int width, int height,
        byte r = 0x3A, byte g = 0x4A, byte b = 0x6A)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        width = Math.Max(1, width);
        height = Math.Max(1, height);

        // 原始扫描线：每行 1 字节 filter(0) + RGBA
        var raw = new byte[(width * 4 + 1) * height];
        int p = 0;
        for (int y = 0; y < height; y++)
        {
            raw[p++] = 0;
            for (int x = 0; x < width; x++)
            {
                bool edge = x < 2 || y < 2 || x >= width - 2 || y >= height - 2;
                raw[p++] = edge ? (byte)0x8A : r;
                raw[p++] = edge ? (byte)0x9A : g;
                raw[p++] = edge ? (byte)0xC0 : b;
                raw[p++] = 0xFF;
            }
        }

        byte[] idat;
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                z.Write(raw, 0, raw.Length);
            idat = ms.ToArray();
        }

        var ihdr = new byte[13];
        WriteBe(ihdr, 0, width);
        WriteBe(ihdr, 4, height);
        ihdr[8] = 8;    // bit depth
        ihdr[9] = 6;    // color type: RGBA
        ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;

        using var fs = FsSafe.Create(path);
        fs.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        WritePngChunk(fs, "IHDR", ihdr);
        WritePngChunk(fs, "IDAT", idat);
        WritePngChunk(fs, "IEND", []);
    }

    private static void WriteBe(byte[] buf, int offset, int value)
    {
        buf[offset] = (byte)(value >> 24);
        buf[offset + 1] = (byte)(value >> 16);
        buf[offset + 2] = (byte)(value >> 8);
        buf[offset + 3] = (byte)value;
    }

    private static void WritePngChunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        WriteBe(len, 0, data.Length);
        s.Write(len);
        byte[] typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        s.Write(data);

        uint crc = 0xFFFFFFFF;
        foreach (byte b in typeBytes) crc = Crc32Step(crc, b);
        foreach (byte b in data) crc = Crc32Step(crc, b);
        crc ^= 0xFFFFFFFF;
        var crcBytes = new byte[4];
        WriteBe(crcBytes, 0, unchecked((int)crc));
        s.Write(crcBytes);
    }

    private static readonly uint[] _crcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }

    private static uint Crc32Step(uint crc, byte b) => _crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);

    /// <summary>读 PNG 尺寸（只解析 IHDR）。</summary>
    public static (int Width, int Height) ReadPngSize(string path, int fallbackW, int fallbackH)
    {
        try
        {
            byte[] head = new byte[24];
            using var fs = File.OpenRead(path);
            if (fs.Read(head, 0, 24) < 24) return (fallbackW, fallbackH);
            if (head[0] != 0x89 || head[1] != 0x50) return (fallbackW, fallbackH);
            int w = (head[16] << 24) | (head[17] << 16) | (head[18] << 8) | head[19];
            int h = (head[20] << 24) | (head[21] << 16) | (head[22] << 8) | head[23];
            return (w > 0 ? w : fallbackW, h > 0 ? h : fallbackH);
        }
        catch { return (fallbackW, fallbackH); }
    }

    /// <summary>
    /// V0.3.273：按玩家在角色页填的 6 位 RRGGBB 给 <c>card_trail_{slug}.tscn</c> 重着色。
    /// 只改场景里真正带色的 <c>modulate = Color(...)</c> 和 <c>colors = PackedColorArray(...)</c>：
    /// 保留原场景每个色阶的明度 / 饱和度比例与 alpha，把色相转到目标颜色。
    /// 原场景里的白色 / 灰色渐变（饱和度 0）不染，否则外层光晕 / 透明端点会被染脏。
    /// 非法 / 空白颜色直接原样返回（校验器会在生成前报错）。
    /// </summary>
    public static string RecolorCardTrailScene(string scene, string? hexColor)
    {
        string hex = CardColorSpec.NormalizeHex(hexColor);
        if (hex.Length != 6) return scene;
        double targetR = Convert.ToInt32(hex[..2], 16) / 255.0;
        double targetG = Convert.ToInt32(hex[2..4], 16) / 255.0;
        double targetB = Convert.ToInt32(hex[4..6], 16) / 255.0;
        var target = RgbToHsv(targetR, targetG, targetB);
        const System.Globalization.NumberStyles numStyle = System.Globalization.NumberStyles.Float;
        var inv = System.Globalization.CultureInfo.InvariantCulture;

        string F(double v) => v.ToString("0.######", inv);
        bool TryRead(string[] parts, int offset, out double r, out double g, out double b, out double a)
        {
            r = g = b = a = 0;
            return parts.Length > offset + 3
                && double.TryParse(parts[offset].Trim(), numStyle, inv, out r)
                && double.TryParse(parts[offset + 1].Trim(), numStyle, inv, out g)
                && double.TryParse(parts[offset + 2].Trim(), numStyle, inv, out b)
                && double.TryParse(parts[offset + 3].Trim(), numStyle, inv, out a);
        }
        string Shift(double r, double g, double b)
        {
            var src = RgbToHsv(r, g, b);
            if (src.S <= 0.000001) return $"{F(r)}, {F(g)}, {F(b)}";
            var dst = HsvToRgb(target.H, src.S * target.S, src.V * target.V);
            return $"{F(dst.R)}, {F(dst.G)}, {F(dst.B)}";
        }

        string[] lines = scene.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string trimmed = lines[i].TrimStart(' ', '\t');
            bool colorTuple = trimmed.StartsWith("modulate = Color(", StringComparison.Ordinal);
            bool colorArray = trimmed.StartsWith("colors = PackedColorArray(", StringComparison.Ordinal);
            if (!colorTuple && !colorArray) continue;
            string marker = colorTuple ? "Color(" : "PackedColorArray(";
            int start = lines[i].IndexOf(marker, StringComparison.Ordinal);
            if (start < 0) continue;
            start += marker.Length;
            int end = lines[i].IndexOf(')', start);
            if (end < 0) continue;
            string[] parts = lines[i][start..end].Split(',');
            if (colorTuple)
            {
                if (!TryRead(parts, 0, out double r, out double g, out double b, out double a)) continue;
                lines[i] = lines[i][..start] + Shift(r, g, b) + ", " + F(a) + lines[i][end..];
            }
            else
            {
                var outParts = new List<string>();
                for (int p = 0; p + 3 < parts.Length; p += 4)
                {
                    if (!TryRead(parts, p, out double r, out double g, out double b, out double a))
                    {
                        outParts.AddRange(parts.Skip(p).Select(x => x.Trim()));
                        break;
                    }
                    outParts.Add(Shift(r, g, b));
                    outParts.Add(F(a));
                }
                lines[i] = lines[i][..start] + string.Join(", ", outParts) + lines[i][end..];
            }
        }
        return string.Join("\n", lines);
    }

    private static (double H, double S, double V) RgbToHsv(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double d = max - min;
        double h = 0;
        if (d > 0.0000001)
        {
            if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * (((b - r) / d) + 2);
            else h = 60 * (((r - g) / d) + 4);
            if (h < 0) h += 360;
        }
        return (h, max <= 0 ? 0 : d / max, max);
    }

    private static (double R, double G, double B) HsvToRgb(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60) % 2 - 1));
        double m = v - c;
        double r, g, b;
        if (h < 60) (r, g, b) = (c, x, 0);
        else if (h < 120) (r, g, b) = (x, c, 0);
        else if (h < 180) (r, g, b) = (0, c, x);
        else if (h < 240) (r, g, b) = (0, x, c);
        else if (h < 300) (r, g, b) = (x, 0, c);
        else (r, g, b) = (c, 0, x);
        return (Math.Clamp(r + m, 0, 1), Math.Clamp(g + m, 0, 1), Math.Clamp(b + m, 0, 1));
    }
}

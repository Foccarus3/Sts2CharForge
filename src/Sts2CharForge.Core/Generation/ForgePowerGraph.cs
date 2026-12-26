using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Sts2CharForge.Core.Effects;
using Sts2CharForge.Core.Profile;

namespace Sts2CharForge.Core.Generation;

/// <summary>
/// V0.2.194：**锻造页「状态列表」那一类布的界面侧助手**（用户原话：「我要的不是模块，是锻造页左边
/// 『要锻造哪一类』里多一个『状态列表』，像卡牌列表 / 药水列表 / 遗物列表那样，用那块布给自定义状态编效果」）。
///
/// 生成端的分工（见 <see cref="CustomPowerGen.Source"/> / <see cref="ForgeGraphGen.PowerTriggersOf"/>）：
///   · 图非空 → 方法壳（签名 / 归属守卫 / choiceContext / 数值闸门 / 衰减移除）照「自定义状态」页那条链，
///     「跑效果」换成图上渲染好的正文；
///   · 图空 / null → **老路**（Triggers + Effects），生成文本一个字符都不变（已用 WhiteCloak 31 只状态对拍验过）。
///
/// 这个文件只放**界面要用的那几件事**：
///   · <see cref="HasLegacyContent"/>：这只状态在「自定义状态」页配过东西没有（决定能不能直接给空布）；
///   · <see cref="EnsureGraph"/>：没有老内容时给一块只有【触发时机】的空布；
///   · <see cref="MigrateToGraph"/>：「把现在的触发时机 + 效果搬到这块布上」那个按钮的实现。
///
/// ⚠ 为什么不能「选中就自动建布」：<c>ForgeGraphSpec.IsEmpty</c> 判的是「一个模块都没有」——
/// 只要布上有【触发时机】就不算空，生成端立刻切到「图说了算」，老配置的效果就全丢了。
/// 所以自动建布**只在没有老内容时**发生（<see cref="CanAutoCreate"/>）。
/// </summary>
public static class ForgePowerGraph
{
    /// <summary>这只状态在「自定义状态」页配过触发时机 / 效果没有。</summary>
    public static bool HasLegacyContent(CustomPowerSpec? cp)
    {
        if (cp?.Triggers is null) return false;
        foreach (var t in cp.Triggers)
            if (t is not null && (t.Effects.Count > 0 || t.Kind.Length > 0)) return true;
        return false;
    }

    /// <summary>可以直接给它建一块空布吗（没图、而且**没有老内容** —— 有老内容必须先按按钮搬）。</summary>
    public static bool CanAutoCreate(CustomPowerSpec? cp) =>
        cp is not null && !ForgeGraphGen.UsesGraph(cp) && !HasLegacyContent(cp);

    /// <summary>没有图时给一块只有【触发时机】的空布（默认挑「玩家回合开始时」）。老内容不受影响（调用方先用 CanAutoCreate 判）。</summary>
    public static ForgeGraphSpec EnsureGraph(CustomPowerSpec cp)
    {
        if (cp.ForgeGraph is not null) return cp.ForgeGraph;
        string timing = ForgeTimings.For(ForgeTimings.PowerScope).FirstOrDefault()?.Id ?? "PlayerTurnStart";
        cp.ForgeGraph = ForgeGraphSpec.NewWithTiming(timing);
        return cp.ForgeGraph;
    }

    /// <summary>
    /// 把「自定义状态」页那套触发时机 + 效果**完整、原子地搬到这块布上**（界面上那个按钮）。
    ///
    /// V0.3.277：
    ///   · 旧版只搬触发时机和效果，效果的 <c>Condition</c> 留在 spec 上却没有任何【条件】/【if】节点，
    ///     节点图校验会报「条件选项不生效」而挡住构建。现在带条件的效果会生成【条件】+【if】分支；
    ///   · 同一个钩子的第 2 条、TriggerAmount / TriggerFormula / PowerTarget / RequireAllTriggers /
    ///     Var 类时机等图里表达不了的内容一律**拒绝整次搬迁**，原 Triggers 和图都不动；
    ///   · 所有图里效果都用克隆的 EffectSpec，旧 Triggers 保留为可恢复底稿；
    ///   · 先建临时图并通过节点图校验，成功后才赋给 <see cref="CustomPowerSpec.ForgeGraph"/>。
    ///
    /// 返回 false = 没有搬迁任何东西（<paramref name="notes"/> 写清为什么）；返回 true = 已完整搬完。
    /// </summary>
    public static bool TryMigrateToGraph(CustomPowerSpec cp, CharacterProfile? profile, out List<string> notes)
    {
        notes = new List<string>();
        if (cp is null)
        {
            notes.Add("没有选中自定义状态。");
            return false;
        }
        if (ForgeGraphGen.UsesGraph(cp))
        {
            notes.Add("这只状态现在已经由锻造页那块布生成，不需要再搬。");
            return false;
        }
        if (!HasLegacyContent(cp))
        {
            notes.Add("这只状态在「自定义状态」页上没有可搬的触发时机 / 效果。");
            return false;
        }

        // ---------- 先做“不可完整搬迁”的预检：任何一条命中就整次拒绝，绝不做部分搬迁 ----------
        var problems = new List<string>();
        var seenHooks = new HashSet<string>(StringComparer.Ordinal);
        var triggers = cp.Triggers.Where(x => x is not null).ToList();
        foreach (var t in triggers)
        {
            string kind = PowerTriggers.Canonical(t.Kind);
            string label = PowerTriggers.Find(kind)?.Display ?? kind;
            var timing = ForgeTimings.Find(kind, ForgeTimings.PowerScope);
            if (timing is null)
            {
                problems.Add($"触发时机「{label}」在状态那块布上没有对应项（例如变量触发时机），不能自动搬迁。");
                continue;
            }
            if (!seenHooks.Add(timing.Hook))
            {
                problems.Add($"触发时机「{label}」和另一条旧触发时机共用同一个钩子（{timing.Hook}）。"
                    + "旧版能把它们合在一个方法里，节点图同一钩子只能有一块，不能自动合并。");
                continue;
            }
            if (!string.IsNullOrWhiteSpace(t.PowerTarget)
                && !string.Equals(t.PowerTarget.Trim(), "Self", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"触发时机「{label}」原来盯的是「任意敌人」（PowerTarget={t.PowerTarget}）；"
                    + "节点图目前没有这一档，直接搬会变成只盯自己。");
            }
            bool powerReached = string.Equals(timing.Id, ForgeTimings.PowerReached, StringComparison.Ordinal);
            if (t.UsesTriggerFormula && !powerReached)
            {
                problems.Add($"触发时机「{label}」填了触发次数 / 阈值公式（{t.TriggerFormula}），"
                    + "节点图除了「到达 N 层」外没有可填公式的触发数值栏。");
            }
            if (!powerReached && CSharpCodeGen.TriggerSupportsAmount(kind)
                && (t.TriggerAmount != 1m || t.UsesTriggerFormula))
            {
                problems.Add($"触发时机「{label}」的触发数值（{t.TriggerAmount:0.####}"
                    + (t.UsesTriggerFormula ? "，公式：" + t.TriggerFormula : "")
                    + "）不是默认的 1；节点图没有「每 N 次 / 数值 ≥ N」这一栏，直接搬会变成每次触发。");
            }
        }
        if (cp.AndTriggers.Count >= 2)
        {
            problems.Add("这只状态有「要和其他时机同时成立」的触发时机；节点图没有多时机 AND 机制，"
                + "直接搬会让它们各自独立触发。");
        }
        if (problems.Count > 0)
        {
            notes.AddRange(problems.Select(p => "不能完整搬迁：" + p));
            notes.Add("旧配置没有改动：触发时机 / 效果仍然在「自定义状态」页，保持原来的生成方式。");
            return false;
        }

        // ---------- 在临时图上生成：成功之前绝不改 cp.ForgeGraph ----------
        var g = new ForgeGraphSpec();
        double y = ForgeGraphCatalog.CanvasCenterY;
        int nodeBudget = 800;
        foreach (var t in triggers)
        {
            string kind = PowerTriggers.Canonical(t.Kind);
            var timing = ForgeTimings.Find(kind, ForgeTimings.PowerScope)!;
            var trigger = new ForgeNodeSpec
            {
                Kind = "Trigger",
                X = ForgeGraphCatalog.CanvasCenterX - 260,
                Y = y,
            };
            trigger.SetField("Timing", timing.Id);
            if (!string.IsNullOrWhiteSpace(t.PowerId)) trigger.SetField("PowerId", t.PowerId.Trim());
            // 「只对哪类牌生效」（打牌类时机用得到）：原样搬过去 —— 不搬就是**静默的行为变化**
            if (!string.IsNullOrWhiteSpace(t.CardFilter) && !string.Equals(t.CardFilter, "Any", StringComparison.Ordinal))
                trigger.SetField("CardFilter", t.CardFilter.Trim());
            if (string.Equals(timing.Id, ForgeTimings.PowerReached, StringComparison.Ordinal))
                // 图上这一栏和 ForgeNumbers 共用同一套公式语法：原来写的是公式就原样写公式，
                // 不能只取 TriggerAmount 那个常数（V0.3.277：以前会把公式阈值变成常数）。
                trigger.SetField("PowerAmount", t.UsesTriggerFormula
                    ? t.TriggerFormula.Trim()
                    : t.TriggerAmount.ToString("0.####", CultureInfo.InvariantCulture));
            if (!string.IsNullOrWhiteSpace(t.PowerDirection) && string.Equals(timing.Id, ForgeTimings.PowerChanged, StringComparison.Ordinal))
                trigger.SetField("PowerDirection", t.PowerDirection.Trim());
            if (t.TriggerScope is "Combat" or "Turn") trigger.SetField("CountScope", t.TriggerScope);
            g.Nodes.Add(trigger);

            var effects = t.Effects.Where(e => e is not null).ToList();
            string? problem = null;
            if (effects.Count > 0
                && !AppendEffectSequence(g, effects, 0, trigger, 0,
                    ForgeGraphCatalog.CanvasCenterX, y, ref nodeBudget, ref problem))
            {
                notes.Add("不能完整搬迁：" + (problem ?? "带条件的效果链无法展开。"));
                notes.Add("旧配置没有改动：触发时机 / 效果仍然在「自定义状态」页，保持原来的生成方式。");
                return false;
            }
            y += 260;
        }

        if (profile is not null)
        {
            var errors = ForgeGraphGen.Issues(g, profile, ForgeTimings.PowerScope)
                .Where(i => string.Equals(i.Level, "错误", StringComparison.Ordinal)).Select(i => i.Message).ToList();
            if (errors.Count > 0)
            {
                notes.Add("转换后的节点图没有通过校验，旧配置没有改动：");
                notes.AddRange(errors.Take(20).Select(m => "· " + m));
                return false;
            }
        }

        cp.ForgeGraph = g;
        notes.Add($"已经把「自定义状态」页那套配置搬到布上（{g.Nodes.Count} 个模块）。**从这一刻起这块布说了算**："
            + "以后改触发时机 / 效果请在锻造页这块布上改（「自定义状态」页那几栏会锁住并提示来这里）。"
            + "旧 Triggers 仍保留作恢复底稿；如果图后来改过又想退回旧配置，可用「用旧版配置（修复旧迁移）」。");
        return true;
    }

    /// <summary>
    /// V0.3.277：把旧版迁移后留在 <see cref="CustomPowerSpec.Triggers"/> 里的原配置恢复成生成依据。
    /// 只清空 ForgeGraph（不删图以外的任何字段，也不改 Triggers），所以旧条件 / 旧阈值 / 同时成立逻辑会一起回来。
    /// 调用方必须先提醒：迁移后在图上做过的修改会随图失效。
    /// </summary>
    public static bool RestoreLegacyConfig(CustomPowerSpec cp, out List<string> notes)
    {
        notes = new List<string>();
        if (cp is null || !ForgeGraphGen.UsesGraph(cp))
        {
            notes.Add("这只状态现在不是由锻造图生成的，没有旧迁移可恢复。");
            return false;
        }
        if (!HasLegacyContent(cp))
        {
            notes.Add("这只状态没有保留旧版触发时机 / 效果，无法恢复；请继续使用当前锻造图。");
            return false;
        }
        cp.ForgeGraph = null;
        notes.Add("已恢复为「自定义状态」页原来的触发时机 / 效果（旧条件、阈值、同时成立等逻辑按原样参与生成）；"
            + "刚才的锻造图已不再参与生成。需要的话可在确认新迁移完整后再点“把现在的触发时机 / 效果搬到这块布上”。");
        return true;
    }

    /// <summary>
    /// 把一条旧效果（可带条件）接在 source 后面，并展开后续效果。
    /// 条件通过【条件】→【if】表达；因为节点图的 if 两支执行完就返回、没有汇合点，
    /// 条件不成立时后续链会克隆到 false 分支里（同一时刻只会走一条分支）。
    /// </summary>
    private static bool AppendEffectSequence(ForgeGraphSpec g, IReadOnlyList<EffectSpec> effects, int index,
        ForgeNodeSpec source, int sourcePort, double x, double y, ref int budget, ref string? problem)
    {
        if (index >= effects.Count) return true;
        if (budget-- <= 0)
        {
            problem = "条件分支展开后节点过多（超过 800 块），为防配置失控没有搬迁。";
            return false;
        }
        var original = effects[index];
        var condition = original.Condition;
        bool conditioned = condition is not null && !condition.IsNone;
        if (!conditioned)
        {
            var fx = NewEffectNode(original, x, y, out problem);
            if (fx is null) return false;
            g.Nodes.Add(fx);
            g.Links.Add(new ForgeLinkSpec { From = source.Id, To = fx.Id, FromPort = sourcePort, ToPort = 0 });
            return AppendEffectSequence(g, effects, index + 1, fx, 0, x + 240, y, ref budget, ref problem);
        }

        var ifNode = new ForgeNodeSpec { Kind = "If", X = x, Y = y };
        g.Nodes.Add(ifNode);
        g.Links.Add(new ForgeLinkSpec { From = source.Id, To = ifNode.Id, FromPort = sourcePort, ToPort = 0 });
        var condNode = NewConditionNode(condition!, x - 10, y + 120, out problem);
        if (condNode is null) return false;
        g.Nodes.Add(condNode);
        g.Links.Add(new ForgeLinkSpec { From = condNode.Id, To = ifNode.Id, FromPort = 0, ToPort = 1 });

        // true 分支：先执行这条效果本身（克隆时清掉 Condition，避免节点图校验再报“效果自带条件”），
        // 再接着走后面的效果；false 分支：跳过这一条，只走后面的效果。
        var trueFx = NewEffectNode(original, x + 240, y, out problem);
        if (trueFx is null) return false;
        g.Nodes.Add(trueFx);
        g.Links.Add(new ForgeLinkSpec { From = ifNode.Id, To = trueFx.Id, FromPort = 0, ToPort = 0 });
        if (!AppendEffectSequence(g, effects, index + 1, trueFx, 0, x + 480, y, ref budget, ref problem))
            return false;
        if (index + 1 < effects.Count
            && !AppendEffectSequence(g, effects, index + 1, ifNode, 1, x + 240, y + 190,
                ref budget, ref problem))
            return false;
        return true;
    }

    /// <summary>旧效果 → 图上的【效果】节点（EffectSpec 深拷贝；旧 Triggers 的原始对象不动）。</summary>
    private static ForgeNodeSpec? NewEffectNode(EffectSpec original, double x, double y, out string? problem)
    {
        problem = null;
        try
        {
            string json = JsonSerializer.Serialize(original, ProfileFactory.JsonOpts);
            var clone = JsonSerializer.Deserialize<EffectSpec>(json, ProfileFactory.JsonOpts);
            if (clone is null) throw new InvalidOperationException("反序列化得到空对象");
            clone.Condition = new ConditionSpec();      // 条件已经转成 If 控制流
            var node = new ForgeNodeSpec { Kind = "Effect", X = x, Y = y };
            node.EffectSpec = clone;
            node.EffectFromLegacy = false;
            ForgeEffectBridge.MirrorToFields(node);
            ForgeEffectBridge.Bind(node);
            return node;
        }
        catch (Exception e)
        {
            problem = "复制旧效果配置失败：" + e.Message;
            return null;
        }
    }

    /// <summary>
    /// 旧 effect.Condition → 图上的【条件】节点。只搬图上 Condition 节点真正存得下的栏位：
    /// Target（指定敌人 / 全部敌人）、CardTiming、变量条件在图里没有对应字段，直接拒绝而不是改语义。
    /// </summary>
    private static ForgeNodeSpec? NewConditionNode(ConditionSpec c, double x, double y, out string? problem)
    {
        problem = null;
        if (c.NeedsTarget && !string.Equals((c.Target ?? "").Trim(), "Self", StringComparison.OrdinalIgnoreCase))
        {
            problem = $"条件「{c.DisplayShort}」看的是「{c.TargetZh}」—— 节点图的条件模块没有“看谁”这一栏，自动搬会变成只看自己。";
            return null;
        }
        if (c.NeedsTiming)
        {
            problem = $"条件「{c.DisplayShort}」用了卡牌时机（{c.Timing}）—— 节点图的条件模块没有这一栏。";
            return null;
        }
        if (c.NeedsVars)
        {
            problem = $"条件「{c.DisplayShort}」用了变量条件 —— 节点图的条件模块没有变量名 / 方向这两栏。";
            return null;
        }
        var n = new ForgeNodeSpec { Kind = "Condition", X = x, Y = y };
        n.SetField("Cond", c.Kind);
        n.SetField("Amount", c.UsesAmountFormula
            ? c.AmountFormula.Trim()
            : c.Amount.ToString("0.####", CultureInfo.InvariantCulture));
        n.SetField("Amount2", c.UsesAmount2Formula
            ? c.Amount2Formula.Trim()
            : c.Amount2.ToString("0.####", CultureInfo.InvariantCulture));
        n.SetField("PowerId", c.PowerId ?? "");
        n.SetField("Keyword", c.Keyword ?? "");
        n.SetField("Scope", c.Scope ?? "");
        n.SetField("Pile", string.IsNullOrWhiteSpace(c.Pile) ? "All" : c.Pile);
        n.SetField("Intent", string.IsNullOrWhiteSpace(c.Intent) ? "Attack" : c.Intent);
        // 状态里的效果条件 = 不满足只跳过这一条效果；不能把卡牌那套默认的 Unplayable 带进状态档
        //（节点图校验会报“状态没有打不出去这回事”）。
        n.SetField("WhenUnmet", "Pass");
        return n;
    }
}

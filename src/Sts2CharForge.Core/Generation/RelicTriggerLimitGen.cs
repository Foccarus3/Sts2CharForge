using System;
using Sts2CharForge.Core.Profile;

namespace Sts2CharForge.Core.Generation;

/// <summary>
/// V0.3.211：整只遗物的触发次数限制。
/// 计数是每个遗物类的静态字段；每回合 / 每场战斗 / 每局用运行时 key 变化自动复位，
/// 不需要额外生成 StartTurn / CombatStart 钩子，也不会和遗物自己的触发时机撞方法名。
/// </summary>
public static class RelicTriggerLimitGen
{
    public static bool Enabled(RelicSpec r) =>
        r is not null
        && !string.Equals(r.TriggerLimitMode, "Unlimited", StringComparison.Ordinal)
        && r.TriggerLimitCount > 0;

    public static string Fields(RelicSpec r)
    {
        if (!Enabled(r)) return "";
        string mode = r.TriggerLimitMode.Trim();
        int n = Math.Max(1, r.TriggerLimitCount);
        return $$"""

    // ---- V0.3.211：遗物触发次数限制（{{LimitZh(mode)}}）----
    private static int __forgeLimitUses;
    private static string __forgeLimitTurn = "";
    private static string __forgeLimitCombat = "";
    private static object? __forgeLimitRun;

    private bool __ForgeRelicLimitUse()
    {
        object run = base.Owner.RunState;
        if (!object.ReferenceEquals(run, __forgeLimitRun))
        {
            __forgeLimitRun = run;
            __forgeLimitUses = 0;
            __forgeLimitTurn = "";
            __forgeLimitCombat = "";
        }
        string combat = MegaCrit.Sts2.Core.Combat.CombatManager.Instance.CurrentCombatId?.Value.ToString() ?? "";
        string turn = (base.Owner.PlayerCombatState?.TurnNumber ?? -1).ToString();
        if (string.Equals("{{mode}}", "PerCombat", StringComparison.Ordinal)
            && !string.Equals(combat, __forgeLimitCombat, StringComparison.Ordinal))
        {
            __forgeLimitCombat = combat;
            __forgeLimitUses = 0;
        }
        if (string.Equals("{{mode}}", "PerTurn", StringComparison.Ordinal)
            && (!string.Equals(combat, __forgeLimitCombat, StringComparison.Ordinal)
                || !string.Equals(turn, __forgeLimitTurn, StringComparison.Ordinal)))
        {
            __forgeLimitCombat = combat;
            __forgeLimitTurn = turn;
            __forgeLimitUses = 0;
        }
        if (__forgeLimitUses >= {{n}}) return false;
        __forgeLimitUses++;
        return true;
    }
""";
    }

    public static string GuardOpen(RelicSpec r) => Enabled(r) ? "if (__ForgeRelicLimitUse())" : "";

    private static string LimitZh(string mode) => mode switch
    {
        "PerTurn" => "单回合",
        "PerCombat" => "单场战斗",
        "PerRun" => "本局",
        _ => "无限制",
    };
}

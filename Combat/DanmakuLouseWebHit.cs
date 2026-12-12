using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Combat;

/// <summary>吐网炮命中：伤害照常按发结算，2 层脆弱同一回合每名玩家只上一次。完全没碰到则两者都没有。</summary>
internal static class DanmakuLouseWebHit
{
    internal const string TypeId = "louse_web_impact";
    internal const int FrailStacks = 2;

    private readonly record struct Mark(int Round, uint Attacker, ulong Player);

    private static readonly ConditionalWeakTable<ICombatState, HashSet<Mark>> Applied = new();

    internal static Task ApplyAsync(Creature target, Creature? source)
    {
        if (target.IsDead || source?.CombatId is not uint attacker || target.Player is not { } player
            || target.CombatState is not { } combat)
            return Task.CompletedTask;

        if (!Applied.GetOrCreateValue(combat).Add(new Mark(combat.RoundNumber, attacker, player.NetId)))
            return Task.CompletedTask;

        return PowerCmd.Apply<FrailPower>(
            new ThrowingPlayerChoiceContext(), target, FrailStacks, source, null);
    }

    internal static void Clear(ICombatState? combat)
    {
        if (combat != null)
            Applied.Remove(combat);
    }
}

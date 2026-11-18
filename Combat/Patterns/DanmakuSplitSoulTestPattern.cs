using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat.Patterns;

/// <summary>双半魂空场测试。左半只横移，右半只纵移。</summary>
internal static class DanmakuSplitSoulTestPattern
{
    internal const int PatternId = 6767;
    internal const double PatternSeconds = 999999999d;

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        arena.SetSoulsInputEnabled(false);
        using var temporary = arena.SplitSouls == null
            ? new DanmakuSplitSoulSession(arena, enemy is Vantom ? enemy.Creature : null, persistent: false)
            : null;
        var split = arena.SplitSouls!;
        arena.SetSoulsInputEnabled(true);
        field.BeginSimulation(enemy, arena.LocalSoul);
        try
        {
            double elapsed = 0d;
            while (elapsed < PatternSeconds)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (DanmakuArenaHost.Arena != arena || split.DeathPlayback != null || !field.IsSimulationActive
                    || !GodotObject.IsInstanceValid(field.Node) || !field.Node.IsInsideTree())
                    return;

                elapsed += await DanmakuFrameWait.NextDeltaAsync();
            }
        }
        finally
        {
            if (split.DeathPlayback is { } playback)
                await playback;

            field.EndSimulation();
        }
    }
}

using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>
/// 多尼斯异鸟飞扑 <c>id=56</c>。Lönn 图 <c>A.bin</c>，一房间一回合。
/// <c>id=998</c> 仍是同一套，给 <c>dm</c> 调试用。
/// </summary>
internal static class DanmakuCelesteMapPattern
{
    internal const int PatternId = 56;

    internal const int DebugPatternId = 998;

    internal static bool IsMapPattern(int patternId) =>
        patternId == PatternId || patternId == DebugPatternId;

    /// <summary>入场不要先停在框心，房间建好后直接出现在出生点。</summary>
    internal static bool InstantSpawn { get; set; }

    internal static async Task RunAsync(MonsterModel enemy, int damagePerBullet)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        DanmakuCelesteSession.EnsureTestMap();
        DanmakuBlueSoulGameplay.SetMaxDashes(1);
        arena.SetOuterSize(DanmakuCelesteSession.ComputeOuterSize(DanmakuBlueSoulGameplay.WorldScale));

        var field = arena.BulletField;
        field.ConfigureBounds(arena.BulletCoordinateBounds);
        field.BeginSimulation(enemy, arena.LocalSoul);

        DanmakuInvulnerability.ActiveHitDuration = DanmakuCelesteSession.HitInvulnSeconds;
        DanmakuInvulnerability.GrantSouls(arena.Souls, DanmakuCelesteSession.HitInvulnSeconds);

        var host = DanmakuCelesteRoomHost.TryCreate(arena);
        host?.RegisterGraze(field);

        try
        {
            while (true)
            {
                await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
                if (!IsBulletFieldActive(field))
                    return;

                var dt = await DanmakuFrameWait.NextDeltaAsync();
                if (host != null)
                    await host.TickAsync(arena, enemy, damagePerBullet, dt);

                if (host != null && host.VictoryPending)
                {
                    if (enemy.Creature is { IsDead: false })
                        await CreatureCmd.Kill(enemy.Creature);

                    return;
                }

                if (host != null && host.AllLivingExited(arena))
                    return;
            }
        }
        finally
        {
            if (host != null)
            {
                host.UnregisterGraze(field);
                host.Dispose();
            }

            DanmakuInvulnerability.ResetHitDuration();
            DanmakuDebugOverride.TrySet(PatternId, 0);
            if (IsBulletFieldActive(field))
                field.EndSimulation();
        }
    }

    private static bool IsBulletFieldActive(DanmakuBulletField field)
    {
        if (DanmakuArenaHost.Arena?.BulletField != field)
            return false;

        var node = field.Node;
        return GodotObject.IsInstanceValid(node) && node.IsInsideTree();
    }
}

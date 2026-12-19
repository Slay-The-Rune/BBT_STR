using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

internal static class DanmakuHunterKillerPattern
{
    internal static Task GoopAsync(MonsterModel enemy, int damage) => RunAsync(enemy, HunterKillerChase.Goop, 0);
    internal static Task BiteAsync(MonsterModel enemy, int damage) => RunAsync(enemy, HunterKillerChase.Bite, damage > 0 ? damage : 17);
    internal static Task PunctureAsync(MonsterModel enemy, int damage) => RunAsync(enemy, HunterKillerChase.Puncture, damage > 0 ? damage : 7);

    private static async Task RunAsync(MonsterModel enemy, int move, int damage)
    {
        if (DanmakuArenaHost.Arena is not { } arena
            || DanmakuPhase.WorkOpenConfig?.Layout != DanmakuArenaLayout.HunterKiller
            || !DanmakuPhase.CanChangeLayout)
            return;
        var room = DanmakuCelesteRoomHost.TryCreate(arena);
        if (room?.Hunt is not { } hunt) return;
        DanmakuBlueSoulGameplay.SetMaxDashes(1);
        var field = arena.BulletField;
        field.ConfigureBounds(arena.BulletCoordinateBounds);
        field.BeginSimulation(enemy, arena.LocalSoul);
        try
        {
            await hunt.RunAsync(room, enemy, move, damage);
        }
        finally
        {
            if (DanmakuCelesteRoomHost.Active == room)
            {
                arena.SetSoulsInputEnabled(false);
                room.Dispose();
                if (DanmakuArenaHost.Arena == arena) field.EndSimulation();
            }
        }
    }
}

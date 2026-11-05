using Godot;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat.Patterns;

/// <summary>红宝石劫掠者弹场：开仿真、按未缩放帧等待、结束时收场。</summary>
internal static class DanmakuRubyRaiderSession
{
    /// <summary>每段劫掠者弹幕开场给灵魂的无敌，防止出生在框边的弹一开场就打中。</summary>
    internal const float TurnStartInvulnSeconds = 0.4f;

    internal static async Task Run(MonsterModel enemy, Func<DanmakuArena, DanmakuBulletField, Rect2, Task> body)
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return;

        var field = arena.BulletField;
        var bounds = arena.BulletCoordinateBounds;
        field.ConfigureBounds(bounds);
        field.BeginSimulation(enemy, arena.LocalSoul);
        DanmakuInvulnerability.GrantSouls(arena.Souls, TurnStartInvulnSeconds);
        try
        {
            await body(arena, field, bounds);
        }
        finally
        {
            if (DanmakuArenaHost.Arena?.BulletField == field)
                field.EndSimulation();
        }
    }

    internal static async Task<bool> Wait(MonsterModel enemy, DanmakuBulletField field, float seconds)
    {
        var elapsed = 0f;
        while (elapsed < seconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!Alive(enemy, field))
                return false;

            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
        }

        return Alive(enemy, field);
    }

    internal static async Task<bool> WaitWhile(
        MonsterModel enemy,
        DanmakuBulletField field,
        Func<bool> pending,
        float maxSeconds)
    {
        var elapsed = 0f;
        while (pending() && elapsed < maxSeconds)
        {
            await DanmakuDeathPresentationGate.WaitWhileBlockingAsync();
            if (!Alive(enemy, field))
                return false;

            elapsed += await DanmakuFrameWait.NextClampedDeltaAsync();
        }

        return Alive(enemy, field);
    }

    internal static bool Alive(MonsterModel enemy, DanmakuBulletField field) =>
        !enemy.Creature.IsDead && DanmakuArenaHost.Arena?.BulletField == field;

    internal static Vector2? TrySoulCenter(DanmakuArena arena)
    {
        var soul = arena.LocalSoul;
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return null;

        return soul.GetHitbox().GetCenter();
    }
}

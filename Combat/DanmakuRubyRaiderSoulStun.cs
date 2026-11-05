using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat;

/// <summary>
/// 拳头命中后的短僵直：沿击打方向再偏向一侧合成速度，心形跟着倾斜。
/// 暴徒正在殴打、追踪手正在追踪时，飞行方向改为冲向最近的追踪准星。
/// </summary>
internal static class DanmakuRubyRaiderSoulStun
{
    private const float DurationSeconds = 0.55f;

    /// <summary>原僵直速度 640 与侧向 380 的合量，连招时整段都朝准星。</summary>
    private const float ComboSpeed = 744f;

    private sealed class State
    {
        internal Vector2 Velocity;

        internal float Side;

        internal float Elapsed;
    }

    private static readonly Dictionary<DanmakuSoul, State> Active = [];

    internal static void Apply(ulong playerNetId, Vector2 punchDirection, Vector2 fistCenter)
    {
        var soul = DanmakuArenaHost.Arena?.TryGetSoulForNetId(playerNetId);
        if (soul == null || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var soulCenter = soul.GetHitbox().GetCenter();
        float side = Mathf.Sign(soulCenter.X - fistCenter.X);
        if (Mathf.IsZeroApprox(side))
            side = GD.Randf() < 0.5f ? -1f : 1f;

        var direction = punchDirection.LengthSquared() > 0.01f ? punchDirection.Normalized() : Vector2.Up;
        Vector2 velocity;
        if (TryComboDirection(soulCenter, out var combo))
        {
            direction = combo;
            side = Mathf.Sign(combo.X);
            if (Mathf.IsZeroApprox(side))
                side = Mathf.Sign(combo.Y);
            if (Mathf.IsZeroApprox(side))
                side = 1f;
            velocity = direction * ComboSpeed;
        }
        else
        {
            velocity = direction * 640f + new Vector2(side * 380f, 0f);
        }

        Active[soul] = new State
        {
            Velocity = velocity,
            Side = side,
        };
    }

    /// <summary>两只都在，且意图分别是殴打、追踪时，朝最近一只追踪准星。</summary>
    private static bool TryComboDirection(Vector2 soulCenter, out Vector2 direction)
    {
        direction = Vector2.Zero;
        var combat = CombatManager.Instance?.DebugOnlyGetState();
        if (combat == null || !IntentsLineUp(combat))
            return false;

        var field = DanmakuArenaHost.Arena?.BulletField;
        if (field == null)
            return false;

        Vector2? nearest = null;
        var nearestDistance = float.MaxValue;
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.TypeId != DanmakuRubyRaiderAimBullet.TypeId)
                return;

            var center = bullet.AimRuntime?.Center;
            if (center is not Vector2 aim)
                return;

            var distance = soulCenter.DistanceSquaredTo(aim);
            if (distance >= nearestDistance)
                return;

            nearestDistance = distance;
            nearest = aim;
        });

        if (nearest is not Vector2 target)
            return false;

        var delta = target - soulCenter;
        if (delta.LengthSquared() < 4f)
            return false;

        direction = delta.Normalized();
        return true;
    }

    private static bool IntentsLineUp(ICombatState combat)
    {
        var bruteBeating = false;
        var trackerTracking = false;
        foreach (var enemy in combat.Enemies)
        {
            if (!enemy.IsAlive)
                continue;

            var moveId = enemy.Monster?.NextMove.Id;
            if (string.IsNullOrEmpty(moveId))
                continue;

            if (enemy.Monster is BruteRubyRaider
                && moveId.Contains("BEAT", StringComparison.OrdinalIgnoreCase))
                bruteBeating = true;
            else if (enemy.Monster is TrackerRubyRaider
                && moveId.Contains("TRACK", StringComparison.OrdinalIgnoreCase))
                trackerTracking = true;
        }

        return bruteBeating && trackerTracking;
    }

    internal static bool TryMove(DanmakuSoul soul, double delta)
    {
        if (!Active.TryGetValue(soul, out var state))
            return false;

        if (!GodotObject.IsInstanceValid(soul.Node))
        {
            Active.Remove(soul);
            return false;
        }

        var dt = (float)delta;
        state.Elapsed += dt;
        if (state.Elapsed >= DurationSeconds)
        {
            Active.Remove(soul);
            soul.ClearSpriteRotation();
            return false;
        }

        state.Velocity *= Mathf.Exp(-4.2f * dt);
        soul.Node.Position += state.Velocity * dt;
        soul.ClampIntoPlayable();
        var tilt = state.Side * 0.62f * Mathf.Sin(state.Elapsed / DurationSeconds * Mathf.Pi);
        soul.SetSpriteRotation(tilt);
        return true;
    }

    internal static void ClearAll()
    {
        foreach (var soul in Active.Keys)
        {
            if (GodotObject.IsInstanceValid(soul.Node))
                soul.ClearSpriteRotation();
        }

        Active.Clear();
    }
}

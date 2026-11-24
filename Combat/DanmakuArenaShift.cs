using System.Runtime.CompilerServices;
using Godot;

namespace BBT_STR.Combat;

/// <summary>战斗框惯性位移：撞击注入速度，弹簧回拉目标，阻尼提供阻力（非匀速）。</summary>
internal static class DanmakuArenaShift
{
    internal const float ShiftMagnitudeMinPx = 80f;

    internal const float ShiftMagnitudeMaxPx = 140f;

    private const float SpringStiffness = 210f;

    private const float Damping = 30f;

    private const float ImpulseScale = 5.8f;

    private const float MaxSpeedPxPerSec = 3600f;

    private const float SettleDistancePx = 0.6f;

    private const float SettleSpeedPxPerSec = 10f;

    /// <summary>重拳：这一份位移当帧到位，剩下的交给欠阻尼弹簧，框会冲过头再弹回来。</summary>
    private const float PunchSnapFraction = 0.45f;

    private const float PunchStiffness = 520f;

    private const float PunchDamping = 21f;

    private const float PunchImpulseScale = 9f;

    private static readonly ConditionalWeakTable<DanmakuArena, ShiftAnimation> Animations = new();

    internal static float RollShiftMagnitudePx() =>
        (float)GD.RandRange(ShiftMagnitudeMinPx, ShiftMagnitudeMaxPx);

    internal static void ApplyHorizontalShift(DanmakuArena? arena, float deltaPx, float? durationSeconds = null) =>
        ApplyShift(arena, new Vector2(deltaPx, 0f), durationSeconds);

    internal static void ApplyVerticalShift(DanmakuArena? arena, float deltaPx, float? durationSeconds = null) =>
        ApplyShift(arena, new Vector2(0f, deltaPx), durationSeconds);

    internal static void ApplyShift(DanmakuArena? arena, Vector2 deltaPx, float? durationSeconds = null)
    {
        if (arena == null || !GodotObject.IsInstanceValid(arena.Node) || deltaPx == Vector2.Zero)
            return;

        if (durationSeconds is <= 0f)
        {
            ApplyInstant(arena, deltaPx);
            return;
        }

        if (Animations.TryGetValue(arena, out var animation))
        {
            animation.AddDisplacement(deltaPx);
            return;
        }

        Animations.Add(arena, new ShiftAnimation(arena, deltaPx));
    }

    /// <summary>硬撞：先瞬移一截，余下的带过冲回弹。普通 <see cref="ApplyShift"/> 是过阻尼的，打起来发软。</summary>
    internal static void ApplyPunch(DanmakuArena? arena, Vector2 deltaPx)
    {
        if (arena == null || !GodotObject.IsInstanceValid(arena.Node) || deltaPx == Vector2.Zero)
            return;

        var snap = deltaPx * PunchSnapFraction;
        var rest = deltaPx - snap;
        if (Animations.TryGetValue(arena, out var animation))
        {
            animation.TargetOffset += snap;
            ApplyInstant(arena, snap);
            animation.UsePunchSpring();
            animation.AddDisplacement(rest);
            return;
        }

        ApplyInstant(arena, snap);
        var punch = new ShiftAnimation(arena, Vector2.Zero);
        punch.UsePunchSpring();
        punch.AddDisplacement(rest);
        Animations.Add(arena, punch);
    }

    internal static void Tick(DanmakuArena? arena, float delta)
    {
        if (arena == null || !Animations.TryGetValue(arena, out var animation))
            return;

        animation.Tick(delta);
        if (!animation.IsComplete)
            return;

        Animations.Remove(arena);
    }

    internal static void Reset(DanmakuArena? arena)
    {
        if (arena != null)
            Animations.Remove(arena);
    }

    private static void ApplyInstant(DanmakuArena arena, Vector2 deltaPx)
    {
        CompensateSouls(arena, -deltaPx);
        arena.ApplyLayoutOffset(arena.LayoutOffset + deltaPx);
    }

    private static void CompensateSouls(DanmakuArena arena, Vector2 deltaGlobal)
    {
        if (deltaGlobal == Vector2.Zero)
            return;

        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.CompensateArenaShift(deltaGlobal);
        }
    }

    private sealed class ShiftAnimation
    {
        private readonly DanmakuArena _arena;

        internal Vector2 TargetOffset;

        private Vector2 _velocity;

        private float _stiffness = SpringStiffness;

        private float _damping = Damping;

        private float _impulseScale = ImpulseScale;

        internal bool IsComplete { get; private set; }

        internal ShiftAnimation(DanmakuArena arena, Vector2 deltaPx)
        {
            _arena = arena;
            TargetOffset = arena.LayoutOffset + deltaPx;
            _velocity = Vector2.Zero;
            AddImpulse(deltaPx);
        }

        internal void UsePunchSpring()
        {
            _stiffness = PunchStiffness;
            _damping = PunchDamping;
            _impulseScale = PunchImpulseScale;
        }

        internal void AddDisplacement(Vector2 deltaPx)
        {
            TargetOffset += deltaPx;
            AddImpulse(deltaPx);
        }

        internal void Tick(float delta)
        {
            if (IsComplete)
                return;

            var current = _arena.LayoutOffset;
            var error = TargetOffset - current;
            var acceleration = error * _stiffness - _velocity * _damping;
            _velocity += acceleration * delta;

            if (_velocity.Length() > MaxSpeedPxPerSec)
                _velocity = _velocity.Normalized() * MaxSpeedPxPerSec;

            var frameDelta = _velocity * delta;
            if (frameDelta != Vector2.Zero)
            {
                CompensateSouls(_arena, -frameDelta);
                _arena.ApplyLayoutOffset(current + frameDelta);
            }

            if (error.Length() > SettleDistancePx || _velocity.Length() > SettleSpeedPxPerSec)
                return;

            var snapDelta = TargetOffset - _arena.LayoutOffset;
            if (snapDelta != Vector2.Zero)
            {
                CompensateSouls(_arena, -snapDelta);
                _arena.ApplyLayoutOffset(TargetOffset);
            }

            _velocity = Vector2.Zero;
            IsComplete = true;
        }

        private void AddImpulse(Vector2 deltaPx)
        {
            if (deltaPx == Vector2.Zero)
                return;

            _velocity += deltaPx * _impulseScale;
        }
    }
}

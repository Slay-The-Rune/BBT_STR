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

        internal bool IsComplete { get; private set; }

        internal ShiftAnimation(DanmakuArena arena, Vector2 deltaPx)
        {
            _arena = arena;
            TargetOffset = arena.LayoutOffset + deltaPx;
            _velocity = Vector2.Zero;
            AddImpulse(deltaPx);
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
            var acceleration = error * SpringStiffness - _velocity * Damping;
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

            _velocity += deltaPx * ImpulseScale;
        }
    }
}

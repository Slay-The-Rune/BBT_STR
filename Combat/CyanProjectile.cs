using BBT_STR.Combat.Patterns;
using Godot;

namespace BBT_STR.Combat;

/// <summary>Motion of a confirmed target while it waits for its incoming link.
/// Lifetime, child emission, damage and graze stay with the original field and
/// are disabled for the reserved projectile.</summary>
internal sealed class CyanProjectile(DanmakuBullet data, Control node, int ordinal)
{
    private readonly Vector2 _start = data.GetHitbox().GetCenter();
    private readonly Vector2 _position = data.Position;
    private readonly Vector2 _visual = node.Position;
    private readonly Vector2 _velocity = data.Velocity == Vector2.Zero ? data.CyanTangent : data.Velocity;

    internal void Launch(Vector2 center)
    {
        Place(center);
        if (data.TypeId != SeapunkPattern.Pearl || data.Velocity == Vector2.Zero ||
            data.Consumed || !GodotObject.IsInstanceValid(node)) return;
        // The knife draws its own wake. Drop the old orbital trail on launch.
        data.Velocity = Vector2.Zero;
        node.QueueRedraw();
    }

    internal void Place(Vector2 center)
    {
        if (data.Consumed || !GodotObject.IsInstanceValid(node)) return;
        var offset = center - _start;
        data.Position = _position + offset;
        node.Position = _visual + offset;
    }

    internal Vector2 Follow(SeapunkPattern? stage, float frame, float age, float dt)
    {
        if (data.Consumed || !GodotObject.IsInstanceValid(node)) return data.GetHitbox().GetCenter();
        if (data.TypeId == SeapunkPattern.Pearl)
        {
            // The layout editor uses the stationary fork at frame 46 and has no runner.
            Vector2 Sample(float f) => stage?.PositionAt(ordinal, f) ??
                SeapunkScore.Position(true, false, ordinal, f);
            var center = Sample(frame);
            Place(center);
            data.Velocity = (Sample(frame + 1) - center) * 30;
            node.QueueRedraw();
            return center;
        }

        // Continue dedicated curves where the movement step is free of side effects.
        // For scripted hazards carry only momentum, never rerun a split or landing.
        switch (data.TypeId)
        {
            case DanmakuKnifeFanBullet.TypeId: DanmakuKnifeFanBullet.TickMotion(data, dt); break;
            case DanmakuAcidGoopBullet.TypeId: DanmakuAcidGoopBullet.TickMotion(data, dt); break;
            case DanmakuMaggotBullet.TypeId: DanmakuMaggotBullet.TickMotion(data, dt); break;
            case DanmakuFlyconidSporeBullet.TypeId: DanmakuFlyconidSporeBullet.TickMotion(data, dt); break;
            default:
                var target = _start + (_velocity + data.Acceleration * (age * 0.5f)) * age;
                Place(target);
                return target;
        }
        DanmakuBulletVisual.SyncFromData(node, data);
        return data.GetHitbox().GetCenter();
    }
}

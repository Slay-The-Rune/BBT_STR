using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat;

/// <summary>大方框内弹跳的圆形战斗框：绿环 + 灵魂圆域夹紧；撞墙带冲量与惯性。</summary>
internal sealed class DanmakuVantomInkCircleHost : IDisposable
{
    private const int RingPointCount = 48;

    private static readonly Color RingColor = new("00ff00");

    private readonly DanmakuSoul[] _souls;
    private readonly Func<bool> _ownsArenaState = DanmakuPhase.CaptureArenaStateAccess();

    private readonly Rect2 _bounds;
    private readonly float _bounceImpulse;

    private readonly Line2D _ring;

    internal Vector2 Center { get; private set; }

    internal Vector2 Velocity { get; private set; }

    internal float Radius { get; }

    internal DanmakuVantomInkCircleHost(
        DanmakuArena arena, Rect2 bounds, float radius, Vector2? startCenter = null, DanmakuSoulHalf? half = null,
        float strokeWidth = 8f, float bounceImpulse = DanmakuVantomInkArena.CircleBounceImpulsePxPerSec)
    {
        _souls = arena.Souls.Select(soul => half == DanmakuSoulHalf.Right ? soul.RightHalf : soul)
            .OfType<DanmakuSoul>().ToArray();
        _bounds = bounds;
        _bounceImpulse = bounceImpulse;
        Radius = radius;
        Center = ClampToBounceRange(startCenter ?? bounds.GetCenter());
        _ring = new Line2D
        {
            Name = half is { } side ? $"VantomInkCircleRing{side}" : "VantomInkCircleRing",
            Width = strokeWidth,
            DefaultColor = RingColor,
            Closed = true,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Antialiased = true,
            ZIndex = 4,
        };
        arena.Interior.AddChildSafely(_ring);
        RebuildRingPoints();
        ApplyToSouls();
        if (half.HasValue)
        {
            foreach (var soul in _souls)
                soul.SnapToPlayableCenter();
        }
    }

    internal void ApplySlam(Vector2 direction)
    {
        var dir = direction.LengthSquared() < 0.0001f ? Vector2.Left : direction.Normalized();
        Velocity = dir * DanmakuVantomInkArena.CircleSlamSpeedPxPerSec;
        ClampMaxSpeed();
    }

    internal void Tick(float delta)
    {
        if (Advance(delta))
            SyncPresentation();
    }

    internal bool Advance(float delta)
    {
        if (delta <= 0f || Velocity == Vector2.Zero)
            return false;

        ApplyCruiseInertia(delta);

        var next = Center + Velocity * delta;
        var min = BounceMin;
        var max = BounceMax;
        var bounced = false;
        var shakeDegrees = 0f;
        var impactSpeed = 0f;

        if (next.X < min.X)
        {
            next.X = min.X + (min.X - next.X);
            BounceOnNormal(new Vector2(1f, 0f));
            bounced = true;
            shakeDegrees = 180f;
            impactSpeed = Mathf.Abs(Velocity.X);
        }
        else if (next.X > max.X)
        {
            next.X = max.X - (next.X - max.X);
            BounceOnNormal(new Vector2(-1f, 0f));
            bounced = true;
            shakeDegrees = 0f;
            impactSpeed = Mathf.Abs(Velocity.X);
        }

        if (next.Y < min.Y)
        {
            next.Y = min.Y + (min.Y - next.Y);
            BounceOnNormal(new Vector2(0f, 1f));
            bounced = true;
            shakeDegrees = 270f;
            impactSpeed = Mathf.Max(impactSpeed, Mathf.Abs(Velocity.Y));
        }
        else if (next.Y > max.Y)
        {
            next.Y = max.Y - (next.Y - max.Y);
            BounceOnNormal(new Vector2(0f, -1f));
            bounced = true;
            shakeDegrees = 90f;
            impactSpeed = Mathf.Max(impactSpeed, Mathf.Abs(Velocity.Y));
        }

        next = ClampToBounceRange(next);
        ClampMaxSpeed();

        Center = next;
        if (bounced)
            PlayWallImpact(shakeDegrees, impactSpeed);
        return true;
    }

    internal void SyncPresentation()
    {
        ApplyToSouls();
        RebuildRingPoints();
    }

    public void Dispose()
    {
        if (_ownsArenaState())
        {
            foreach (var soul in _souls)
                soul.ClearCirclePlayable();
        }

        if (GodotObject.IsInstanceValid(_ring))
            _ring.QueueFree();
    }

    private void BounceOnNormal(Vector2 outwardNormal)
    {
        var n = outwardNormal.Normalized();
        var intoWall = Velocity.Dot(n);
        if (intoWall >= 0f)
            intoWall = -Mathf.Abs(intoWall);

        var tangent = Velocity - n * Velocity.Dot(n);
        var outgoingNormal = -intoWall * DanmakuVantomInkArena.CircleBounceRestitution
            + _bounceImpulse;
        Velocity = tangent * DanmakuVantomInkArena.CircleWallTangentKeep + n * outgoingNormal;
    }

    private void ApplyCruiseInertia(float delta)
    {
        var speed = Velocity.Length();
        if (speed < 1f)
            return;

        var cruise = DanmakuVantomInkArena.CircleSpeedPxPerSec;
        float nextSpeed;
        if (speed < cruise)
            nextSpeed = Mathf.Min(cruise, speed + DanmakuVantomInkArena.CircleAccelToCruisePxPerSec2 * delta);
        else
            nextSpeed = Mathf.Max(cruise, speed - DanmakuVantomInkArena.CircleDragAboveCruisePxPerSec2 * delta);

        Velocity = Velocity.Normalized() * nextSpeed;
    }

    private void ClampMaxSpeed()
    {
        var cap = DanmakuVantomInkArena.CircleMaxSpeedPxPerSec;
        if (Velocity.Length() > cap)
            Velocity = Velocity.Normalized() * cap;
    }

    private static void PlayWallImpact(float shakeDegrees, float impactSpeed)
    {
        var t = Mathf.Clamp(impactSpeed / DanmakuVantomInkArena.CircleMaxSpeedPxPerSec, 0.5f, 1f);
        DanmakuCombatSounds.PlayColonImpact(volumeMultiplier: 1.45f + t * 0.85f);
        NGame.Instance?.ScreenShake(
            t > 0.62f ? ShakeStrength.Strong : ShakeStrength.Medium,
            ShakeDuration.Short,
            shakeDegrees);
    }

    private Vector2 BounceMin => _bounds.Position + new Vector2(Radius, Radius);

    private Vector2 BounceMax => _bounds.End - new Vector2(Radius, Radius);

    private Vector2 ClampToBounceRange(Vector2 point) =>
        new(
            Mathf.Clamp(point.X, BounceMin.X, BounceMax.X),
            Mathf.Clamp(point.Y, BounceMin.Y, BounceMax.Y));

    private void ApplyToSouls()
    {
        foreach (var soul in _souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            soul.SetCirclePlayable(Center, Radius, carryWithCenter: true);
        }
    }

    private void RebuildRingPoints()
    {
        if (!GodotObject.IsInstanceValid(_ring))
            return;

        _ring.ClearPoints();
        for (var i = 0; i < RingPointCount; i++)
        {
            var angle = Mathf.Tau * i / RingPointCount;
            _ring.AddPoint(Center + Vector2.FromAngle(angle) * Radius);
        }
    }
}

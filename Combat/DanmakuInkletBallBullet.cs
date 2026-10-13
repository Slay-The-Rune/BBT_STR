using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

internal enum DanmakuInkletBallKind
{
    Drift,
    Source,
    Billiard,
    Body,
}

internal enum DanmakuInkletBallPhase
{
    Idle,
    Fall,
    Rest,
    Live,
}

internal sealed class DanmakuInkletRuntime
{
    internal DanmakuInkletBallKind Kind { get; init; }

    internal Vector2 Center { get; set; }

    internal Vector2 Velocity { get; set; }

    internal Vector2 Spawn { get; set; }

    internal Vector2 Target { get; set; }

    internal float FallT { get; set; }

    internal DanmakuInkletBallPhase Phase { get; set; }

    internal float Radius { get; set; }

    internal bool Cue { get; init; }

    internal int Number { get; init; }

    internal bool Armed { get; set; } = true;

    internal bool Sunk { get; set; }

    internal float LaneY { get; set; }

    internal float DriftT { get; set; }

    internal int Dir { get; set; } = 1;
}

/// <summary>墨宝弹体：水平漂移墨滴、三菱合成后的墨球、台球墨宝、俯冲本体判定。</summary>
internal static class DanmakuInkletBallBullet
{
    internal const string TypeId = "inklet_ball";

    internal const float GrazePoints = 1f;

    internal const float DriftSpeedPxPerSec = 270f;

    internal const float DriftAmpPx = 16f;

    internal const float DriftOmega = 5.5f;

    internal const float BallRadiusPx = 9f;

    internal const float CueSpeedPxPerSec = 860f;

    private const float FallSeconds = 0.55f;

    private const float WallRestitution = 0.96f;

    private const float FrictionPerSec = 0.14f;

    private const float PocketMouthPx = 20f;

    private const float PocketCapturePx = 12f;

    private const float PocketPullPxPerSec = 520f;

    private static readonly List<DanmakuBullet> LiveBalls = [];

    private static Texture2D? _circle;

    private static CanvasItemMaterial? _additive;

    internal static bool PhysicsActive { get; set; }

    internal static Rect2 WorldBounds { get; set; }

    internal static Vector2[] Pockets { get; set; } = [];

    internal static void ClearWorld()
    {
        PhysicsActive = false;
        Pockets = [];
        WorldBounds = default;
        LiveBalls.Clear();
    }

    internal static DanmakuBullet SpawnDrift(
        DanmakuBulletField field,
        Vector2 origin,
        float laneY,
        int direction,
        int damage,
        MonsterModel source)
    {
        var radius = 8f;
        var size = new Vector2(radius * 2f, radius * 2f);
        var runtime = new DanmakuInkletRuntime
        {
            Kind = DanmakuInkletBallKind.Drift,
            Center = origin,
            Spawn = origin,
            Radius = radius,
            LaneY = laneY,
            Dir = direction < 0 ? -1 : 1,
            Armed = true,
        };
        return Spawn(field, runtime, size, damage, source);
    }

    internal static DanmakuBullet SpawnSource(DanmakuBulletField field, Vector2 center, MonsterModel source)
    {
        var radius = 26f;
        var size = new Vector2(radius * 2f, radius * 2f);
        var runtime = new DanmakuInkletRuntime
        {
            Kind = DanmakuInkletBallKind.Source,
            Center = center,
            Radius = radius,
            Armed = false,
        };
        return Spawn(field, runtime, size, 0, source);
    }

    internal static DanmakuBullet SpawnBilliard(
        DanmakuBulletField field,
        Vector2 spawn,
        Vector2 target,
        bool cue,
        int number,
        int damage,
        MonsterModel source)
    {
        var size = new Vector2(BallRadiusPx * 2f, BallRadiusPx * 2f);
        var runtime = new DanmakuInkletRuntime
        {
            Kind = DanmakuInkletBallKind.Billiard,
            Center = spawn,
            Spawn = spawn,
            Target = target,
            Radius = BallRadiusPx,
            Cue = cue,
            Number = number,
            Phase = DanmakuInkletBallPhase.Fall,
            Armed = false,
        };
        return Spawn(field, runtime, size, damage, source);
    }

    internal static DanmakuBullet SpawnBody(DanmakuBulletField field, float radius, int damage, MonsterModel source)
    {
        var size = new Vector2(radius * 2f, radius * 2f);
        var runtime = new DanmakuInkletRuntime
        {
            Kind = DanmakuInkletBallKind.Body,
            Radius = radius,
            Armed = false,
        };
        return Spawn(field, runtime, size, damage, source);
    }

    internal static void TickAll(DanmakuBulletField field, float delta)
    {
        if (delta <= 0f)
            return;

        var bullets = new List<DanmakuBullet>();
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.TypeId == TypeId)
                bullets.Add(bullet);
        });

        LiveBalls.Clear();
        foreach (var bullet in bullets)
        {
            var runtime = bullet.InkletRuntime;
            if (runtime == null)
                continue;

            switch (runtime.Kind)
            {
                case DanmakuInkletBallKind.Drift:
                    TickDrift(bullet, runtime, delta);
                    break;
                case DanmakuInkletBallKind.Source:
                    TickSource(bullet, runtime, delta);
                    break;
                case DanmakuInkletBallKind.Billiard:
                    TickBilliard(bullet, runtime, delta);
                    break;
                case DanmakuInkletBallKind.Body:
                    ApplyCenter(bullet, runtime);
                    break;
            }
        }

        if (PhysicsActive && LiveBalls.Count > 0)
            StepBilliards(delta);

        foreach (var bullet in bullets)
        {
            if (bullet.Consumed || bullet.InkletRuntime is not { Armed: true, Sunk: false } runtime)
                continue;

            RefreshRepeatHits(bullet, runtime);
        }
    }

    internal static bool CanDamage(DanmakuBullet bullet) =>
        bullet.InkletRuntime is { Armed: true, Sunk: false } && bullet.Damage > 0;

    internal static bool CanGraze(DanmakuBullet bullet) =>
        bullet.InkletRuntime is { Armed: true, Sunk: false } && bullet.GrazePoints > 0f;

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var runtime = data.InkletRuntime;
        if (runtime?.Kind == DanmakuInkletBallKind.Body)
        {
            return new Control
            {
                Name = "InkletBodyHit",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };
        }

        var size = data.VisualSize;
        var node = new Control
        {
            Name = "InkletBall",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = size,
            Size = size,
            Position = data.Position,
            ZIndex = runtime?.Cue == true || runtime?.Kind == DanmakuInkletBallKind.Source ? 2 : 1,
        };

        if (runtime?.Cue == true)
        {
            var haloSize = size * 1.9f;
            node.AddChildSafely(new TextureRect
            {
                Name = "Halo",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = CircleTexture(),
                Material = AdditiveMaterial(),
                Modulate = new Color(0.7f, 0.92f, 1f, 0.8f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = haloSize,
                Position = (size - haloSize) * 0.5f,
            });
        }

        var tint = runtime?.Kind == DanmakuInkletBallKind.Drift
            ? new Color(0.06f, 0.06f, 0.08f)
            : new Color(0.02f, 0.02f, 0.03f);
        node.AddChildSafely(new TextureRect
        {
            Name = "Sprite",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = CircleTexture(),
            Modulate = tint,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = size,
        });

        if (runtime?.Kind == DanmakuInkletBallKind.Source)
        {
            var glint = size * 0.28f;
            node.AddChildSafely(new TextureRect
            {
                Name = "Glint",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = CircleTexture(),
                Modulate = new Color(1f, 1f, 1f, 0.8f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = glint,
                Position = size * new Vector2(0.22f, 0.16f),
            });
        }

        if (runtime is { Number: > 0 })
        {
            var label = new Label
            {
                Name = "Num",
                Text = runtime.Number.ToString(),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Position = new Vector2(-6f, -16f),
                Size = new Vector2(size.X + 12f, 16f),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            label.AddThemeFontSizeOverride("font_size", 13);
            label.AddThemeColorOverride("font_color", Colors.White);
            label.AddThemeColorOverride("font_outline_color", Colors.Black);
            label.AddThemeConstantOverride("outline_size", 4);
            node.AddChildSafely(label);
        }

        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        if (!GodotObject.IsInstanceValid(node))
            return;

        node.Position = data.Position;
        if (node.GetNodeOrNull<CanvasItem>("Halo") is not { } halo)
            return;

        var pulse = 0.4f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.GetTicksMsec() / 1000f * 6.5f));
        halo.Modulate = new Color(0.7f, 0.92f, 1f, pulse);
    }

    private static DanmakuBullet Spawn(
        DanmakuBulletField field,
        DanmakuInkletRuntime runtime,
        Vector2 size,
        int damage,
        MonsterModel source)
    {
        var bullet = new DanmakuBullet
        {
            TypeId = TypeId,
            Position = runtime.Center - size * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = size,
            HitboxSize = size,
            TexturePath = string.Empty,
            GrazePoints = runtime.Kind == DanmakuInkletBallKind.Source ? 0f : GrazePoints,
            Indestructible = runtime.Kind != DanmakuInkletBallKind.Drift,
            Damage = damage,
            DamageSource = source,
            InkletRuntime = runtime,
        };
        field.Spawn(bullet, source);
        return bullet;
    }

    private static void TickDrift(DanmakuBullet bullet, DanmakuInkletRuntime runtime, float delta)
    {
        runtime.DriftT += delta;
        var settle = Mathf.Clamp(runtime.DriftT / 0.28f, 0f, 1f);
        var eased = 1f - Mathf.Pow(1f - settle, 2f);
        var baseY = Mathf.Lerp(runtime.Spawn.Y, runtime.LaneY, eased);
        runtime.Center = new Vector2(
            runtime.Center.X + runtime.Dir * DriftSpeedPxPerSec * delta,
            baseY + Mathf.Sin(runtime.DriftT * DriftOmega + runtime.LaneY * 0.07f) * DriftAmpPx);
        ApplyCenter(bullet, runtime);

        var bounds = WorldBounds;
        var margin = 48f;
        if (runtime.Center.X < bounds.Position.X - margin
            || runtime.Center.X > bounds.End.X + margin
            || runtime.Center.Y < bounds.Position.Y - margin
            || runtime.Center.Y > bounds.End.Y + margin)
        {
            bullet.Consumed = true;
        }
    }

    private static void TickSource(DanmakuBullet bullet, DanmakuInkletRuntime runtime, float delta)
    {
        runtime.DriftT += delta;
        var bob = Mathf.Sin(runtime.DriftT * 2.4f) * 3f;
        bullet.Position = runtime.Center + new Vector2(0f, bob) - bullet.VisualSize * 0.5f;
    }

    private static void TickBilliard(DanmakuBullet bullet, DanmakuInkletRuntime runtime, float delta)
    {
        if (runtime.Sunk)
        {
            bullet.Consumed = true;
            return;
        }

        if (runtime.Phase == DanmakuInkletBallPhase.Fall)
        {
            runtime.FallT += delta;
            var u = Mathf.Clamp(runtime.FallT / FallSeconds, 0f, 1f);
            runtime.Center = runtime.Spawn.Lerp(runtime.Target, u * u);
            if (u >= 1f)
            {
                runtime.Center = runtime.Target;
                runtime.Velocity = Vector2.Zero;
                runtime.Phase = DanmakuInkletBallPhase.Rest;
            }
        }
        else if (runtime.Phase == DanmakuInkletBallPhase.Live && PhysicsActive)
        {
            LiveBalls.Add(bullet);
        }

        ApplyCenter(bullet, runtime);
    }

    private static void StepBilliards(float delta)
    {
        var left = delta;
        while (left > 0.0001f)
        {
            var step = Mathf.Min(left, 1f / 90f);
            Substep(step);
            left -= step;
        }

        foreach (var bullet in LiveBalls)
        {
            if (bullet.InkletRuntime is { } runtime)
                ApplyCenter(bullet, runtime);
        }
    }

    private static void Substep(float delta)
    {
        foreach (var bullet in LiveBalls)
        {
            var runtime = bullet.InkletRuntime;
            if (runtime == null || runtime.Sunk)
                continue;

            runtime.Velocity *= Mathf.Exp(-FrictionPerSec * delta);
            if (TryPocket(runtime, delta))
            {
                runtime.Sunk = true;
                bullet.Consumed = true;
                continue;
            }

            runtime.Center += runtime.Velocity * delta;
            BounceWalls(runtime);
        }

        for (var n = 0; n < 3; n++)
        {
            for (var i = 0; i < LiveBalls.Count; i++)
            {
                var a = LiveBalls[i].InkletRuntime;
                if (a == null || a.Sunk)
                    continue;

                for (var j = i + 1; j < LiveBalls.Count; j++)
                {
                    var b = LiveBalls[j].InkletRuntime;
                    if (b == null || b.Sunk)
                        continue;

                    Collide(a, b);
                }
            }
        }
    }

    private static bool TryPocket(DanmakuInkletRuntime runtime, float delta)
    {
        foreach (var pocket in Pockets)
        {
            var toPocket = pocket - runtime.Center;
            var distance = toPocket.Length();
            if (distance < 0.01f)
                return true;

            var approaching = runtime.Velocity.Dot(toPocket) > 0f;
            if (!approaching || distance > PocketMouthPx)
                continue;

            if (distance <= PocketCapturePx)
                return true;

            runtime.Velocity += toPocket / distance * PocketPullPxPerSec * delta;
            return false;
        }

        return false;
    }

    private static void BounceWalls(DanmakuInkletRuntime runtime)
    {
        if (IsInPocketMouth(runtime))
            return;

        var bounds = WorldBounds;
        var radius = runtime.Radius;
        if (runtime.Center.X < bounds.Position.X + radius)
        {
            runtime.Center = new Vector2(bounds.Position.X + radius, runtime.Center.Y);
            if (runtime.Velocity.X < 0f)
                runtime.Velocity = new Vector2(-runtime.Velocity.X * WallRestitution, runtime.Velocity.Y);
        }
        else if (runtime.Center.X > bounds.End.X - radius)
        {
            runtime.Center = new Vector2(bounds.End.X - radius, runtime.Center.Y);
            if (runtime.Velocity.X > 0f)
                runtime.Velocity = new Vector2(-runtime.Velocity.X * WallRestitution, runtime.Velocity.Y);
        }

        if (runtime.Center.Y < bounds.Position.Y + radius)
        {
            runtime.Center = new Vector2(runtime.Center.X, bounds.Position.Y + radius);
            if (runtime.Velocity.Y < 0f)
                runtime.Velocity = new Vector2(runtime.Velocity.X, -runtime.Velocity.Y * WallRestitution);
        }
        else if (runtime.Center.Y > bounds.End.Y - radius)
        {
            runtime.Center = new Vector2(runtime.Center.X, bounds.End.Y - radius);
            if (runtime.Velocity.Y > 0f)
                runtime.Velocity = new Vector2(runtime.Velocity.X, -runtime.Velocity.Y * WallRestitution);
        }
    }

    private static bool IsInPocketMouth(DanmakuInkletRuntime runtime)
    {
        foreach (var pocket in Pockets)
        {
            var toPocket = pocket - runtime.Center;
            if (toPocket.Length() <= PocketMouthPx && runtime.Velocity.Dot(toPocket) > 0f)
                return true;
        }

        return false;
    }

    private static void Collide(DanmakuInkletRuntime a, DanmakuInkletRuntime b)
    {
        var delta = b.Center - a.Center;
        var distance = delta.Length();
        var min = a.Radius + b.Radius;
        if (distance >= min)
            return;

        var normal = distance > 0.001f ? delta / distance : Vector2.Right;
        var overlap = min - distance;
        a.Center -= normal * (overlap * 0.5f);
        b.Center += normal * (overlap * 0.5f);

        var approach = (a.Velocity - b.Velocity).Dot(normal);
        if (approach <= 0f)
            return;

        a.Velocity -= approach * normal;
        b.Velocity += approach * normal;
    }

    private static void ApplyCenter(DanmakuBullet bullet, DanmakuInkletRuntime runtime) =>
        bullet.Position = runtime.Center - bullet.VisualSize * 0.5f;

    private static void RefreshRepeatHits(DanmakuBullet bullet, DanmakuInkletRuntime runtime)
    {
        var soul = DanmakuArenaHost.Arena?.LocalSoul;
        var overlapping = soul != null
            && GodotObject.IsInstanceValid(soul.Node)
            && CircleIntersectsRect(runtime.Center, runtime.Radius, soul.GetHitbox());
        if (!overlapping)
        {
            bullet.HitPlayerNetIds.Clear();
            return;
        }

        var now = Time.GetTicksMsec();
        bullet.HitPlayerNetIds.RemoveWhere(id => !DanmakuInvulnerability.IsInvulnerable(id, now));
    }

    private static bool CircleIntersectsRect(Vector2 center, float radius, Rect2 rect)
    {
        var closest = new Vector2(
            Mathf.Clamp(center.X, rect.Position.X, rect.End.X),
            Mathf.Clamp(center.Y, rect.Position.Y, rect.End.Y));
        return center.DistanceSquaredTo(closest) <= radius * radius;
    }

    internal static Texture2D CircleTexture()
    {
        if (_circle != null && GodotObject.IsInstanceValid(_circle))
            return _circle;

        const int size = 32;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var center = (size - 1) * 0.5f;
        var radius = center - 0.25f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var distance = new Vector2(x - center, y - center).Length();
                var alpha = Mathf.Clamp(radius - distance + 0.75f, 0f, 1f);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        _circle = ImageTexture.CreateFromImage(image);
        return _circle;
    }

    private static CanvasItemMaterial AdditiveMaterial()
    {
        _additive ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        return _additive;
    }
}

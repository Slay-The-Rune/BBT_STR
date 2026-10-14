using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// 饮水机雨 <c>special == 1</c> 的运行时。逻辑按
/// <c>obj_watercooler_bullet_rainball</c> 的 Step 逐帧搬，一帧 = 1/30 秒。
/// </summary>
internal sealed class DanmakuInkletRainState
{
    internal float Size { get; set; } = 1f;

    internal int Timer { get; set; }

    internal int Count { get; set; }

    internal int Siner { get; set; }

    internal int Side { get; set; } = 1;

    internal float XStart { get; set; }

    internal float YStart { get; set; }

    internal float Dist { get; set; }

    internal float Speed { get; set; }

    internal float Angle { get; set; }

    internal float Alpha { get; set; } = 1f;

    internal int Frames { get; set; }

    internal float Accum { get; set; }

    internal int Regraze { get; set; }
}

/// <summary>三只墨宝合成后的水平漂移：一颗水球加向心雨滴。</summary>
internal static class DanmakuInkletRain
{
    internal const int TotalFrames = 300;

    internal const float StepSeconds = 1f / 30f;

    private const int Threshold = 3;

    private const float SpawnDistance = 150f;

    private const float Gravity = 0.2f;

    private const float BallSpriteWidth = 40f;

    private const float BallOpaqueRadius = 13f;

    private const float BallScaleDivisor = 2f;

    private static readonly Vector2 BallOrigin = new(20f, 20f);

    private static readonly Vector2 DropOrigin = new(16f, 4f);

    private static readonly Vector2 DropSpriteSize = new(25f, 9f);

    private static readonly Vector2 SplashOrigin = new(24f, 48f);

    private static readonly Vector2 SplashSpriteSize = new(48f, 48f);

    /// <summary>手调碰撞盒 (11,3)–(19,5)，相对原点 (16,4)，含两端像素。</summary>
    private static readonly Rect2 DropMask = new(-5f, -1f, 9f, 3f);

    private static readonly List<Splash> Splashes = [];

    private static Texture2D? _ballTexture;

    private static Texture2D? _dropTexture;

    private static readonly Texture2D?[] SplashTextures = new Texture2D?[DanmakuBulletAssets.InkletRainSplashFrames];

    private static Control? _splashHost;

    private static bool _active;

    internal static bool IsFinished { get; private set; }

    internal static bool Begin(DanmakuBulletField field, Vector2 center, int damage, MonsterModel source)
    {
        Clear();
        var state = new DanmakuInkletRainState
        {
            Side = Random.Shared.Next(2) == 0 ? -1 : 1,
            XStart = center.X,
            YStart = center.Y,
        };
        var runtime = new DanmakuInkletRuntime
        {
            Kind = DanmakuInkletBallKind.Rainball,
            Center = center,
            Radius = HurtRadius(state.Size),
            Armed = true,
            Rain = state,
        };
        var ball = DanmakuInkletBallBullet.TrySpawn(field, runtime, new Vector2(BallSpriteWidth, BallSpriteWidth), damage, source);
        if (ball == null)
            return false;

        _splashHost = new Control
        {
            Name = "InkletRainSplash",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 5,
        };
        field.Node.AddChildSafely(_splashHost);
        _active = true;
        IsFinished = false;
        return true;
    }

    internal static void Clear()
    {
        _active = false;
        IsFinished = false;
        Splashes.Clear();
        if (_splashHost != null && GodotObject.IsInstanceValid(_splashHost))
            _splashHost.QueueFree();
        _splashHost = null;
    }

    internal static bool UsesPreciseHit(DanmakuBullet bullet) =>
        bullet.InkletRuntime?.Kind is DanmakuInkletBallKind.Rainball or DanmakuInkletBallKind.Raindrop;

    internal static bool Touches(DanmakuBullet bullet, Rect2 soul)
    {
        var runtime = bullet.InkletRuntime;
        var rain = runtime?.Rain;
        if (runtime == null || rain == null)
            return false;

        if (runtime.Kind == DanmakuInkletBallKind.Rainball)
            return CircleIntersects(runtime.Center, HurtRadius(rain.Size), soul);

        var angle = rain.Angle + 180f;
        return ObbOverlapsAabb(runtime.Center, angle, DropMask, soul);
    }

    internal static void Tick(DanmakuBulletField field, float delta)
    {
        if (!_active || IsFinished || delta <= 0f)
            return;

        DanmakuBullet? ball = null;
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.InkletRuntime?.Kind == DanmakuInkletBallKind.Rainball)
                ball = bullet;
        });
        if (ball?.InkletRuntime?.Rain is not { } state)
        {
            IsFinished = true;
            return;
        }

        state.Accum += delta;
        var steps = 0;
        while (state.Accum >= StepSeconds && steps < 6 && !IsFinished)
        {
            state.Accum -= StepSeconds;
            StepFrame(field, ball, state);
            steps++;
        }

        if (state.Accum > StepSeconds * 6f)
            state.Accum = StepSeconds * 6f;
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var rainball = data.InkletRuntime?.Kind == DanmakuInkletBallKind.Rainball;
        var spriteSize = rainball ? new Vector2(BallSpriteWidth, BallSpriteWidth) : DropSpriteSize;
        var origin = rainball ? BallOrigin : DropOrigin;
        var node = new Control
        {
            Name = rainball ? "InkletRainball" : "InkletRaindrop",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = spriteSize,
            PivotOffset = origin,
            ZIndex = rainball ? 2 : 1,
        };
        var texture = rainball ? BallTexture() : DropTexture();
        node.AddChildSafely(new TextureRect
        {
            Name = "Sprite",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = spriteSize,
            Modulate = Colors.White,
        });
        if (texture == null)
        {
            node.AddChildSafely(new ColorRect
            {
                Name = "Fallback",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = new Color(0.94f, 0.94f, 0.94f, rainball ? 1f : 0f),
                Size = spriteSize,
            });
        }

        SyncVisual(node, data);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        var runtime = data.InkletRuntime;
        var rain = runtime?.Rain;
        if (runtime == null || rain == null || !GodotObject.IsInstanceValid(node))
            return;

        if (runtime.Kind == DanmakuInkletBallKind.Rainball)
        {
            var scale = rain.Size / BallScaleDivisor;
            node.Scale = new Vector2(scale, scale);
            node.Rotation = 0f;
            node.Position = runtime.Center - BallOrigin;
            return;
        }

        node.Scale = Vector2.One;
        node.Rotation = -Mathf.DegToRad(rain.Angle + 180f);
        node.Position = runtime.Center - DropOrigin;
        var alpha = Mathf.Clamp(rain.Alpha, 0f, 1f);
        if (node.GetNodeOrNull<CanvasItem>("Sprite") is { } sprite)
            sprite.Modulate = new Color(1f, 1f, 1f, alpha);
        if (node.GetNodeOrNull<CanvasItem>("Fallback") is { } fallback)
            fallback.Modulate = new Color(1f, 1f, 1f, alpha);
    }

    private static void StepFrame(DanmakuBulletField field, DanmakuBullet ball, DanmakuInkletRainState state)
    {
        TickSplashes();
        var framesLeft = TotalFrames - state.Frames;
        state.Timer++;
        if (state.Timer >= Threshold)
            SpawnDrop(field, ball, state);

        var drops = new List<DanmakuBullet>();
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.InkletRuntime?.Kind == DanmakuInkletBallKind.Raindrop)
                drops.Add(bullet);
        });

        DanmakuBullet? absorb = null;
        foreach (var drop in drops)
        {
            var dropRuntime = drop.InkletRuntime;
            var rain = dropRuntime?.Rain;
            if (dropRuntime == null || rain == null)
                continue;

            rain.Alpha += 0.1f;
            rain.Speed += Gravity;
            rain.Dist -= rain.Speed;
            dropRuntime.Center = BallCenter(ball) + LengthDir(rain.Dist, rain.Angle);
            ApplyDropAabb(drop, dropRuntime.Center, rain.Angle + 180f);
            if (rain.Dist <= AbsorbRadius(state.Size))
                absorb = drop;
        }

        if (absorb is { InkletRuntime: { Rain: { } absorbed } runtime })
        {
            state.Size += 0.05f;
            if (framesLeft >= 10)
                AddSplash(runtime.Center, absorbed.Angle + 270f);
            absorb.Consumed = true;
        }

        state.Regraze++;
        if (state.Regraze >= 10)
        {
            state.Regraze = 0;
            ball.HasEnteredGrazeMask = false;
        }

        state.Siner++;
        var siner = state.Siner;
        var center = ball.InkletRuntime!;
        center.Center = new Vector2(
            state.XStart + Mathf.Sin(siner / 10f) * (siner / 10f) * state.Side,
            state.YStart);
        center.Radius = HurtRadius(state.Size);
        var hurt = center.Radius * 2f;
        ball.Position = center.Center - new Vector2(hurt, hurt) * 0.5f;
        ball.HitboxSize = new Vector2(hurt, hurt);

        state.Frames++;
        if (state.Frames >= TotalFrames)
            IsFinished = true;
    }

    private static void SpawnDrop(DanmakuBulletField field, DanmakuBullet ball, DanmakuInkletRainState state)
    {
        var heart = HeartAngle(BallCenter(ball), HeartCenter());
        var angle = (float)Random.Shared.Next(360);
        if (state.Count == 4)
            angle = heart + ((float)Random.Shared.NextDouble() * 60f - 30f);
        if (state.Count == 5)
        {
            angle = heart;
            state.Count = 0;
        }

        var origin = BallCenter(ball) + LengthDir(SpawnDistance, angle);
        if (ball.DamageSource is { } source)
        {
            var runtime = new DanmakuInkletRuntime
            {
                Kind = DanmakuInkletBallKind.Raindrop,
                Center = origin,
                Armed = true,
                Rain = new DanmakuInkletRainState
                {
                    Dist = SpawnDistance,
                    Speed = 0f,
                    Angle = angle,
                    Alpha = 0f,
                },
            };
            var drop = DanmakuInkletBallBullet.TrySpawn(field, runtime, DropSpriteSize, ball.Damage, source);
            if (drop != null)
                ApplyDropAabb(drop, origin, angle + 180f);
        }

        state.Count++;
        state.Timer = 0;
    }

    private static Vector2 BallCenter(DanmakuBullet ball) =>
        ball.InkletRuntime?.Center ?? Vector2.Zero;

    private static void ApplyDropAabb(DanmakuBullet drop, Vector2 origin, float imageAngle)
    {
        var bounds = ObbAabb(origin, imageAngle, DropMask);
        drop.Position = bounds.Position;
        drop.HitboxSize = bounds.Size;
    }

    private static void AddSplash(Vector2 origin, float gmAngle)
    {
        if (_splashHost == null || !GodotObject.IsInstanceValid(_splashHost))
            return;

        var node = new Control
        {
            Name = "Splash",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = SplashSpriteSize,
            PivotOffset = SplashOrigin,
            Scale = new Vector2(0.5f, 0.5f),
            Rotation = -Mathf.DegToRad(gmAngle),
            Position = origin - SplashOrigin,
        };
        var texture = SplashTexture(0);
        node.AddChildSafely(new TextureRect
        {
            Name = "Sprite",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = SplashSpriteSize,
        });
        if (texture == null)
        {
            node.AddChildSafely(new ColorRect
            {
                Name = "Fallback",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = new Color(0.94f, 0.94f, 0.94f, 0.85f),
                Size = new Vector2(16f, 40f),
                Position = new Vector2(16f, 4f),
            });
        }

        _splashHost.AddChildSafely(node);
        Splashes.Add(new Splash(node));
    }

    private static void TickSplashes()
    {
        for (var i = Splashes.Count - 1; i >= 0; i--)
        {
            var splash = Splashes[i];
            splash.Frame++;
            if (splash.Frame >= DanmakuBulletAssets.InkletRainSplashFrames
                || !GodotObject.IsInstanceValid(splash.Node))
            {
                if (GodotObject.IsInstanceValid(splash.Node))
                    splash.Node.QueueFree();
                Splashes.RemoveAt(i);
                continue;
            }

            if (splash.Node.GetNodeOrNull<TextureRect>("Sprite") is { } sprite)
                sprite.Texture = SplashTexture(splash.Frame);
        }
    }

    private static float HurtRadius(float size) => BallOpaqueRadius * (size / BallScaleDivisor);

    private static float AbsorbRadius(float size) => BallSpriteWidth * (size / BallScaleDivisor) * 0.5f;

    private static Vector2 LengthDir(float length, float degrees)
    {
        var radians = Mathf.DegToRad(degrees);
        return new Vector2(Mathf.Cos(radians) * length, -Mathf.Sin(radians) * length);
    }

    private static float HeartAngle(Vector2 from, Vector2 heart)
    {
        var delta = heart - from;
        if (delta.LengthSquared() < 0.01f)
            return 0f;

        return Mathf.RadToDeg(Mathf.Atan2(from.Y - heart.Y, heart.X - from.X));
    }

    private static Vector2 HeartCenter()
    {
        var arena = DanmakuArenaHost.Arena;
        if (arena == null)
            return Vector2.Zero;

        DanmakuSoul? chosen = null;
        var bestId = ulong.MaxValue;
        foreach (var soul in arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node) || !soul.ParticipatesInDanmaku)
                continue;

            var id = soul.BoundPlayerNetId ?? ulong.MaxValue;
            if (chosen != null && id >= bestId)
                continue;

            chosen = soul;
            bestId = id;
        }

        chosen ??= arena.LocalSoul;
        if (chosen == null || !GodotObject.IsInstanceValid(chosen.Node))
            return arena.BulletCoordinateBounds.GetCenter();

        return chosen.GetHitbox().GetCenter();
    }

    private static bool CircleIntersects(Vector2 center, float radius, Rect2 rect)
    {
        var closest = new Vector2(
            Mathf.Clamp(center.X, rect.Position.X, rect.End.X),
            Mathf.Clamp(center.Y, rect.Position.Y, rect.End.Y));
        return center.DistanceSquaredTo(closest) <= radius * radius;
    }

    private static bool ObbOverlapsAabb(Vector2 origin, float degrees, Rect2 local, Rect2 aabb)
    {
        var radians = Mathf.DegToRad(degrees);
        var cos = Mathf.Cos(radians);
        var sin = Mathf.Sin(radians);
        var axisX = new Vector2(cos, -sin);
        var axisY = new Vector2(sin, cos);
        var localCenter = local.Position + local.Size * 0.5f;
        var worldCenter = origin + axisX * localCenter.X + axisY * localCenter.Y;
        var half = local.Size * 0.5f;
        var aabbCenter = aabb.GetCenter();
        var aabbHalf = aabb.Size * 0.5f;

        bool Separated(Vector2 axis)
        {
            var length = axis.Length();
            if (length < 0.0001f)
                return false;

            axis /= length;
            var dist = Mathf.Abs((worldCenter - aabbCenter).Dot(axis));
            var obb = half.X * Mathf.Abs(axisX.Dot(axis)) + half.Y * Mathf.Abs(axisY.Dot(axis));
            var box = aabbHalf.X * Mathf.Abs(axis.X) + aabbHalf.Y * Mathf.Abs(axis.Y);
            return dist > obb + box;
        }

        return !Separated(axisX)
            && !Separated(axisY)
            && !Separated(Vector2.Right)
            && !Separated(Vector2.Down);
    }

    private static Rect2 ObbAabb(Vector2 origin, float degrees, Rect2 local)
    {
        var radians = Mathf.DegToRad(degrees);
        var cos = Mathf.Cos(radians);
        var sin = Mathf.Sin(radians);
        var axisX = new Vector2(cos, -sin);
        var axisY = new Vector2(sin, cos);
        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        Span<Vector2> corners =
        [
            local.Position,
            new Vector2(local.End.X, local.Position.Y),
            local.End,
            new Vector2(local.Position.X, local.End.Y),
        ];
        foreach (var corner in corners)
        {
            var world = origin + axisX * corner.X + axisY * corner.Y;
            min = new Vector2(Mathf.Min(min.X, world.X), Mathf.Min(min.Y, world.Y));
            max = new Vector2(Mathf.Max(max.X, world.X), Mathf.Max(max.Y, world.Y));
        }

        return new Rect2(min, max - min);
    }

    private static Texture2D? BallTexture() => Load(DanmakuBulletAssets.InkletRainBall, ref _ballTexture);

    private static Texture2D? DropTexture() => Load(DanmakuBulletAssets.InkletRaindrop, ref _dropTexture);

    private static Texture2D? SplashTexture(int frame)
    {
        frame = Mathf.Clamp(frame, 0, DanmakuBulletAssets.InkletRainSplashFrames - 1);
        return Load(DanmakuBulletAssets.InkletRainSplash(frame), ref SplashTextures[frame]);
    }

    private static Texture2D? Load(string path, ref Texture2D? cache)
    {
        if (cache != null && GodotObject.IsInstanceValid(cache))
            return cache;

        if (!ResourceLoader.Exists(path))
            return null;

        cache = GD.Load<Texture2D>(path);
        return cache;
    }

    private sealed class Splash(Control node)
    {
        internal Control Node { get; } = node;

        internal int Frame { get; set; }
    }
}

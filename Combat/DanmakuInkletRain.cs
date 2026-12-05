using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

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
    internal uint DropIndex { get; set; }
    internal Random DropRandom { get; set; } = Random.Shared;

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

    /// <summary>雨滴生成间隔，帧。原来 3。弹变大后拉长，同时在场的大约少四成。</summary>
    private const int DropSpawnIntervalFrames = 5;

    private const float SpawnDistance = 150f;

    private const float Gravity = 0.2f;

    private const float BallSpriteWidth = 40f;

    private const float BallOpaqueRadius = 13f;

    private const float BallScaleDivisor = 2f;

    private static readonly Vector2 BallOrigin = new(20f, 20f);

    private static readonly Vector2 SplashOrigin = new(24f, 48f);

    private static readonly Vector2 SplashSpriteSize = new(48f, 48f);

    private static readonly List<Splash> Splashes = [];

    private static readonly List<Streak> BirthStreaks = [];

    private static readonly Texture2D?[] SplashTextures = new Texture2D?[DanmakuBulletAssets.InkletRainSplashFrames];

    private static Control? _splashHost;

    private static Node2D? _birthRoot;

    private static CanvasItem? _afterglow;

    private static CanvasItem? _pendingAfterglow;

    private const float BurstSeconds = 1.15f;

    private const float BurstPopSeconds = 0.28f;

    private const float WindSeconds = 0.9f;

    /// <summary>爆开碎弹颗数。原来 22。</summary>
    private const int BurstCount = 13;

    /// <summary>爆开碎弹初速下限，像素/秒。原来 260，慢 35%。</summary>
    private const float BurstSpeedMin = 169f;

    /// <summary>爆开碎弹初速的随机加成，像素/秒。原来 300，慢 35%。</summary>
    private const float BurstSpeedSpread = 195f;

    private const int DrainFrameCap = 180;

    /// <summary>爆开碎弹原来的暗核直径。三只时的雨滴和碎弹都从这颗暗墨弹放大。</summary>
    private const float InkBulletDiameter = 11f;

    /// <summary>三只存活时，雨滴和爆开碎弹相对标准暗墨弹的显示直径倍率。</summary>
    private const float ThreeAliveBulletScale = 3f;

    /// <summary>碰撞直径占暗核显示直径的比例。外圈光晕不记为命中。</summary>
    private const float ThreeAliveHitboxRatio = 0.75f;

    private const float ScaledBulletDiameter = InkBulletDiameter * ThreeAliveBulletScale;

    private const float ScaledHitDiameter = ScaledBulletDiameter * ThreeAliveHitboxRatio;

    private const float ScaledHitRadius = ScaledHitDiameter * 0.5f;

    private static readonly Vector2 BulletOrigin = new(ScaledBulletDiameter * 0.5f, ScaledBulletDiameter * 0.5f);

    private static bool _active;

    private static bool _winding;

    private static float _windAge;

    private static bool _bursting;

    private static float _burstAge;

    private static Control? _shock;

    private static float _introAge;

    internal static bool IsFinished { get; private set; }

    internal static void KeepAfterglow(CanvasItem flash) => _pendingAfterglow = flash;

    internal static Control CreateBirthOrb(Vector2 center)
    {
        var node = new Control
        {
            Name = "InkletBirthOrb",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = new Vector2(BallSpriteWidth, BallSpriteWidth),
            PivotOffset = BallOrigin,
            Position = center - BallOrigin,
            Scale = new Vector2(0.04f, 0.04f),
            ZAsRelative = false,
            ZIndex = 70,
        };
        AddRainballLayers(node);
        return node;
    }

    internal static bool Begin(DanmakuBulletField field, Vector2 center, int damage, MonsterModel source)
    {
        var afterglow = _pendingAfterglow;
        _pendingAfterglow = null;
        Clear();
        var state = new DanmakuInkletRainState
        {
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
        var ball = DanmakuInkletBallBullet.TrySpawn(
            field, runtime, new Vector2(BallSpriteWidth, BallSpriteWidth), damage, source, "inklet.rain.ball");
        if (ball == null)
        {
            FreeNode(afterglow);
            return false;
        }
        var runSeed = RunManager.Instance?.DebugOnlyGetState()?.Rng.Seed ?? 0UL;
        state.DropRandom = ball.NetworkKey?.CreateRandom("inklet.rain.drops", runSeed) ?? Random.Shared;
        state.Side = state.DropRandom.Next(2) == 0 ? -1 : 1;

        _afterglow = afterglow != null && GodotObject.IsInstanceValid(afterglow) ? afterglow : null;
        _introAge = 0f;
        SpawnBirth(field, center);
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
        _winding = false;
        _windAge = 0f;
        _bursting = false;
        _burstAge = 0f;
        _shock = null;
        IsFinished = false;
        _introAge = 0f;
        Splashes.Clear();
        BirthStreaks.Clear();
        if (_splashHost != null && GodotObject.IsInstanceValid(_splashHost))
            _splashHost.QueueFree();
        _splashHost = null;
        FreeNode(_birthRoot);
        _birthRoot = null;
        FreeNode(_afterglow);
        _afterglow = null;
    }

    internal static bool UsesPreciseHit(DanmakuBullet bullet) =>
        bullet.InkletRuntime?.Kind is DanmakuInkletBallKind.Rainball
            or DanmakuInkletBallKind.Raindrop
            or DanmakuInkletBallKind.Splinter
            or DanmakuInkletBallKind.Skid;

    internal static bool Touches(DanmakuBullet bullet, Rect2 soul)
    {
        var runtime = bullet.InkletRuntime;
        if (runtime == null)
            return false;

        if (runtime.Kind == DanmakuInkletBallKind.Skid)
            return CircleIntersects(runtime.Center, runtime.Radius, soul);

        var rain = runtime.Rain;
        if (rain == null)
            return false;

        if (runtime.Kind is DanmakuInkletBallKind.Splinter or DanmakuInkletBallKind.Raindrop)
            return CircleIntersects(runtime.Center, runtime.Radius, soul);

        if (runtime.Kind == DanmakuInkletBallKind.Rainball)
            return CircleIntersects(runtime.Center, HurtRadius(rain.Size), soul);

        return false;
    }

    internal static void Tick(DanmakuBulletField field, float delta)
    {
        if (!_active || IsFinished || delta <= 0f)
            return;

        _introAge += delta;
        FadeBirth();
        if (_winding)
        {
            TickWindup(field, delta);
            return;
        }

        if (_bursting)
        {
            TickBurst(field, delta);
            return;
        }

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
        while (state.Accum >= StepSeconds && steps < 6 && !IsFinished && !_bursting && !_winding)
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
        var kind = data.InkletRuntime?.Kind;
        var rainball = kind == DanmakuInkletBallKind.Rainball;
        var spriteSize = rainball
            ? new Vector2(BallSpriteWidth, BallSpriteWidth)
            : new Vector2(ScaledBulletDiameter, ScaledBulletDiameter);
        var origin = rainball ? BallOrigin : BulletOrigin;
        var node = new Control
        {
            Name = rainball ? "InkletRainball" : kind == DanmakuInkletBallKind.Splinter ? "InkletSplinter" : "InkletRaindrop",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = spriteSize,
            PivotOffset = origin,
            ZIndex = rainball ? 2 : 1,
        };
        if (rainball)
            AddRainballLayers(node);
        else
            AddRoundBulletLayers(node, origin);

        DanmakuInkletBallBullet.AttachInkRim(node, data.InkletRuntime);

        SyncVisual(node, data);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        var runtime = data.InkletRuntime;
        var rain = runtime?.Rain;
        if (runtime == null || rain == null || !GodotObject.IsInstanceValid(node))
            return;

        if (runtime.Kind == DanmakuInkletBallKind.Splinter)
        {
            node.Position = runtime.Center - BulletOrigin;
            var splinterAlpha = Mathf.Clamp(rain.Alpha, 0f, 1f);
            node.Modulate = new Color(1f, 1f, 1f, splinterAlpha);
            var born = Mathf.Clamp(runtime.FallT / 0.16f, 0f, 1f);
            var sprung = Mathf.Lerp(0.2f, 1f, 1f - (1f - born) * (1f - born));
            if (born >= 1f)
                sprung = 1f;
            else if (born > 0.72f)
                sprung = Mathf.Lerp(1.16f, 1f, (born - 0.72f) / 0.28f);
            node.Scale = data.VisualSize / ScaledBulletDiameter * sprung;
            node.Rotation = 0f;
            if (node.GetNodeOrNull<CanvasItem>("Glow") is { } splinterGlow)
                splinterGlow.Modulate = DanmakuInkletBallBullet.InkSphereGlowLive(0.5f + 0.5f * Mathf.Sin(Time.GetTicksMsec() / 1000f * 5.4f));
            DanmakuInkletBallBullet.SyncInkRim(node, runtime.Velocity.Length());
            KeepEyeLevel(node);
            return;
        }

        if (runtime.Kind == DanmakuInkletBallKind.Rainball)
        {
            if (_winding)
            {
                var windU = Mathf.Clamp(_windAge / WindSeconds, 0f, 1f);
                var beats = Mathf.Lerp(2.4f, 9.5f, windU * windU);
                var wave = 0.5f + 0.5f * Mathf.Sin(windU * beats * Mathf.Tau);
                var hold = Mathf.Clamp((windU - 0.76f) / 0.24f, 0f, 1f);
                var swell = Mathf.Lerp(1f, 1.14f, windU) * (1f + 0.075f * wave);
                swell = Mathf.Lerp(swell, 1.36f, hold);
                var body = rain.Size / BallScaleDivisor;
                var squeeze = Mathf.Lerp(1f, 0.88f, hold);
                node.Scale = new Vector2(body * swell, body * swell * squeeze);
                node.Modulate = Colors.White;
                node.Position = runtime.Center - BallOrigin;
                node.Rotation = 0f;
                if (node.GetNodeOrNull<CanvasItem>("Glow") is { } tautGlow)
                    tautGlow.Modulate = new Color(0.9f, 1f, 0.92f, 0.4f + 0.5f * windU + 0.15f * wave);
                if (node.GetNodeOrNull<CanvasItem>("Spec") is { } tautSpec)
                    tautSpec.Modulate = new Color(1f, 1f, 1f, 0.3f + 0.65f * Mathf.Max(windU, hold));
                if (node.GetNodeOrNull<CanvasItem>("Ring") is { } tautRing)
                    tautRing.Modulate = new Color(0.75f, 1f, 0.8f, 0.7f + 0.3f * hold);
                DanmakuInkletBallBullet.SyncInkRim(node, RainDriftPx(rain.Siner));
                return;
            }

            if (_bursting)
            {
                var pop = Mathf.Clamp(_burstAge / BurstPopSeconds, 0f, 1f);
                var body = rain.Size / BallScaleDivisor;
                float bulge;
                float fade;
                if (pop < 0.3f)
                {
                    var rise = pop / 0.3f;
                    bulge = Mathf.Lerp(1.28f, 1.95f, rise);
                    fade = 1f;
                }
                else
                {
                    var fall = (pop - 0.3f) / 0.7f;
                    bulge = Mathf.Lerp(1.95f, 0.12f, fall * fall);
                    fade = 1f - fall;
                }

                node.Scale = new Vector2(body * bulge, body * bulge * Mathf.Lerp(1f, 0.7f, pop));
                node.Modulate = new Color(1.15f, 1.15f, 1.15f, Mathf.Clamp(fade, 0f, 1f));
                node.Position = runtime.Center - BallOrigin;
                node.Rotation = 0f;
                if (node.GetNodeOrNull<CanvasItem>("Glow") is { } popGlow)
                    popGlow.Modulate = new Color(0.95f, 1f, 0.95f, Mathf.Clamp(fade, 0f, 1f));
                DanmakuInkletBallBullet.SyncInkRim(node, RainDriftPx(rain.Siner));
                return;
            }

            node.Modulate = Colors.White;
            var settle = Mathf.Clamp(_introAge / 0.28f, 0f, 1f);
            var mul = 1f + 0.12f * Mathf.Sin(settle * Mathf.Pi);
            var scale = rain.Size / BallScaleDivisor * mul;
            node.Scale = new Vector2(scale, scale);
            node.Rotation = 0f;
            node.Position = runtime.Center - BallOrigin;
            var bob = 0.5f + 0.5f * Mathf.Sin(Time.GetTicksMsec() / 1000f * 5.4f);
            if (node.GetNodeOrNull<CanvasItem>("Glow") is { } glow)
                glow.Modulate = DanmakuInkletBallBullet.InkSphereGlowLive(bob);
            DanmakuInkletBallBullet.SyncInkRim(node, RainDriftPx(rain.Siner));
            return;
        }

        node.Scale = Vector2.One;
        node.Rotation = 0f;
        node.Position = runtime.Center - BulletOrigin;
        var alpha = Mathf.Clamp(rain.Alpha, 0f, 1f);
        node.Modulate = new Color(1f, 1f, 1f, alpha);
        if (node.GetNodeOrNull<CanvasItem>("Glow") is { } dropGlow)
            dropGlow.Modulate = DanmakuInkletBallBullet.InkSphereGlowLive(0.5f + 0.5f * Mathf.Sin(Time.GetTicksMsec() / 1000f * 5.4f));
        DanmakuInkletBallBullet.SyncInkRim(node, rain.Speed / StepSeconds);
        KeepEyeLevel(node);
    }

    private static void StepFrame(DanmakuBulletField field, DanmakuBullet ball, DanmakuInkletRainState state)
    {
        TickSplashes();
        var framesLeft = TotalFrames - state.Frames;
        if (state.Frames < TotalFrames)
        {
            state.Timer++;
            if (state.Timer >= DropSpawnIntervalFrames)
                SpawnDrop(field, ball, state);
        }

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
            ApplyRoundHitbox(drop, dropRuntime.Center, dropRuntime.Radius);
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
        if (state.Frames < TotalFrames)
            return;

        if (CountDrops(field) == 0 || state.Frames >= TotalFrames + DrainFrameCap)
            BeginWindup(field, ball);
    }

    private static int CountDrops(DanmakuBulletField field)
    {
        var count = 0;
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.InkletRuntime?.Kind == DanmakuInkletBallKind.Raindrop)
                count++;
        });
        return count;
    }

    private static void BeginWindup(DanmakuBulletField field, DanmakuBullet ball)
    {
        if (_winding || _bursting)
            return;

        _winding = true;
        _windAge = 0f;
        _ = ball;
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.InkletRuntime?.Kind == DanmakuInkletBallKind.Raindrop)
                bullet.Consumed = true;
        });
    }

    private static void TickWindup(DanmakuBulletField field, float delta)
    {
        _windAge += delta;
        if (_windAge < WindSeconds)
            return;

        DanmakuBullet? ball = null;
        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.InkletRuntime?.Kind == DanmakuInkletBallKind.Rainball)
                ball = bullet;
        });
        if (ball == null)
        {
            _winding = false;
            IsFinished = true;
            return;
        }

        ReleaseBurst(field, ball);
    }

    private static void ReleaseBurst(DanmakuBulletField field, DanmakuBullet ball)
    {
        if (_bursting)
            return;

        _winding = false;
        _bursting = true;
        _burstAge = 0f;
        var center = ball.InkletRuntime?.Center ?? Vector2.Zero;
        if (ball.InkletRuntime is { } rainball)
            rainball.Armed = false;

        SpawnShockwave(center);
        if (ball.DamageSource is not { } source)
            return;

        var runSeed = RunManager.Instance?.DebugOnlyGetState()?.Rng.Seed ?? 0UL;
        var rng = ball.NetworkKey?.CreateRandom("inklet.rain.burst", runSeed) ?? Random.Shared;
        for (var i = 0; i < BurstCount; i++)
        {
            var angle = i * Mathf.Tau / BurstCount + (rng.NextSingle() - 0.5f) * 0.42f;
            var speed = BurstSpeedMin + rng.NextSingle() * BurstSpeedSpread;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            SpawnSplinter(field, source, ball.Damage, center + direction * (10f + rng.NextSingle() * 8f),
                direction * speed, "inklet.rain.burst", (uint)i, parent: ball);
        }
    }

    internal static DanmakuBullet? SpawnSplinter(
        DanmakuBulletField field, MonsterModel source, int damage, Vector2 center, Vector2 velocity,
        string site, uint ordinal, float scale = 1f, DanmakuBullet? parent = null)
    {
        var runtime = new DanmakuInkletRuntime
        {
            Kind = DanmakuInkletBallKind.Splinter,
            Center = center,
            Velocity = velocity,
            Radius = ScaledHitRadius * scale,
            Number = (int)ordinal,
            Rain = new DanmakuInkletRainState { Alpha = 1f },
        };
        return DanmakuInkletBallBullet.TrySpawn(field, runtime, Vector2.One * (ScaledBulletDiameter * scale),
            damage, source, site, ordinal, parent);
    }

    private static void SpawnShockwave(Vector2 center)
    {
        if (_splashHost == null || !GodotObject.IsInstanceValid(_splashHost))
            return;

        if (_shock != null && GodotObject.IsInstanceValid(_shock))
            _shock.QueueFree();

        var wave = new Control
        {
            Name = "InkletBurstWave",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = new Vector2(64f, 64f),
            PivotOffset = new Vector2(32f, 32f),
            Position = center - new Vector2(32f, 32f),
            Scale = new Vector2(0.35f, 0.35f),
            ZIndex = 6,
        };
        wave.AddChildSafely(MakeDisc(
            "Glow",
            DanmakuInkletBallBullet.GlowTexture(),
            new Vector2(96f, 96f),
            new Vector2(32f, 32f),
            new Color(0.85f, 1f, 0.9f, 0.75f),
            DanmakuInkletBallBullet.AdditiveMaterial()));
        wave.AddChildSafely(MakeDisc(
            "Ring",
            DanmakuInkletBallBullet.RingTexture(),
            new Vector2(64f, 64f),
            new Vector2(32f, 32f),
            new Color(0.8f, 1f, 0.86f, 0.95f),
            null));
        _splashHost.AddChildSafely(wave);
        _shock = wave;
    }

    private static void TickBurst(DanmakuBulletField field, float delta)
    {
        _burstAge += delta;
        if (_shock != null && GodotObject.IsInstanceValid(_shock))
        {
            var waveU = Mathf.Clamp(_burstAge / 0.46f, 0f, 1f);
            var grow = Mathf.Lerp(0.4f, 5.4f, 1f - (1f - waveU) * (1f - waveU));
            _shock.Scale = new Vector2(grow, grow);
            _shock.Modulate = new Color(1f, 1f, 1f, (1f - waveU) * 0.95f);
            if (waveU >= 1f)
            {
                _shock.QueueFree();
                _shock = null;
            }
        }

        var alpha = _burstAge < 0.62f
            ? 1f
            : Mathf.Clamp(1f - (_burstAge - 0.55f) / (BurstSeconds - 0.55f), 0f, 1f);
        field.ForEachUnconsumed(bullet =>
        {
            var runtime = bullet.InkletRuntime;
            if (runtime == null)
                return;

            if (runtime.Kind == DanmakuInkletBallKind.Rainball && _burstAge >= BurstPopSeconds)
            {
                bullet.Consumed = true;
                return;
            }

            if (runtime.Kind != DanmakuInkletBallKind.Splinter)
                return;

            runtime.Center += runtime.Velocity * delta;
            runtime.FallT += delta;
            if (runtime.Rain != null)
                runtime.Rain.Alpha = alpha;

            ApplyRoundHitbox(bullet, runtime.Center, runtime.Radius);
        });

        if (_burstAge < BurstSeconds)
            return;

        field.ForEachUnconsumed(bullet =>
        {
            if (bullet.InkletRuntime?.Kind is DanmakuInkletBallKind.Splinter or DanmakuInkletBallKind.Rainball)
                bullet.Consumed = true;
        });
        IsFinished = true;
    }

    private static void AddRoundBulletLayers(Control node, Vector2 origin)
    {
        DanmakuInkletBallBullet.AddStandardInkSphere(node, ScaledBulletDiameter, origin);
        DanmakuInkletBallBullet.AddInkEyeSlit(node, ScaledBulletDiameter, origin);
    }

    private static void KeepEyeLevel(Control node)
    {
        if (node.GetNodeOrNull<Control>("Eye") is not { } eye)
            return;

        eye.Rotation = -node.Rotation;
    }

    private static void SpawnDrop(DanmakuBulletField field, DanmakuBullet ball, DanmakuInkletRainState state)
    {
        var heart = HeartAngle(BallCenter(ball), HeartCenter());
        var angle = (float)state.DropRandom.Next(360);
        var aimed = state.Count is 4 or 5;
        if (state.Count == 4)
            angle = heart + ((float)state.DropRandom.NextDouble() * 60f - 30f);
        if (state.Count == 5)
        {
            angle = heart;
            state.Count = 0;
        }

        var dist = aimed ? SpawnDistance : DropSpawnDistance(BallCenter(ball), angle);
        var origin = BallCenter(ball) + LengthDir(dist, angle);
        var ordinal = state.DropIndex++;
        if (ball.DamageSource is { } source)
        {
            var runtime = new DanmakuInkletRuntime
            {
                Kind = DanmakuInkletBallKind.Raindrop,
                Center = origin,
                Radius = ScaledHitRadius,
                Armed = true,
                Rain = new DanmakuInkletRainState
                {
                    Dist = dist,
                    Speed = 0f,
                    Angle = angle,
                    Alpha = 0f,
                },
            };
            var drop = DanmakuInkletBallBullet.TrySpawn(
                field,
                runtime,
                new Vector2(ScaledBulletDiameter, ScaledBulletDiameter),
                ball.Damage,
                source,
                "inklet.rain.drop",
                ordinal,
                ball);
            if (drop != null)
                ApplyRoundHitbox(drop, origin, ScaledHitRadius);
        }

        state.Count++;
        state.Timer = 0;
    }

    private static Vector2 BallCenter(DanmakuBullet ball) =>
        ball.InkletRuntime?.Center ?? Vector2.Zero;

    private static void ApplyRoundHitbox(DanmakuBullet bullet, Vector2 center, float radius)
    {
        var hit = radius * 2f;
        bullet.HitboxSize = new Vector2(hit, hit);
        bullet.Position = center - bullet.HitboxSize * 0.5f;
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
        node.AddChildSafely(MakeDisc(
            "Glow",
            DanmakuInkletBallBullet.GlowTexture(),
            new Vector2(72f, 72f),
            SplashOrigin,
            new Color(0.28f, 1f, 0.42f, 0.55f),
            DanmakuInkletBallBullet.AdditiveMaterial()));
        var texture = SplashTexture(0);
        node.AddChildSafely(new TextureRect
        {
            Name = "Sprite",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = SplashSpriteSize,
            Modulate = new Color(0.45f, 1f, 0.55f, 0.95f),
        });
        if (texture == null)
        {
            node.AddChildSafely(MakeDisc(
                "Fallback",
                DanmakuInkletBallBullet.CircleTexture(),
                new Vector2(18f, 18f),
                SplashOrigin,
                DanmakuInkletBallBullet.InkCore,
                null));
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

    private static float RainDriftPx(int siner)
    {
        var along = siner / 10f;
        var slope = Mathf.Cos(along) * along + Mathf.Sin(along);
        return Mathf.Abs(slope * 3f);
    }

    private static float HurtRadius(float size) => BallOpaqueRadius * (size / BallScaleDivisor);

    private static float AbsorbRadius(float size) => BallSpriteWidth * (size / BallScaleDivisor) * 0.5f;

    private static Vector2 LengthDir(float length, float degrees)
    {
        var radians = Mathf.DegToRad(degrees);
        return new Vector2(Mathf.Cos(radians) * length, -Mathf.Sin(radians) * length);
    }

    /// <summary>
    /// 正对边仍从 150px 生成；斜向按离角远近把出生点拉向框边，收掉角落安全区。
    /// 瞄准心口的两发不拉远。
    /// </summary>
    private static float DropSpawnDistance(Vector2 origin, float degrees)
    {
        var dir = LengthDir(1f, degrees);
        var bounds = DanmakuInkletBallBullet.WorldBounds;
        const float margin = 22f;
        if (bounds.Size.X < margin * 2f + 16f || bounds.Size.Y < margin * 2f + 16f)
            return SpawnDistance;

        var inset = new Rect2(
            bounds.Position + new Vector2(margin, margin),
            bounds.Size - new Vector2(margin * 2f, margin * 2f));
        var reach = RayReach(origin, dir, inset);
        if (reach < SpawnDistance || reach > 2000f)
            return SpawnDistance;

        var cornerness = 1f - Mathf.Abs(Mathf.Abs(dir.X) - Mathf.Abs(dir.Y));
        var stretched = SpawnDistance + (reach - SpawnDistance) * cornerness * 0.9f;
        return Mathf.Clamp(stretched, SpawnDistance, reach);
    }

    private static float RayReach(Vector2 origin, Vector2 dir, Rect2 inset)
    {
        var best = float.PositiveInfinity;
        if (dir.X > 0.0001f)
            best = Mathf.Min(best, (inset.End.X - origin.X) / dir.X);
        else if (dir.X < -0.0001f)
            best = Mathf.Min(best, (inset.Position.X - origin.X) / dir.X);

        if (dir.Y > 0.0001f)
            best = Mathf.Min(best, (inset.End.Y - origin.Y) / dir.Y);
        else if (dir.Y < -0.0001f)
            best = Mathf.Min(best, (inset.Position.Y - origin.Y) / dir.Y);

        return best;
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

    private static void AddRainballLayers(Control node) =>
        DanmakuInkletBallBullet.AddStandardInkSphere(node, BallSpriteWidth, BallOrigin);

    private static TextureRect MakeDisc(
        string name,
        Texture2D texture,
        Vector2 size,
        Vector2 center,
        Color modulate,
        CanvasItemMaterial? material)
    {
        return new TextureRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            Material = material,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = size,
            Position = center - size * 0.5f,
            Modulate = modulate,
        };
    }

    private static void SpawnBirth(DanmakuBulletField field, Vector2 center)
    {
        FreeNode(_birthRoot);
        BirthStreaks.Clear();
        var root = new Node2D
        {
            Name = "InkletBirth",
            ZIndex = 46,
        };
        field.Node.AddChildSafely(root);
        _birthRoot = root;

        var wave = new Sprite2D
        {
            Name = "Wave",
            Texture = DanmakuInkletBallBullet.GlowTexture(),
            Centered = true,
            Position = center,
            Material = DanmakuInkletBallBullet.AdditiveMaterial(),
            Modulate = new Color(0.3f, 1f, 0.45f, 0.7f),
        };
        root.AddChildSafely(wave);
        var ring = new Sprite2D
        {
            Name = "WaveRing",
            Texture = DanmakuInkletBallBullet.RingTexture(),
            Centered = true,
            Position = center,
            Modulate = DanmakuInkletBallBullet.InkGreenHot,
        };
        root.AddChildSafely(ring);

        const int count = 8;
        var spin = (float)Random.Shared.NextDouble() * Mathf.Tau;
        for (var i = 0; i < count; i++)
        {
            var direction = new Vector2(Mathf.Cos(spin), Mathf.Sin(spin));
            spin += Mathf.Tau / count;
            var line = new Line2D
            {
                Width = 3.5f,
                DefaultColor = new Color(0.55f, 1f, 0.5f, 0.95f),
                BeginCapMode = Line2D.LineCapMode.Round,
                EndCapMode = Line2D.LineCapMode.Round,
                Antialiased = true,
            };
            line.AddPoint(center + direction * 14f);
            line.AddPoint(center + direction * 28f);
            root.AddChildSafely(line);
            BirthStreaks.Add(new Streak(line, center, direction, 36f + (i % 3) * 16f));
        }
    }

    private static void FadeBirth()
    {
        var streakU = Mathf.Clamp(_introAge / 0.42f, 0f, 1f);
        var streakEase = 1f - Mathf.Pow(1f - streakU, 3f);
        foreach (var streak in BirthStreaks)
        {
            if (!GodotObject.IsInstanceValid(streak.Line))
                continue;

            var reach = Mathf.Lerp(22f, streak.Length, streakEase);
            streak.Line.SetPointPosition(0, streak.Origin + streak.Direction * 14f);
            streak.Line.SetPointPosition(1, streak.Origin + streak.Direction * (14f + reach));
            streak.Line.Modulate = new Color(1f, 1f, 1f, (1f - streakU) * (1f - streakU));
        }

        if (_birthRoot != null && GodotObject.IsInstanceValid(_birthRoot))
        {
            var waveU = Mathf.Clamp(_introAge / 0.4f, 0f, 1f);
            var waveEase = 1f - Mathf.Pow(1f - waveU, 3f);
            if (_birthRoot.GetNodeOrNull<Sprite2D>("Wave") is { } wave)
            {
                var diameter = Mathf.Lerp(28f, 168f, waveEase);
                wave.Scale = Vector2.One * (diameter / 64f);
                wave.Modulate = new Color(0.3f, 1f, 0.45f, (1f - waveU) * 0.7f);
            }

            if (_birthRoot.GetNodeOrNull<Sprite2D>("WaveRing") is { } waveRing)
            {
                var diameter = Mathf.Lerp(18f, 132f, waveEase);
                waveRing.Scale = Vector2.One * (diameter / 64f);
                waveRing.Modulate = new Color(0.55f, 1f, 0.58f, (1f - waveU) * 0.9f);
            }

            if (waveU >= 1f)
            {
                FreeNode(_birthRoot);
                _birthRoot = null;
                BirthStreaks.Clear();
            }
        }

        if (_afterglow != null && GodotObject.IsInstanceValid(_afterglow))
        {
            var glowU = Mathf.Clamp(_introAge / 0.24f, 0f, 1f);
            _afterglow.Modulate = new Color(1f, 1f, 1f, Mathf.Lerp(0.16f, 0f, glowU));
            if (glowU >= 1f)
            {
                FreeNode(_afterglow);
                _afterglow = null;
            }
        }
    }

    private static void FreeNode(Node? node)
    {
        if (node != null && GodotObject.IsInstanceValid(node))
            node.QueueFree();
    }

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

    private sealed class Streak(Line2D line, Vector2 origin, Vector2 direction, float length)
    {
        internal Line2D Line { get; } = line;

        internal Vector2 Origin { get; } = origin;

        internal Vector2 Direction { get; } = direction;

        internal float Length { get; } = length;
    }
}

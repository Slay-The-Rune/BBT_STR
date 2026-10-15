using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

internal enum DanmakuInkletBallKind
{
    Rainball,
    Raindrop,
    Splinter,
    Skid,
    Billiard,
    Body,
}

internal enum DanmakuInkletBallPhase
{
    Idle,
    Fall,
    Rest,
    Live,
    Pop,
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

    /// <summary>饮水机雨。台球和俯冲不用。</summary>
    internal DanmakuInkletRainState? Rain { get; init; }
}

/// <summary>墨宝弹体：饮水机雨、台球墨宝、俯冲本体判定。</summary>
internal static class DanmakuInkletBallBullet
{
    internal const string TypeId = "inklet_ball";

    internal const float GrazePoints = 1f;

    internal const float BallRadiusPx = 9f;

    internal const float CueSpeedPxPerSec = 860f;

    private const float FallSeconds = 0.55f;

    private const float WallRestitution = 0.96f;

    private const float FrictionPerSec = 0.14f;

    private const float PocketMouthRadii = 2.2f;

    private const float PocketCaptureRadii = 1.3f;

    private const float PocketPullPxPerSec = 520f;

    private static readonly List<DanmakuBullet> LiveBalls = [];

    private static Texture2D? _circle;

    private static Texture2D? _body;

    private static Texture2D? _glow;

    private static Texture2D? _ring;

    private static Texture2D? _eye;

    private static float _eyeDiameter = -1f;

    private static Vector2 _eyeSize;

    private static CanvasItemMaterial? _additive;

    private const float InkRimPad = 1.34f;

    private static readonly string[] InkRimNodes = ["Sprite", "Core", "Ring", "CueEdge"];

    /// <summary>圆周随角度起伏。中心采样几乎不动，避免整颗球一起缩放。</summary>
    private static readonly Shader InkRimShader = new()
    {
        Code =
            """
            shader_type canvas_item;
            uniform float amp = 0.02;
            uniform float seed = 0.0;
            uniform float pad = 1.34;
            void fragment() {
                vec2 from_center = UV - vec2(0.5);
                float radius = length(from_center);
                float angle = atan(from_center.y, from_center.x);
                float wobble = sin(angle * 3.0 + TIME * 2.6 + seed) * 0.45;
                wobble += sin(angle * 5.0 - TIME * 3.4 + seed * 1.7) * 0.24;
                wobble += sin(angle * 8.0 + TIME * 1.7 + seed * 0.37) * 0.17;
                wobble += sin(angle * 2.0 + TIME * 5.2 + seed * 2.2) * 0.14;
                float rim = smoothstep(0.02, 0.36, radius * pad);
                float radial = 1.0 - wobble * amp * rim;
                vec2 dir = radius > 0.001 ? from_center / radius : vec2(1.0, 0.0);
                vec2 tangent = vec2(-dir.y, dir.x);
                float slide = sin(angle * 4.0 - TIME * 2.2 + seed * 0.8) * amp * 0.22 * rim;
                vec2 sample_uv = vec2(0.5) + (from_center * radial + tangent * slide * radius) * pad;
                if (sample_uv.x < 0.0 || sample_uv.y < 0.0 || sample_uv.x > 1.0 || sample_uv.y > 1.0) {
                    COLOR = vec4(0.0, 0.0, 0.0, 0.0);
                } else {
                    COLOR = texture(TEXTURE, sample_uv) * COLOR;
                }
            }
            """,
    };

    /// <summary>跟同一组起伏贴着圆周的淡光，不是实线描边。</summary>
    private static readonly Shader InkRimGlowShader = new()
    {
        Code =
            """
            shader_type canvas_item;
            uniform float amp = 0.02;
            uniform float seed = 0.0;
            uniform float pad = 1.34;
            void fragment() {
                vec2 from_center = UV - vec2(0.5);
                float radius = length(from_center);
                float angle = atan(from_center.y, from_center.x);
                float wobble = sin(angle * 3.0 + TIME * 2.6 + seed) * 0.45;
                wobble += sin(angle * 5.0 - TIME * 3.4 + seed * 1.7) * 0.24;
                wobble += sin(angle * 8.0 + TIME * 1.7 + seed * 0.37) * 0.17;
                wobble += sin(angle * 2.0 + TIME * 5.2 + seed * 2.2) * 0.14;
                float rim = smoothstep(0.02, 0.36, radius * pad);
                float radial = 1.0 - wobble * amp * rim;
                vec2 dir = radius > 0.001 ? from_center / radius : vec2(1.0, 0.0);
                vec2 tangent = vec2(-dir.y, dir.x);
                float slide = sin(angle * 4.0 - TIME * 2.2 + seed * 0.8) * amp * 0.22 * rim;
                float sample_r = length((from_center * radial + tangent * slide * radius) * pad);
                float dist = sample_r - 0.5;
                float haze = exp(-(dist * dist) / 0.011);
                COLOR = vec4(vec3(0.78, 1.0, 0.84), haze * 0.48) * COLOR;
            }
            """,
    };

    internal static readonly Color InkCore = new(0.035f, 0.045f, 0.038f, 1f);

    internal static readonly Color InkGreen = new(0.2f, 0.86f, 0.32f, 1f);

    internal static readonly Color InkGreenHot = new(0.5f, 1f, 0.55f, 1f);

    /// <summary>和大墨球同一套比例：外光 118/40，绿环 48/40，高光 14/40，偏左上。</summary>
    internal const float InkSphereGlowMul = 118f / 40f;

    internal const float InkSphereRingMul = 48f / 40f;

    internal const float InkSphereSpecMul = 14f / 40f;

    internal static readonly Color InkSphereGlow = new(0.3f, 1f, 0.42f, 0.62f);

    internal static readonly Color InkSphereSpec = new(0.75f, 1f, 0.78f, 0.42f);

    /// <summary>月牙核心 #EBFFBB。只画在雨滴和爆开碎弹上。</summary>
    internal static readonly Color InkEyeCore = Color.FromHtml("EBFFBB");

    /// <summary>月牙描边和外圈淡光 #F4FFE0。</summary>
    internal static readonly Color InkEyeEdge = Color.FromHtml("F4FFE0");

    /// <summary>月牙尖到尖的宽度占暗核显示直径的比例。</summary>
    internal const float InkEyeSlitRatio = 0.6f;

    /// <summary>月牙正中最厚处占暗核显示直径的比例。两端收到尖。</summary>
    internal const float InkEyeThicknessRatio = 0.18f;

    /// <summary>月牙中线的弯度，占宽度的比例。开口朝下，不跟着弹道转。</summary>
    internal const float InkEyeBendRatio = 0.26f;

    /// <summary>描边宽度占暗核直径的比例。直径 16.5 时为 1 像素，随弹体放大。</summary>
    internal const float InkEyeOutlineRatio = 1f / 16.5f;

    /// <summary>淡光宽度占暗核直径的比例。直径 16.5 时为 0.75 像素，随弹体放大。不进碰撞。</summary>
    internal const float InkEyeGlowRatio = 0.75f / 16.5f;

    /// <summary>淡光贴着描边时的不透明度。</summary>
    internal const float InkEyeGlowAlpha = 0.13f;

    internal static Color InkSphereGlowLive(float bob) =>
        new(0.32f, 1f, 0.45f, 0.42f + 0.28f * bob);

    internal static void AddStandardInkSphere(Control node, float diameter, Vector2 center)
    {
        var body = new Vector2(diameter, diameter);
        AddDisc(node, "Glow", GlowTexture(), body * InkSphereGlowMul, center, InkSphereGlow, AdditiveMaterial());
        AddDisc(node, "Ring", RingTexture(), body * InkSphereRingMul, center, InkGreen, null);
        AddDisc(node, "Core", InkBodyTexture(), body, center, Colors.White, null);
        AddDisc(
            node,
            "Spec",
            GlowTexture(),
            body * InkSphereSpecMul,
            center + new Vector2(diameter * -7f / 40f, diameter * -8f / 40f),
            InkSphereSpec,
            null);
    }

    private static void AddDisc(
        Control node,
        string name,
        Texture2D texture,
        Vector2 size,
        Vector2 center,
        Color modulate,
        CanvasItemMaterial? material)
    {
        node.AddChildSafely(new TextureRect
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
        });
    }

    internal static bool PhysicsActive { get; set; }

    internal static Rect2 WorldBounds { get; set; }

    internal static Vector2[] Pockets { get; set; } = [];

    internal static void ClearWorld()
    {
        PhysicsActive = false;
        Pockets = [];
        WorldBounds = default;
        LiveBalls.Clear();
        _lastCollideMs.Clear();
        DanmakuInkletRain.Clear();
    }

    internal static DanmakuBullet? TrySpawn(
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
            GrazePoints = GrazePoints,
            Indestructible = runtime.Kind != DanmakuInkletBallKind.Raindrop,
            Damage = damage,
            DamageSource = source,
            InkletRuntime = runtime,
        };
        return field.Spawn(bullet, source);
    }

    internal static DanmakuBullet SpawnBilliard(
        DanmakuBulletField field,
        Vector2 spawn,
        Vector2 target,
        bool cue,
        int number,
        int damage,
        MonsterModel source,
        float radius,
        bool falling)
    {
        var size = new Vector2(radius * 2f, radius * 2f);
        var runtime = new DanmakuInkletRuntime
        {
            Kind = DanmakuInkletBallKind.Billiard,
            Center = falling ? spawn : target,
            Spawn = falling ? spawn : target,
            Target = target,
            Radius = radius,
            Cue = cue,
            Number = number,
            Phase = falling ? DanmakuInkletBallPhase.Fall : DanmakuInkletBallPhase.Rest,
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
                case DanmakuInkletBallKind.Rainball:
                case DanmakuInkletBallKind.Raindrop:
                case DanmakuInkletBallKind.Splinter:
                    break;
                case DanmakuInkletBallKind.Billiard:
                    TickBilliard(bullet, runtime, delta);
                    break;
                case DanmakuInkletBallKind.Body:
                    ApplyCenter(bullet, runtime);
                    break;
                case DanmakuInkletBallKind.Skid:
                    TickSkid(bullet, runtime, delta);
                    break;
            }
        }

        DanmakuInkletRain.Tick(field, delta);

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
        if (runtime?.Kind == DanmakuInkletBallKind.Skid)
            return CreateSkidVisual(data);

        if (runtime?.Kind is DanmakuInkletBallKind.Rainball or DanmakuInkletBallKind.Raindrop or DanmakuInkletBallKind.Splinter)
            return DanmakuInkletRain.CreateVisual(data);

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
            ZIndex = runtime?.Cue == true ? 2 : 1,
        };

        var cue = runtime?.Cue == true;
        if (cue)
        {
            var haloSize = size * 3.2f;
            node.AddChildSafely(new TextureRect
            {
                Name = "Halo",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = GlowTexture(),
                Material = AdditiveMaterial(),
                Modulate = new Color(0.9f, 1f, 0.95f, 0.95f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = haloSize,
                Position = (size - haloSize) * 0.5f,
            });
            var whiteSize = size * 1.14f;
            node.AddChildSafely(new TextureRect
            {
                Name = "CueEdge",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = RingTexture(),
                Modulate = new Color(1f, 1f, 1f, 0.95f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = whiteSize,
                Position = (size - whiteSize) * 0.5f,
            });
            var ringSize = size * 1.48f;
            node.AddChildSafely(new TextureRect
            {
                Name = "Ring",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = RingTexture(),
                Modulate = InkGreenHot,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = ringSize,
                Position = (size - ringSize) * 0.5f,
            });
            node.AddChildSafely(new TextureRect
            {
                Name = "Sprite",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = InkBodyTexture(),
                Modulate = Colors.White,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Size = size,
            });
        }
        else
        {
            AddStandardInkSphere(node, size.X, size * 0.5f);
        }

        if (cue)
        {
            var mark = new Label
            {
                Name = "CueMark",
                Text = "C",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Position = new Vector2(-6f, size.Y * 0.5f - 10f),
                Size = new Vector2(size.X + 12f, 18f),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            mark.AddThemeFontSizeOverride("font_size", 15);
            mark.AddThemeColorOverride("font_color", Colors.White);
            mark.AddThemeColorOverride("font_outline_color", new Color(0.02f, 0.08f, 0.04f));
            mark.AddThemeConstantOverride("outline_size", 4);
            node.AddChildSafely(mark);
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

        AttachInkRim(node, runtime);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        if (!GodotObject.IsInstanceValid(node))
            return;

        if (data.InkletRuntime?.Kind == DanmakuInkletBallKind.Skid)
        {
            SyncSkidVisual(node, data);
            return;
        }

        if (data.InkletRuntime?.Kind is DanmakuInkletBallKind.Rainball or DanmakuInkletBallKind.Raindrop or DanmakuInkletBallKind.Splinter)
        {
            DanmakuInkletRain.SyncVisual(node, data);
            return;
        }

        node.Position = data.Position;
        if (data.InkletRuntime is { } motion)
        {
            var roll = motion.Velocity.Length();
            if (motion.Phase == DanmakuInkletBallPhase.Fall)
                roll = Mathf.Max(roll, motion.Spawn.DistanceTo(motion.Target) / FallSeconds);
            SyncInkRim(node, roll);
        }

        if (data.InkletRuntime?.Cue == true)
        {
            if (node.GetNodeOrNull<CanvasItem>("Halo") is not { } halo)
                return;

            var wave = 0.5f + 0.5f * Mathf.Sin(Time.GetTicksMsec() / 1000f * 7.2f);
            var alpha = 0.78f + 0.22f * wave;
            halo.Modulate = new Color(0.92f, 1f, 0.96f, alpha);
            return;
        }

        if (node.GetNodeOrNull<CanvasItem>("Glow") is { } sheen)
            sheen.Modulate = InkSphereGlowLive(0.5f + 0.5f * Mathf.Sin(Time.GetTicksMsec() / 1000f * 5.4f));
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
            GrazePoints = GrazePoints,
            Indestructible = runtime.Kind != DanmakuInkletBallKind.Raindrop,
            Damage = damage,
            DamageSource = source,
            InkletRuntime = runtime,
        };
        field.Spawn(bullet, source);
        return bullet;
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
                PlayPocket();
                continue;
            }

            runtime.Center += runtime.Velocity * delta;
            BounceWalls(runtime);
        }

        for (var n = 0; n < 8; n++)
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
            var mouth = runtime.Radius * PocketMouthRadii;
            if (!approaching || distance > mouth)
                continue;

            if (distance <= runtime.Radius * PocketCaptureRadii)
                return true;

            runtime.Velocity += toPocket / distance * PocketPullPxPerSec * delta;
            return false;
        }

        return false;
    }

    internal static void SpawnSkids(
        DanmakuBulletField field,
        Vector2 impact,
        Vector2 inward,
        int damage,
        MonsterModel source)
    {
        if (inward.LengthSquared() < 0.01f)
            inward = Vector2.Down;
        inward = inward.Normalized();
        var tangent = new Vector2(-inward.Y, inward.X);
        var count = 2 + Random.Shared.Next(2);
        const float radius = 7f;
        var size = new Vector2(radius * 2f, radius * 2f);
        for (var i = 0; i < count; i++)
        {
            var side = (i - (count - 1) * 0.5f) * 0.72f;
            var direction = (inward + tangent * side).Normalized();
            var speed = 64f + Random.Shared.NextSingle() * 52f;
            var runtime = new DanmakuInkletRuntime
            {
                Kind = DanmakuInkletBallKind.Skid,
                Center = impact + direction * 8f,
                Velocity = direction * speed,
                Radius = radius,
                Phase = DanmakuInkletBallPhase.Live,
                Armed = true,
            };
            Spawn(field, runtime, size, damage, source);
        }
    }

    private const float SkidSlideSeconds = 2.05f;

    private const float SkidPopSeconds = 0.36f;

    private const float SkidDragPerSec = 0.46f;

    private const float SkidRestitution = 0.5f;

    private static void TickSkid(DanmakuBullet bullet, DanmakuInkletRuntime runtime, float delta)
    {
        runtime.FallT += delta;
        if (runtime.Phase == DanmakuInkletBallPhase.Pop)
        {
            runtime.Armed = false;
            runtime.Velocity = Vector2.Zero;
            if (runtime.FallT >= SkidPopSeconds)
                bullet.Consumed = true;
            ApplyCenter(bullet, runtime);
            return;
        }

        runtime.Center += runtime.Velocity * delta;
        runtime.Velocity *= Mathf.Exp(-SkidDragPerSec * delta);
        SkidBounce(runtime);
        if (runtime.FallT >= SkidSlideSeconds)
        {
            runtime.Phase = DanmakuInkletBallPhase.Pop;
            runtime.FallT = 0f;
            runtime.Armed = false;
            runtime.Velocity = Vector2.Zero;
        }

        ApplyCenter(bullet, runtime);
    }

    private static void SkidBounce(DanmakuInkletRuntime runtime)
    {
        var bounds = WorldBounds;
        if (bounds.Size.X < 8f || bounds.Size.Y < 8f)
            return;

        var radius = runtime.Radius;
        if (runtime.Center.X < bounds.Position.X + radius)
        {
            runtime.Center = new Vector2(bounds.Position.X + radius, runtime.Center.Y);
            if (runtime.Velocity.X < 0f)
                runtime.Velocity = new Vector2(-runtime.Velocity.X * SkidRestitution, runtime.Velocity.Y);
        }
        else if (runtime.Center.X > bounds.End.X - radius)
        {
            runtime.Center = new Vector2(bounds.End.X - radius, runtime.Center.Y);
            if (runtime.Velocity.X > 0f)
                runtime.Velocity = new Vector2(-runtime.Velocity.X * SkidRestitution, runtime.Velocity.Y);
        }

        if (runtime.Center.Y < bounds.Position.Y + radius)
        {
            runtime.Center = new Vector2(runtime.Center.X, bounds.Position.Y + radius);
            if (runtime.Velocity.Y < 0f)
                runtime.Velocity = new Vector2(runtime.Velocity.X, -runtime.Velocity.Y * SkidRestitution);
        }
        else if (runtime.Center.Y > bounds.End.Y - radius)
        {
            runtime.Center = new Vector2(runtime.Center.X, bounds.End.Y - radius);
            if (runtime.Velocity.Y > 0f)
                runtime.Velocity = new Vector2(runtime.Velocity.X, -runtime.Velocity.Y * SkidRestitution);
        }
    }

    private static Control CreateSkidVisual(DanmakuBullet data)
    {
        var skidSize = data.VisualSize.X < 2f ? new Vector2(14f, 14f) : data.VisualSize;
        var skidNode = new Control
        {
            Name = "InkletSkid",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = skidSize,
            PivotOffset = skidSize * 0.5f,
            Position = data.Position,
        };
        AddStandardInkSphere(skidNode, skidSize.X, skidSize * 0.5f);
        if (skidNode.GetNodeOrNull<Control>("Ring") is { } skidRing)
            skidRing.PivotOffset = skidRing.Size * 0.5f;
        AttachInkRim(skidNode, data.InkletRuntime);
        return skidNode;
    }

    private static void SyncSkidVisual(Control node, DanmakuBullet data)
    {
        var skid = data.InkletRuntime;
        if (skid == null || !GodotObject.IsInstanceValid(node))
            return;

        node.Position = data.Position;
        SyncInkRim(node, skid.Velocity.Length());
        if (node.GetNodeOrNull<CanvasItem>("Glow") is { } skidGlow)
            skidGlow.Modulate = InkSphereGlowLive(0.5f + 0.5f * Mathf.Sin(Time.GetTicksMsec() / 1000f * 5.4f));
        if (skid.Phase != DanmakuInkletBallPhase.Pop)
        {
            node.Scale = Vector2.One;
            node.Modulate = Colors.White;
            return;
        }

        var popU = Mathf.Clamp(skid.FallT / SkidPopSeconds, 0f, 1f);
        var bulge = popU < 0.32f
            ? Mathf.Lerp(1f, 1.55f, popU / 0.32f)
            : Mathf.Lerp(1.55f, 0.08f, (popU - 0.32f) / 0.68f);
        node.Scale = new Vector2(bulge, bulge);
        var fade = popU < 0.4f ? 1f : 1f - (popU - 0.4f) / 0.6f;
        node.Modulate = new Color(1f, 1f, 1f, fade);
        if (node.GetNodeOrNull<Control>("Ring") is { } skidRing)
        {
            var ringGrow = popU < 0.45f ? Mathf.Lerp(1f, 1.7f, popU / 0.45f) : Mathf.Lerp(1.7f, 2.1f, (popU - 0.45f) / 0.55f);
            skidRing.Scale = new Vector2(ringGrow, ringGrow);
            skidRing.Modulate = new Color(0.7f, 1f, 0.78f, fade);
        }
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
            if (toPocket.Length() <= runtime.Radius * PocketMouthRadii && runtime.Velocity.Dot(toPocket) > 0f)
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

        if (approach > 140f)
            PlayCollide(a.Number, b.Number);

        a.Velocity -= approach * normal;
        b.Velocity += approach * normal;
    }

    private static readonly Dictionary<int, ulong> _lastCollideMs = [];

    private static ulong _lastAnyCollideMs;

    private static ulong _lastPocketMs;

    private static void PlayPocket()
    {
        var now = Time.GetTicksMsec();
        if (now - _lastPocketMs < 110)
            return;

        _lastPocketMs = now;
        DanmakuCombatSounds.PlayInkletBallPocket();
    }

    private static void PlayCollide(int numberA, int numberB)
    {
        var now = Time.GetTicksMsec();
        if (now - _lastAnyCollideMs < 70)
            return;

        var lo = Math.Min(numberA, numberB);
        var hi = Math.Max(numberA, numberB);
        var key = lo * 32 + hi;
        if (_lastCollideMs.TryGetValue(key, out var previous) && now - previous < 120)
            return;

        _lastCollideMs[key] = now;
        _lastAnyCollideMs = now;
        DanmakuCombatSounds.PlayInkletBallCollide();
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

    internal static Texture2D InkBodyTexture()
    {
        if (_body != null && GodotObject.IsInstanceValid(_body))
            return _body;

        const int size = 64;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var center = (size - 1) * 0.5f;
        var radius = center - 0.25f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var distance = new Vector2(x - center, y - center).Length();
                var alpha = Mathf.Clamp(radius - distance + 0.75f, 0f, 1f);
                var shade = Mathf.Pow(1f - Mathf.Clamp(distance / radius, 0f, 1f), 1.35f);
                image.SetPixel(
                    x,
                    y,
                    new Color(
                        Mathf.Lerp(0.02f, 0.15f, shade),
                        Mathf.Lerp(0.045f, 0.3f, shade),
                        Mathf.Lerp(0.03f, 0.14f, shade),
                        alpha));
            }
        }

        _body = ImageTexture.CreateFromImage(image);
        return _body;
    }

    internal static Texture2D GlowTexture()
    {
        if (_glow != null && GodotObject.IsInstanceValid(_glow))
            return _glow;

        const int size = 64;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var center = (size - 1) * 0.5f;
        var radius = center;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var t = Mathf.Clamp(new Vector2(x - center, y - center).Length() / radius, 0f, 1f);
                var alpha = 1f - t;
                alpha *= alpha;
                alpha *= alpha;
                image.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        _glow = ImageTexture.CreateFromImage(image);
        return _glow;
    }

    internal static Texture2D RingTexture()
    {
        if (_ring != null && GodotObject.IsInstanceValid(_ring))
            return _ring;

        const int size = 64;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var center = (size - 1) * 0.5f;
        var radius = center - 0.5f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var t = new Vector2(x - center, y - center).Length() / radius;
                var outer = Mathf.Clamp((1f - t) / 0.07f, 0f, 1f);
                var inner = Mathf.Clamp((t - 0.84f) / 0.07f, 0f, 1f);
                var alpha = outer * inner;
                alpha *= alpha * (3f - 2f * alpha);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        _ring = ImageTexture.CreateFromImage(image);
        return _ring;
    }

    internal static void AddInkEyeSlit(Control node, float diameter, Vector2 center)
    {
        var texture = EyeSlitTexture(diameter);
        var size = _eyeSize;
        node.AddChildSafely(new TextureRect
        {
            Name = "Eye",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear,
            Size = size,
            Position = center - size * 0.5f,
            PivotOffset = size * 0.5f,
            Rotation = 0f,
            ZIndex = 4,
        });
    }

    private static Texture2D EyeSlitTexture(float diameter)
    {
        if (_eye != null && GodotObject.IsInstanceValid(_eye) && Mathf.IsEqualApprox(_eyeDiameter, diameter))
            return _eye;

        var length = Mathf.Max(diameter * InkEyeSlitRatio, 1f);
        var thickness = Mathf.Min(diameter * InkEyeThicknessRatio, length * 0.75f);
        var half = length * 0.5f;
        var sagitta = Mathf.Clamp(
            length * InkEyeBendRatio,
            thickness * 0.5f + 0.35f,
            Mathf.Max(thickness * 0.5f + 0.35f, half * 0.9f - thickness * 0.5f));
        var sagLow = sagitta + thickness * 0.5f;
        var sagHigh = Mathf.Max(0.2f, sagitta - thickness * 0.5f);
        var lowCenter = (half * half - sagLow * sagLow) / (2f * sagLow);
        var lowRadius = lowCenter + sagLow;
        var highCenter = (half * half - sagHigh * sagHigh) / (2f * sagHigh);
        var highRadius = highCenter + sagHigh;
        var outline = diameter * InkEyeOutlineRatio;
        var glow = diameter * InkEyeGlowRatio;
        var pad = outline + glow + outline;
        var visual = new Vector2(length + pad * 2f, sagLow + pad * 2f);
        const int sample = 4;
        var width = Mathf.Max(1, Mathf.CeilToInt(visual.X * sample));
        var height = Mathf.Max(1, Mathf.CeilToInt(visual.Y * sample));
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        for (var y = 0; y < height; y++)
        {
            var py = (y + 0.5f) / sample - visual.Y * 0.5f;
            var chordY = py - sagLow * 0.5f;
            for (var x = 0; x < width; x++)
            {
                var px = (x + 0.5f) / sample - visual.X * 0.5f;
                var sdLow = new Vector2(px, chordY - lowCenter).Length() - lowRadius;
                var sdHigh = new Vector2(px, chordY - highCenter).Length() - highRadius;
                var sd = Mathf.Max(sdLow, -sdHigh);
                image.SetPixel(x, y, EyeSlitPixel(sd, outline, glow));
            }
        }

        _eyeSize = visual;
        _eyeDiameter = diameter;
        _eye = ImageTexture.CreateFromImage(image);
        return _eye;
    }

    private static Color EyeSlitPixel(float sd, float outline, float glow)
    {
        var glowEnd = outline + glow;
        if (sd <= 0f)
        {
            var coreBlend = Mathf.Max(outline * 0.45f, 0.01f);
            var core = Mathf.Clamp(-sd / coreBlend, 0f, 1f);
            return new Color(
                Mathf.Lerp(InkEyeEdge.R, InkEyeCore.R, core),
                Mathf.Lerp(InkEyeEdge.G, InkEyeCore.G, core),
                Mathf.Lerp(InkEyeEdge.B, InkEyeCore.B, core),
                1f);
        }

        if (sd <= outline)
            return new Color(InkEyeEdge.R, InkEyeEdge.G, InkEyeEdge.B, 1f);

        var feather = Mathf.Max(Mathf.Min(outline * 0.22f, glow * 0.3f), 0.01f);
        if (sd >= glowEnd + feather)
            return new Color(0f, 0f, 0f, 0f);

        var glowT = Mathf.Clamp((sd - outline) / Mathf.Max(glow, 0.01f), 0f, 1f);
        var fade = (1f - glowT) * (1f - glowT);
        var intoEdge = Mathf.Clamp((outline + feather - sd) / feather, 0f, 1f);
        var alpha = Mathf.Lerp(InkEyeGlowAlpha * fade, 1f, intoEdge);
        var outer = Mathf.Clamp((glowEnd + feather - sd) / feather, 0f, 1f);
        return new Color(InkEyeEdge.R, InkEyeEdge.G, InkEyeEdge.B, alpha * outer);
    }

    internal static void AttachInkRim(Control root, DanmakuInkletRuntime? runtime)
    {
        var seed = InkRimSeed(runtime);
        var material = new ShaderMaterial { Shader = InkRimShader };
        material.SetShaderParameter("pad", InkRimPad);
        material.SetShaderParameter("seed", seed);
        material.SetShaderParameter("amp", 0.02f);
        foreach (var name in InkRimNodes)
        {
            if (root.GetNodeOrNull<TextureRect>(name) is not { } rect)
                continue;

            var size = rect.Size;
            if (size.X < 1f || size.Y < 1f)
                continue;

            var center = rect.Position + size * 0.5f;
            var grown = size * InkRimPad;
            rect.Size = grown;
            rect.Position = center - grown * 0.5f;
            if (rect.PivotOffset.LengthSquared() > 1f)
                rect.PivotOffset = grown * 0.5f;
            rect.Material = material;
        }

        var body = root.GetNodeOrNull<TextureRect>("Sprite") ?? root.GetNodeOrNull<TextureRect>("Core");
        if (body == null)
            return;

        var glowMat = new ShaderMaterial { Shader = InkRimGlowShader };
        glowMat.SetShaderParameter("pad", InkRimPad);
        glowMat.SetShaderParameter("seed", seed);
        glowMat.SetShaderParameter("amp", 0.02f);
        var glow = new TextureRect
        {
            Name = "RimGlow",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = GlowTexture(),
            Material = glowMat,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = body.Size,
            Position = body.Position,
            Modulate = Colors.White,
            ZIndex = -1,
        };
        root.AddChildSafely(glow);
        if (glow.GetParent() == root)
            root.MoveChild(glow, 0);
    }

    internal static void SyncInkRim(Control root, float speedPx)
    {
        var span = Mathf.Clamp(speedPx / 100f, 0f, 1f);
        var eased = span * span * (3f - 2f * span);
        var amp = Mathf.Lerp(0.022f, 0.16f, eased);
        foreach (var name in InkRimNodes)
        {
            if (root.GetNodeOrNull<TextureRect>(name)?.Material is not ShaderMaterial material)
                continue;

            material.SetShaderParameter("amp", amp);
            break;
        }

        if (root.GetNodeOrNull<TextureRect>("RimGlow")?.Material is ShaderMaterial glow)
            glow.SetShaderParameter("amp", amp);
    }

    private static float InkRimSeed(DanmakuInkletRuntime? runtime)
    {
        var number = runtime?.Number ?? 0;
        var kind = runtime != null ? (int)runtime.Kind : 0;
        var cue = runtime?.Cue == true ? 4.2f : 0f;
        return number * 1.37f + kind * 2.15f + cue + Random.Shared.NextSingle() * Mathf.Tau;
    }

    internal static CanvasItemMaterial AdditiveMaterial()
    {
        _additive ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        return _additive;
    }
}

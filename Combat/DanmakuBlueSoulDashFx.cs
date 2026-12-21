using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace BBT_STR.Combat;

/// <summary>
/// 蓝魂冲刺视觉（残影 / 粒子）。冻结帧不闪屏。
/// </summary>
internal static class DanmakuBlueSoulDashFx
{
    private static Session Data => SoulSimulation.State<Session>();

    private sealed class Session
    {
        internal readonly List<TrailGhost> Trails = [];
        internal readonly List<DashParticle> Particles = [];
        internal readonly List<SlashFxVisual> SlashFx = [];
        internal readonly List<SpeedRingVisual> Ripples = [];
        internal float StreakWait;
        internal float RippleAccum;
        internal bool RippleActive;
    }

    /// <summary>最早的单冲残影：青蓝叠色。</summary>
    private static readonly Color TrailColorSingle = new(0.45f, 0.92f, 1.35f);

    /// <summary>最早的双冲残影：红橙叠色。</summary>
    private static readonly Color TrailColorDouble = new(1.45f, 0.38f, 0.32f);

    private const float TrailFadeSeconds = 0.28f;

    private const float TrailStartAlpha = 0.95f;

    private const float TrailScale = 1.12f;

    /// <summary>用尽冲刺后的粒子（<c>UsedHairColor</c>）。</summary>
    private static readonly Color UsedHairColor = new("44b7ff");

    /// <summary>双冲第一下的粒子（<c>NormalHairColor</c>）。</summary>
    private static readonly Color NormalHairColor = new("ac3232");

    internal static void Reset()
    {
        ClearAll();
    }

    /// <summary>冲刺起飞：残影 + 方向粒子。不闪屏。</summary>
    internal static void OnDashLaunch(DanmakuSoul soul, Vector2 dashDir, bool wasDashB)
    {
        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        var parent = ResolveParent(soul);
        if (parent == null)
            return;

        var center = soul.GetTrailSampleCenter();
        var dir = dashDir.LengthSquared() < 0.01f ? Vector2.Right : dashDir.Normalized();

        SpawnTrail(soul, wasDashB);
        BurstSlash(parent, center, dir);
        Data.StreakWait = 0f;
    }

    /// <summary>
    /// 重建对照：<c>slash0*</c> 是 24×8，画在 32 图章中心，四帧各 0.1 秒，沿冲刺 8px/s。
    /// </summary>
    internal static void BurstSlash(Control parent, Vector2 center, Vector2 dir)
    {
        EnsureSlashFrames();
        var scale = DanmakuBlueSoulGameplay.WorldScale;
        var size = new Vector2(24f, 8f) * scale;
        var angle = dir.Angle();
        if (Mathf.Abs(angle - Mathf.Pi) <= 0.01f)
            angle = 0f;

        var sprite = new TextureRect
        {
            Name = "CelesteSlashFx",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = SlashFrames[0],
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Size = size,
            PivotOffset = size * 0.5f,
            Rotation = angle,
            Position = center - size * 0.5f,
            ZIndex = 12,
        };
        parent.AddChildSafely(sprite);
        Data.SlashFx.Add(new SlashFxVisual(sprite, dir, scale));
    }

    /// <summary>
    /// <c>DashUpdate</c> 每 0.02s 在中心附近喷一粒 <c>P_DashA</c> / <c>P_DashB</c>。
    /// </summary>
    internal static void TickDashStreaks(DanmakuSoul soul, Vector2 dashDir, float dt, bool wasDashB)
    {
        if (dashDir.LengthSquared() < 0.01f || !GodotObject.IsInstanceValid(soul.Node))
            return;

        Data.StreakWait -= dt;
        if (Data.StreakWait > 0f)
            return;

        Data.StreakWait = 0.02f;
        var parent = ResolveParent(soul);
        if (parent == null)
            return;

        var scale = DanmakuBlueSoulGameplay.WorldScale;
        var dir = dashDir.Normalized();
        var rng = new RandomNumberGenerator();
        rng.Randomize();
        var angle = dir.Angle() + rng.RandfRange(-Mathf.Pi / 6f, Mathf.Pi / 6f);
        var speed = rng.RandfRange(10f, 20f) * scale;
        var vel = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
        var px = Mathf.Max(2f, scale);
        var jitter = new Vector2(rng.RandfRange(-2f, 2f), rng.RandfRange(-2f, 2f)) * scale;
        var primary = wasDashB ? NormalHairColor : UsedHairColor;
        var secondary = wasDashB ? new Color("e05959") : new Color("75c9ff");
        var rect = new ColorRect
        {
            Name = "CelesteDashSpark",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Color = primary,
            Size = new Vector2(px, px),
            Position = soul.GetTrailSampleCenter() + jitter - new Vector2(px, px) * 0.5f,
            ZIndex = 11,
        };
        parent.AddChildSafely(rect);
        Data.Particles.Add(new DashParticle(
            rect,
            vel,
            1f,
            localSpace: true,
            life: rng.RandfRange(1f, 1.8f),
            lateFade: true,
            gravity: 8f * scale,
            blink: secondary));
    }

    /// <summary>
    /// <c>launched</c> 的 <c>SpeedRing</c>：0.5s 内每 0.15s 一枚，不在起跳当帧生成。
    /// </summary>
    internal static void BeginJumpRipples(bool sustained)
    {
        if (!sustained)
            return;

        Data.RippleActive = true;
        Data.RippleAccum = 0f;
    }

    internal static void TickJumpRipples(DanmakuSoul soul, float dt)
    {
        for (var i = Data.Ripples.Count - 1; i >= 0; i--)
        {
            if (Data.Ripples[i].Tick(dt))
                Data.Ripples.RemoveAt(i);
        }

        if (!Data.RippleActive || !GodotObject.IsInstanceValid(soul.Node))
            return;

        var parent = ResolveParent(soul);
        if (parent == null)
            return;

        var before = Data.RippleAccum;
        Data.RippleAccum += dt;
        if (Data.RippleAccum >= 0.5f)
        {
            Data.RippleActive = false;
            Data.RippleAccum = 0f;
            return;
        }

        if (Mathf.Floor(before / 0.15f) == Mathf.Floor(Data.RippleAccum / 0.15f))
            return;

        var speed = DanmakuBlueSoulGameplay.PhysicsSpeed;
        var angle = speed.LengthSquared() > 4f ? speed.Angle() : -Mathf.Pi * 0.5f;
        SpawnSpeedRing(parent, soul.GetTrailSampleCenter(), angle);
    }

    internal static void SpawnTrail(DanmakuSoul soul, bool wasDashB)
    {
        if (!GodotObject.IsInstanceValid(soul.Node))
            return;

        var parent = ResolveParent(soul);
        if (parent == null)
            return;

        var texture = DanmakuBlueSoulAssets.HeartTrailForDashes(DanmakuBlueSoulGameplay.Dashes);
        if (texture == null && (!soul.TryGetSpriteTexture(out texture) || texture == null))
            return;

        var tint = wasDashB ? TrailColorDouble : TrailColorSingle;
        var texSize = texture.GetSize();
        var ghost = new TextureRect
        {
            Name = "BlueDashTrail",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = texSize,
            PivotOffset = texSize * 0.5f,
            SelfModulate = tint,
            Modulate = new Color(1.25f, 1.25f, 1.25f, TrailStartAlpha),
            ZIndex = Math.Max(0, soul.Node.ZIndex - 1),
        };

        parent.AddChildSafely(ghost);
        ghost.PivotOffset = Vector2.Zero;
        if (soul.TryGetSpritePose(out var spritePos, out var spriteScale, out var spriteSize))
        {
            var scale = spriteScale * TrailScale;
            ghost.Scale = scale;
            var feet = spritePos + new Vector2(spriteSize.X * spriteScale.X * 0.5f, spriteSize.Y * spriteScale.Y);
            ghost.GlobalPosition = feet - new Vector2(texSize.X * scale.X * 0.5f, texSize.Y * scale.Y);
        }
        else
        {
            ghost.Scale = Vector2.One * TrailScale;
            ghost.GlobalPosition = soul.GetGlobalHitboxCenter() - texSize * 0.5f * TrailScale;
        }

        Data.Trails.Add(new TrailGhost(ghost, TrailStartAlpha, ghost.Scale));
    }

    internal static void Tick(float dt)
    {
        for (var i = Data.Trails.Count - 1; i >= 0; i--)
        {
            if (Data.Trails[i].Tick(dt))
                Data.Trails.RemoveAt(i);
        }

        for (var i = Data.Particles.Count - 1; i >= 0; i--)
        {
            if (Data.Particles[i].Tick(dt))
                Data.Particles.RemoveAt(i);
        }

        for (var i = Data.SlashFx.Count - 1; i >= 0; i--)
        {
            if (Data.SlashFx[i].Tick(dt))
                Data.SlashFx.RemoveAt(i);
        }
    }

    private static void SpawnSpeedRing(Control parent, Vector2 center, float angle)
    {
        var root = new Control
        {
            Name = "CelesteSpeedRing",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = center,
            ZIndex = 8,
        };
        parent.AddChildSafely(root);
        var lines = new ColorRect[16];
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = new ColorRect
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Color = Colors.White,
            };
            root.AddChildSafely(lines[i]);
        }

        var normal = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        Data.Ripples.Add(new SpeedRingVisual(root, lines, normal, DanmakuBlueSoulGameplay.WorldScale));
    }

    private static Control? ResolveParent(DanmakuSoul soul)
    {
        if (GodotObject.IsInstanceValid(soul.Node) && soul.Node.GetParent() is Control parent)
            return parent;

        if (SoulSimulation.CurrentArena is { } arena && GodotObject.IsInstanceValid(arena.Interior))
            return arena.Interior;

        return null;
    }

    private static void ClearAll()
    {
        foreach (var t in Data.Trails)
            t.Free();
        Data.Trails.Clear();
        foreach (var p in Data.Particles)
            p.Free();
        Data.Particles.Clear();
        foreach (var line in Data.SlashFx)
            line.Free();
        Data.SlashFx.Clear();
        foreach (var ripple in Data.Ripples)
            ripple.Free();
        Data.Ripples.Clear();
        Data.StreakWait = 0f;
        Data.RippleAccum = 0f;
        Data.RippleActive = false;
    }

    private sealed class TrailGhost
    {
        private readonly Control _node;
        private readonly float _startAlpha;
        private readonly Vector2 _baseScale;
        private float _elapsed;

        internal TrailGhost(Control node, float startAlpha, Vector2 baseScale)
        {
            _node = node;
            _startAlpha = startAlpha;
            _baseScale = baseScale;
        }

        internal bool Tick(float dt)
        {
            if (!GodotObject.IsInstanceValid(_node))
                return true;

            _elapsed += dt;
            var t = Mathf.Clamp(_elapsed / TrailFadeSeconds, 0f, 1f);
            var fade = t < 0.3f ? 0f : (t - 0.3f) / 0.7f;
            var bright = Mathf.Lerp(1.25f, 1f, fade);
            _node.Modulate = new Color(bright, bright, bright, (1f - fade) * _startAlpha);
            _node.Scale = _baseScale * Mathf.Lerp(1f, 1.08f, fade);
            if (t < 1f)
                return false;

            _node.QueueFree();
            return true;
        }

        internal void Free()
        {
            if (GodotObject.IsInstanceValid(_node))
                _node.QueueFree();
        }
    }

    private sealed class DashParticle
    {
        private readonly ColorRect _node;
        private readonly Color _primary;
        private readonly Color _blink;
        private readonly float _startAlpha;
        private readonly float _life;
        private readonly float _gravity;
        private readonly bool _localSpace;
        private readonly bool _lateFade;
        private Vector2 _velocity;
        private float _elapsed;

        internal DashParticle(
            ColorRect node,
            Vector2 velocity,
            float startAlpha,
            bool localSpace = false,
            float life = 0.3f,
            bool lateFade = false,
            float gravity = 0f,
            Color blink = default)
        {
            _node = node;
            _velocity = velocity;
            _startAlpha = startAlpha;
            _localSpace = localSpace;
            _life = life;
            _lateFade = lateFade;
            _gravity = gravity;
            _primary = node.Color;
            _blink = blink.A <= 0f ? node.Color : blink;
        }

        internal bool Tick(float dt)
        {
            if (!GodotObject.IsInstanceValid(_node))
                return true;

            _elapsed += dt;
            _velocity.Y += _gravity * dt;
            if (_localSpace)
                _node.Position += _velocity * dt;
            else
                _node.GlobalPosition += _velocity * dt;

            var t = Mathf.Clamp(_elapsed / _life, 0f, 1f);
            var fade = _lateFade ? (t < 0.75f ? 1f : (1f - t) / 0.25f) : 1f - t;
            var rgb = Mathf.PosMod(_elapsed, 0.2f) < 0.1f ? _primary : _blink;
            _node.Color = new Color(rgb.R, rgb.G, rgb.B, fade * _startAlpha);
            if (t < 1f)
                return false;

            _node.QueueFree();
            return true;
        }

        internal void Free()
        {
            if (GodotObject.IsInstanceValid(_node))
                _node.QueueFree();
        }
    }

    private static readonly Texture2D[] SlashFrames = new Texture2D[4];

    private static void EnsureSlashFrames()
    {
        if (SlashFrames[0] != null)
            return;

        for (var frame = 0; frame < 4; frame++)
            SlashFrames[frame] = MakeSlashFrame(frame);
    }

    /// <summary>24×8，对应重建里 <c>DrawImage(tex, -12, -4, 24, 8)</c>。</summary>
    private static Texture2D MakeSlashFrame(int frame)
    {
        var image = Image.CreateEmpty(24, 8, false, Image.Format.Rgba8);
        var reach = 7.2f + frame * 1.4f;
        var thick = 2.15f - frame * 0.28f;
        var gain = 1f - frame * 0.24f;
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 24; x++)
            {
                var dx = (x + 0.5f - 12f) / reach;
                var dy = (y + 0.5f - 3.5f) / thick;
                var density = 1f - (dx * dx + dy * dy);
                if (density <= 0f)
                    continue;

                var alpha = density * density * gain;
                if (alpha < 0.12f)
                    continue;

                image.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp(alpha, 0f, 1f)));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    private sealed class SlashFxVisual
    {
        private readonly TextureRect _sprite;
        private readonly Vector2 _dir;
        private readonly float _scale;
        private float _elapsed;
        private int _frame = -1;

        internal SlashFxVisual(TextureRect sprite, Vector2 dir, float scale)
        {
            _sprite = sprite;
            _dir = dir;
            _scale = scale;
        }

        internal bool Tick(float dt)
        {
            if (!GodotObject.IsInstanceValid(_sprite))
                return true;

            _elapsed += dt;
            _sprite.Position += _dir * (8f * _scale) * dt;
            var frame = Mathf.Clamp(Mathf.FloorToInt(_elapsed / 0.1f), 0, 3);
            if (frame != _frame)
            {
                _frame = frame;
                _sprite.Texture = SlashFrames[frame];
            }

            if (_elapsed < 0.4f)
                return false;

            _sprite.QueueFree();
            return true;
        }

        internal void Free()
        {
            if (GodotObject.IsInstanceValid(_sprite))
                _sprite.QueueFree();
        }
    }

    /// <summary>
    /// <c>SpeedRing.DrawRing</c>：半径 4→14，沿速度压到一半，alpha 0.6→0，约 1/3 秒，并沿法线 10px/s 漂移。
    /// </summary>
    private sealed class SpeedRingVisual
    {
        private readonly Control _root;
        private readonly ColorRect[] _lines;
        private readonly Vector2 _normal;
        private readonly float _scale;
        private float _lerp;

        internal SpeedRingVisual(Control root, ColorRect[] lines, Vector2 normal, float scale)
        {
            _root = root;
            _lines = lines;
            _normal = normal;
            _scale = scale;
            Redraw();
        }

        internal bool Tick(float dt)
        {
            if (!GodotObject.IsInstanceValid(_root))
                return true;

            _lerp += 3f * dt;
            _root.Position += _normal * (10f * _scale) * dt;
            if (_lerp >= 1f)
            {
                _root.QueueFree();
                return true;
            }

            Redraw();
            return false;
        }

        private void Redraw()
        {
            var maxRadius = Mathf.Lerp(4f, 14f, _lerp) * _scale;
            var alpha = Mathf.Lerp(0.6f, 0f, _lerp);
            var color = new Color(1f, 1f, 1f, alpha);
            var thick = Mathf.Max(1f, _scale);
            const float step = 0.3926991f;
            var prev = VectorAt(0f, maxRadius);
            for (var i = 1; i <= 8; i++)
            {
                var next = VectorAt(i * step, maxRadius);
                PlaceSegment(_lines[(i - 1) * 2], prev, next, thick, color);
                PlaceSegment(_lines[(i - 1) * 2 + 1], -prev, -next, thick, color);
                prev = next;
            }
        }

        private Vector2 VectorAt(float radians, float maxRadius)
        {
            var vector = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
            var along = Mathf.Abs(vector.Dot(_normal));
            return vector * Mathf.Lerp(maxRadius, maxRadius * 0.5f, along);
        }

        internal void Free()
        {
            if (GodotObject.IsInstanceValid(_root))
                _root.QueueFree();
        }
    }

    private static void PlaceSegment(ColorRect rect, Vector2 a, Vector2 b, float thick, Color color)
    {
        var delta = b - a;
        var len = Mathf.Max(0.5f, delta.Length());
        var angle = delta.Angle();
        rect.Size = new Vector2(len, thick);
        rect.PivotOffset = new Vector2(0f, thick * 0.5f);
        rect.Rotation = angle;
        rect.Position = a - new Vector2(0f, thick * 0.5f).Rotated(angle);
        rect.Color = color;
        rect.Visible = true;
    }
}

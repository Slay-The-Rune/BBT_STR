using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Random;

namespace BBT_STR.Combat;

/// <summary>
/// Rotating Slash 演出主机：框内 surface 高光、预警线、扩散圆、世界刀光三角、粒子、框抖。
/// 对齐 <c>docs/RotatingSlash/EFFECTS.md</c>（无 mod <c>_Draw</c>，用 Polygon2D / TextureRect）。
/// </summary>
internal sealed class DanmakuRotatingSlashFxHost
{
    private readonly Control _root;

    private readonly Control _clipped;

    private readonly Control _world;

    private readonly List<MarkerPair> _markers = [];

    private readonly List<BeamVisual> _beams = [];

    private readonly List<ParticleVisual> _particles = [];

    private TextureRect? _circle;

    private CanvasItemMaterial? _addMaterial;

    private ImageTexture? _radialTexture;

    private float _circleSize;

    private float _circleAlpha = 1f;

    private Color _circleOuter = new(128f / 255f, 0f, 0f);

    private Vector2 _circleCenter;

    private bool _circleActive;

    private Vector2 _shakeBaseOffset;

    private bool _shaking;

    private TextureRect? _soulRipple;

    private float _soulRippleElapsed = -1f;

    private Vector2 _soulRippleCenter;

    private const float ShakeAmplitudePx = 10f;

    private const float SoulRippleSeconds = 0.45f;

    private DanmakuRotatingSlashFxHost(Control root, Control clipped, Control world)
    {
        _root = root;
        _clipped = clipped;
        _world = world;
    }

    internal static DanmakuRotatingSlashFxHost Attach(DanmakuArena arena)
    {
        var interior = arena.Interior;
        var size = interior.Size;

        // 挂在 Arena 根上，世界刀光可画出框外扫到角色/敌人侧（截图超长斩线）。
        var root = new Control
        {
            Name = "RotatingSlashFx",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = interior.Position,
            Size = size,
            ZIndex = 80,
        };

        var clipped = new Control
        {
            Name = "ClippedHighlight",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = true,
            Position = Vector2.Zero,
            Size = size,
            ZIndex = 1,
        };

        // 超大世界层：原点仍对齐可玩区左上，便于用弹场局部坐标。
        const float worldPad = 1400f;
        var world = new Control
        {
            Name = "WorldStreaks",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipContents = false,
            Position = new Vector2(-worldPad, -worldPad),
            Size = size + new Vector2(worldPad * 2f, worldPad * 2f),
            ZIndex = 0,
        };

        root.AddChildSafely(world);
        root.AddChildSafely(clipped);
        arena.Node.AddChildSafely(root);

        var host = new DanmakuRotatingSlashFxHost(root, clipped, world);
        host._worldPad = worldPad;
        return host;
    }

    private float _worldPad;

    private Vector2 ToWorldLocal(Vector2 playableLocal) =>
        playableLocal + new Vector2(_worldPad, _worldPad);

    internal void BeginShake(DanmakuArena arena)
    {
        if (_shaking)
            return;

        _shakeBaseOffset = arena.LayoutOffset;
        _shaking = true;
    }

    internal void TickShake(DanmakuArena arena, Rng rng)
    {
        if (!_shaking)
            return;

        // 比 DR ±1~2 更猛，截图观感需要明显抖框。
        var amp = (int)ShakeAmplitudePx;
        var dx = rng.NextInt(-amp, amp + 1);
        var dy = rng.NextInt(-amp, amp + 1);
        arena.ApplyLayoutOffset(_shakeBaseOffset + new Vector2(dx, dy));
    }

    internal void EndShake(DanmakuArena arena)
    {
        if (!_shaking)
            return;

        arena.ApplyLayoutOffset(_shakeBaseOffset);
        _shaking = false;
    }

    internal void ShowAimMarkers(
        Vector2 aimCenter,
        int slashNumber,
        float aimDirectionDegrees,
        float randomOffset,
        float timer,
        float totalAimFrames,
        Color tint,
        float? oppositeAimDirectionDegrees = null)
    {
        var setCount = oppositeAimDirectionDegrees.HasValue ? 2 : 1;
        EnsureMarkerCount(slashNumber * setCount);

        // DR: xscale = timer*0.2；略提高下限，避免刚出现时几乎看不见旋转。
        var xScale = Mathf.Max(timer * 0.35f, 1.5f);
        var yScale = 1.2f + 2.2f * (1f - timer / Mathf.Max(totalAimFrames, 1f));

        PlaceAimMarkerSet(
            aimCenter,
            slashNumber,
            aimDirectionDegrees,
            randomOffset,
            tint,
            xScale,
            yScale,
            markerOffset: 0);

        if (oppositeAimDirectionDegrees is float oppositeDir)
        {
            PlaceAimMarkerSet(
                aimCenter,
                slashNumber,
                oppositeDir,
                randomOffset,
                tint,
                xScale,
                yScale,
                markerOffset: slashNumber);
        }

        for (var a = slashNumber * setCount; a < _markers.Count; a++)
            _markers[a].Root.Visible = false;
    }

    private void PlaceAimMarkerSet(
        Vector2 aimCenter,
        int slashNumber,
        float aimDirectionDegrees,
        float randomOffset,
        Color tint,
        float xScale,
        float yScale,
        int markerOffset)
    {
        for (var a = 0; a < slashNumber; a++)
        {
            var dir = (360f / (slashNumber * 2f)) * a + randomOffset + aimDirectionDegrees;
            var pair = _markers[markerOffset + a];
            pair.Root.Visible = true;
            pair.Root.Position = aimCenter;
            pair.Root.RotationDegrees = dir;
            // gradient_0 为灰度白晕+黑芯，Modulate 染成灰→红
            pair.Gradient.Modulate = tint;
            pair.Marker.Modulate = Colors.Black;
            ApplyMarkerScale(pair.Gradient, xScale, yScale);
            ApplyMarkerScale(pair.Marker, xScale, yScale);
        }
    }

    internal void HideAimMarkers()
    {
        foreach (var pair in _markers)
            pair.Root.Visible = false;
    }

    internal void SpawnCircle(Vector2 center)
    {
        EnsureCircle();
        _circleCenter = center;
        _circleSize = 0f;
        _circleAlpha = 1f;
        // 回到偏淡的红晕，避免盖过斩线
        _circleOuter = new Color(140f / 255f, 0f, 0f);
        _circleActive = true;
        if (_circle != null)
        {
            _circle.Visible = true;
            SyncCircleVisual();
        }

        BeginSoulRipple(center);
    }

    internal void TickCircle(float delta)
    {
        TickSoulRipple(delta);

        if (!_circleActive || _circle == null)
            return;

        var frame = delta * 30f;
        _circleSize = Mathf.MoveToward(_circleSize, 960f, 40f * frame);
        _circleOuter = new Color(
            _circleOuter.R,
            Mathf.MoveToward(_circleOuter.G, 0f, (255f / 28f) / 255f * frame),
            Mathf.MoveToward(_circleOuter.B, 0f, (255f / 28f) / 255f * frame));

        // 仍比原版稍慢淡出，但不再拖很久
        if (_circleSize > 180f)
            _circleAlpha -= 0.055f * frame;
        if (_circleAlpha <= 0f)
        {
            _circleActive = false;
            _circle.Visible = false;
            return;
        }

        SyncCircleVisual();
    }

    private void BeginSoulRipple(Vector2 center)
    {
        EnsureSoulRipple();
        _soulRippleCenter = center;
        _soulRippleElapsed = 0f;
        if (_soulRipple != null)
        {
            _soulRipple.Visible = true;
            _soulRipple.Modulate = new Color(1f, 1f, 1f, 0.95f);
            SyncSoulRipple();
        }
    }

    private void TickSoulRipple(float delta)
    {
        if (_soulRippleElapsed < 0f || _soulRipple == null)
            return;

        _soulRippleElapsed += delta;
        if (_soulRippleElapsed >= SoulRippleSeconds)
        {
            _soulRipple.Visible = false;
            _soulRippleElapsed = -1f;
            return;
        }

        SyncSoulRipple();
    }

    private void SyncSoulRipple()
    {
        if (_soulRipple == null || _soulRippleElapsed < 0f)
            return;

        var u = Mathf.Clamp(_soulRippleElapsed / SoulRippleSeconds, 0f, 1f);
        // 轻微白环：小幅外扩、低透明度
        var scale = Mathf.Lerp(0.55f, 1.6f, u);
        var alpha = u < 0.25f ? 0.35f : Mathf.Lerp(0.35f, 0f, (u - 0.25f) / 0.75f);
        var baseSize = 40f;
        _soulRipple.Size = new Vector2(baseSize, baseSize);
        _soulRipple.PivotOffset = _soulRipple.Size * 0.5f;
        _soulRipple.Scale = new Vector2(scale, scale);
        _soulRipple.Position = _soulRippleCenter - _soulRipple.PivotOffset;
        _soulRipple.Modulate = new Color(1f, 1f, 1f, alpha);
    }

    private void EnsureSoulRipple()
    {
        if (_soulRipple != null)
            return;

        // 白环：与截图魂周围锯齿白圈接近（程序生成环形）
        var tex = CreateRingTexture();
        _soulRipple = new TextureRect
        {
            Name = "SoulRipple",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = tex,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Visible = false,
            ZIndex = 5,
        };
        _clipped.AddChildSafely(_soulRipple);
    }

    private static ImageTexture CreateRingTexture()
    {
        const int size = 64;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var c = (size - 1) * 0.5f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var d = new Vector2(x - c, y - c).Length() / c;
                // 两层环：外环 + 内环
                var a1 = 1f - Mathf.Abs(d - 0.72f) / 0.14f;
                var a2 = 1f - Mathf.Abs(d - 0.42f) / 0.1f;
                var a = Mathf.Clamp(Mathf.Max(a1, a2 * 0.75f), 0f, 1f);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    internal BeamVisual SpawnBeam(Vector2 origin, float directionDegrees, bool slashDirPositive, Color? overrideColor = null)
    {
        var worldPoly = CreateTrianglePoly("WorldBeam");
        var clipPoly = CreateTrianglePoly("ClipBeam");
        _world.AddChildSafely(worldPoly);
        _clipped.AddChildSafely(clipPoly);

        var beam = new BeamVisual(
            worldPoly,
            clipPoly,
            origin,
            directionDegrees,
            slashDirPositive,
            new Vector2(_worldPad, _worldPad));
        beam.Width = DanmakuRotatingSlashBeamBullet.InitialWidth;
        beam.ImageAlpha = 1f;
        beam.Sync(overrideColor);
        _beams.Add(beam);
        return beam;
    }

    internal void TickBeams(float delta, out bool anyWideEnoughToShake)
    {
        _ = delta;
        anyWideEnoughToShake = false;

        for (var i = _beams.Count - 1; i >= 0; i--)
        {
            var beam = _beams[i];
            if (beam.Width > 4f)
                anyWideEnoughToShake = true;

            // 已销毁的 Polygon 清掉引用
            if (!GodotObject.IsInstanceValid(beam.WorldPoly) || beam.Width < 0.5f)
                _beams.RemoveAt(i);
        }
    }

    internal IReadOnlyList<BeamVisual> Beams => _beams;

    internal void SpawnSlashParticles(Vector2 origin, float directionDegrees, Rng rng)
    {
        EnsureAddMaterial();
        var mark = LoadSlashMark();
        if (mark == null)
            return;

        var markScaleX = 5f + rng.NextFloat() * 3f;
        var markScaleY = 2f + rng.NextFloat();

        SpawnMarkParticle(ToWorldLocal(origin), directionDegrees, mark, Colors.Red, markScaleX, markScaleY, 4f / 30f);
        SpawnMarkParticle(ToWorldLocal(origin), directionDegrees, mark, Colors.Black, markScaleY * 0.85f, markScaleY * 0.85f, 4f / 30f);

        SpawnScatterSide(origin, directionDegrees, mark, rng);
        SpawnScatterSide(origin, directionDegrees + 180f, mark, rng);
    }

    internal void TickParticles(float delta)
    {
        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Elapsed += delta;
            var u = Mathf.Clamp(p.Elapsed / p.LifeSeconds, 0f, 1f);
            var s = Mathf.Lerp(1f, 0f, u);
            p.Node.Scale = new Vector2(p.BaseScale.X * s, p.BaseScale.Y * s);
            if (u >= 1f)
            {
                if (GodotObject.IsInstanceValid(p.Node))
                    p.Node.QueueFree();
                _particles.RemoveAt(i);
            }
        }
    }

    internal void Dispose()
    {
        foreach (var beam in _beams)
            beam.Dispose();
        _beams.Clear();

        foreach (var p in _particles)
        {
            if (GodotObject.IsInstanceValid(p.Node))
                p.Node.QueueFree();
        }

        _particles.Clear();

        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }

    private void SpawnScatterSide(Vector2 origin, float baseDir, Texture2D mark, Rng rng)
    {
        var count = 4 + rng.NextInt(0, 4);
        for (var i = 0; i < count; i++)
        {
            var lifeFrames = 12 + rng.NextInt(0, 9);
            var diist = -20f + rng.NextFloat() * 60f;
            var angle = baseDir + (rng.NextFloat() * 20f - 10f);
            var pos = origin;
            var step = DanmakuRotatingSlashMath.LengthDir(5f, angle);
            for (var walk = 0; walk < 50; walk++)
            {
                pos += step;
                if (pos.X < 0f || pos.Y < 0f || pos.X > _clipped.Size.X || pos.Y > _clipped.Size.Y)
                    break;
            }

            pos += DanmakuRotatingSlashMath.LengthDir(diist, angle);
            SpawnMarkParticle(ToWorldLocal(pos), angle, mark, Colors.Red, 0.3f, 0.15f, lifeFrames / 30f);
        }
    }

    private void SpawnMarkParticle(
        Vector2 centerInWorldLocal,
        float degrees,
        Texture2D texture,
        Color color,
        float scaleX,
        float scaleY,
        float lifeSeconds)
    {
        var size = texture.GetSize();
        var node = new TextureRect
        {
            Name = "SlashMark",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = size,
            PivotOffset = size * 0.5f,
            Position = centerInWorldLocal - size * 0.5f,
            RotationDegrees = degrees,
            Modulate = color,
            Scale = new Vector2(scaleX, scaleY),
            ZIndex = 20,
        };
        _world.AddChildSafely(node);
        _particles.Add(new ParticleVisual(node, new Vector2(scaleX, scaleY), lifeSeconds));
    }

    private void EnsureMarkerCount(int count)
    {
        while (_markers.Count < count)
        {
            var root = new Control
            {
                Name = "AimMarker",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };

            var gradient = CreateMarkerSprite("Gradient", DanmakuRotatingSlashAssets.MarkerGradient);
            var marker = CreateMarkerSprite("Marker", DanmakuRotatingSlashAssets.Marker);
            root.AddChildSafely(gradient);
            root.AddChildSafely(marker);
            _clipped.AddChildSafely(root);
            _markers.Add(new MarkerPair(root, gradient, marker));
        }
    }

    private static TextureRect CreateMarkerSprite(string name, string path)
    {
        var texture = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        var size = texture?.GetSize() ?? new Vector2(32f, 8f);
        return new TextureRect
        {
            Name = name,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
            Size = size,
            PivotOffset = size * 0.5f,
            Position = -size * 0.5f,
        };
    }

    private static void ApplyMarkerScale(TextureRect sprite, float xScale, float yScale)
    {
        // GM draw_sprite_ext xscale/yscale：沿旋转方向拉长
        sprite.Scale = new Vector2(xScale, yScale);
    }

    private void EnsureCircle()
    {
        if (_circle != null)
            return;

        EnsureAddMaterial();
        _radialTexture = CreateRadialTexture();
        _circle = new TextureRect
        {
            Name = "KnightCircle",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Texture = _radialTexture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Material = _addMaterial,
            Visible = false,
            ZIndex = 0,
        };
        _clipped.AddChildSafely(_circle);
    }

    private void SyncCircleVisual()
    {
        if (_circle == null)
            return;

        var diameter = Mathf.Max(_circleSize * 2f, 1f);
        _circle.Size = new Vector2(diameter, diameter);
        _circle.Position = _circleCenter - _circle.Size * 0.5f;
        _circle.Modulate = new Color(_circleOuter.R, _circleOuter.G, _circleOuter.B, _circleAlpha);
    }

    private void EnsureAddMaterial()
    {
        _addMaterial ??= new CanvasItemMaterial
        {
            BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
        };
    }

    private static ImageTexture CreateRadialTexture()
    {
        const int size = 128;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        var center = (size - 1) * 0.5f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var d = new Vector2(x - center, y - center).Length() / center;
                var a = Mathf.Clamp(1f - d, 0f, 1f);
                // 中心 color_1=黑(加色无效)，外缘白通道由 Modulate 染成红
                image.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    private static Polygon2D CreateTrianglePoly(string name) =>
        new()
        {
            Name = name,
            Color = Colors.Red,
            Antialiased = false,
            ZIndex = 10,
        };

    private static Texture2D? LoadSlashMark() =>
        ResourceLoader.Exists(DanmakuRotatingSlashAssets.SlashMark)
            ? GD.Load<Texture2D>(DanmakuRotatingSlashAssets.SlashMark)
            : null;

    private sealed class MarkerPair(Control root, TextureRect gradient, TextureRect marker)
    {
        internal Control Root { get; } = root;

        internal TextureRect Gradient { get; } = gradient;

        internal TextureRect Marker { get; } = marker;
    }

    private sealed class ParticleVisual(TextureRect node, Vector2 baseScale, float lifeSeconds)
    {
        internal TextureRect Node { get; } = node;

        internal Vector2 BaseScale { get; } = baseScale;

        internal float LifeSeconds { get; } = lifeSeconds;

        internal float Elapsed { get; set; }
    }

    internal sealed class BeamVisual
    {
        internal BeamVisual(
            Polygon2D world,
            Polygon2D clipped,
            Vector2 origin,
            float directionDegrees,
            bool slashDirPositive,
            Vector2 worldPadOffset)
        {
            WorldPoly = world;
            ClippedPoly = clipped;
            Origin = origin;
            DirectionDegrees = directionDegrees;
            SlashDirPositive = slashDirPositive;
            WorldPadOffset = worldPadOffset;
        }

        internal Polygon2D WorldPoly { get; }

        internal Polygon2D ClippedPoly { get; }

        internal Vector2 Origin { get; }

        internal Vector2 WorldPadOffset { get; }

        internal float DirectionDegrees { get; }

        internal bool SlashDirPositive { get; }

        internal float Width { get; set; } = 64f;

        internal float ImageAlpha { get; set; } = 1f;

        internal void Sync(Color? overrideColor = null)
        {
            DanmakuRotatingSlashMath.GetTrianglePoints(
                Origin,
                DirectionDegrees,
                Width,
                ImageAlpha,
                SlashDirPositive,
                out var p0,
                out var p1,
                out var p2);

            var clipPoints = new Vector2[] { p0, p1, p2 };
            var worldPoints = new Vector2[]
            {
                p0 + WorldPadOffset,
                p1 + WorldPadOffset,
                p2 + WorldPadOffset,
            };

            if (GodotObject.IsInstanceValid(WorldPoly))
                WorldPoly.Polygon = worldPoints;
            if (GodotObject.IsInstanceValid(ClippedPoly))
                ClippedPoly.Polygon = clipPoints;

            var color = overrideColor ?? DanmakuRotatingSlashMath.SlashColor(ImageAlpha);
            var worldA = Mathf.Clamp(ImageAlpha * 2f, 0f, 1f);
            if (GodotObject.IsInstanceValid(WorldPoly))
            {
                WorldPoly.Color = new Color(color.R, color.G, color.B, worldA);
                WorldPoly.Visible = worldA > 0.02f;
            }

            if (GodotObject.IsInstanceValid(ClippedPoly))
            {
                ClippedPoly.Color = new Color(color.R, color.G, color.B, Mathf.Clamp(ImageAlpha * 1.35f, 0f, 1f));
                ClippedPoly.Visible = ImageAlpha > 0.02f;
            }
        }

        internal void Dispose()
        {
            if (GodotObject.IsInstanceValid(WorldPoly))
                WorldPoly.QueueFree();
            if (GodotObject.IsInstanceValid(ClippedPoly))
                ClippedPoly.QueueFree();
        }
    }
}

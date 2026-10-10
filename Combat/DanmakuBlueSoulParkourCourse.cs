using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// Celeste 尖刺方向（贴图尖端朝向）。
/// </summary>
internal enum DanmakuCelesteSpikeDir
{
    Up,
    Down,
    Left,
    Right,
}

/// <summary>
/// 蓝魂跑酷课程：实心平台 + 可擦弹尖刺。尺寸对齐 <see cref="DanmakuBlueSoulGameplay.FeelScale"/>。
/// <para>
/// Celeste：一格 8px，玛德琳判定约 8×11。蓝魂判定 16×16、贴图 40×40、FeelScale=2.5 →
/// 世界一格 = 8×2.5 = 20px。魂贴图约 2 格高，接近玛德琳（含头发）相对尖刺的视觉比例。
/// 源贴图约 7×9，勿 1:1 使用；显示边长按 TilePx/8 放大并用 Nearest 过滤。
/// </para>
/// </summary>
internal sealed class DanmakuBlueSoulParkourCourse
{
    /// <summary>与 <see cref="DanmakuBlueSoulGameplay.FeelScale"/> 同步。</summary>
    internal const float FeelScale = DanmakuBlueSoulGameplay.FeelScale;

    /// <summary>Celeste 设计格（像素）。</summary>
    internal const float CelesteTilePx = 8f;

    /// <summary>弹幕框内一格边长（像素）。</summary>
    internal const float TilePx = CelesteTilePx * FeelScale;

    /// <summary>源 tip 贴图相对 Celeste 8px 格的缩放。</summary>
    internal const float SpikeArtScale = TilePx / CelesteTilePx;

    private const string SpikeRoot = "res://BBT_STR/images/danmaku/celeste";

    private const float SpikeGrazePoints = 2f;

    private readonly Control _root;

    private readonly List<DanmakuGrazeTarget> _grazeTargets = [];

    private readonly List<SpikeHazard> _spikes = [];

    private DanmakuBlueSoulParkourCourse(Control root) => _root = root;

    internal Vector2 SpawnNodePosition { get; private set; }

    internal static DanmakuBlueSoulParkourCourse? TryCreate(DanmakuArena arena)
    {
        if (!GodotObject.IsInstanceValid(arena.Interior))
            return null;

        var root = new Control
        {
            Name = "BlueSoulParkour",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 0,
        };
        arena.Interior.AddChildSafely(root);

        var course = new DanmakuBlueSoulParkourCourse(root);
        course.Build(arena.BulletCoordinateBounds);
        return course;
    }

    internal void RegisterGraze(DanmakuBulletField field)
    {
        foreach (var target in _grazeTargets)
            field.RegisterGrazeTarget(target);
    }

    internal void UnregisterGraze(DanmakuBulletField field)
    {
        foreach (var target in _grazeTargets)
            field.UnregisterGrazeTarget(target);
    }

    /// <summary>与灵魂判定重叠的尖刺伤害盒（擦弹另走 GrazeTarget）。</summary>
    internal IEnumerable<Rect2> EnumerateDamageHitboxes()
    {
        foreach (var spike in _spikes)
            yield return spike.DamageHitbox;
    }

    internal void Dispose()
    {
        DanmakuParkourSolids.Clear();
        _spikes.Clear();
        _grazeTargets.Clear();

        if (GodotObject.IsInstanceValid(_root))
            _root.QueueFree();
    }

    private void Build(Rect2 bounds)
    {
        DanmakuParkourSolids.Clear();

        float T(float tiles) => tiles * TilePx;

        var left = bounds.Position.X;
        var top = bounds.Position.Y;
        var right = bounds.End.X;
        var bottom = bounds.End.Y;
        var midX = bounds.GetCenter().X;

        // —— 起点平台（偏左下）——
        var startW = T(10f);
        var startH = T(1.5f);
        var startX = left + T(3f);
        var startY = bottom - T(6f) - startH;
        AddPlatform(startX, startY, startW, startH);

        // 可见心约 40×40，中心对准平台顶面中线偏左
        SpawnNodePosition = new Vector2(
            startX + T(2f) - DanmakuSoul.HitboxSize.X * 0.5f,
            startY - DanmakuSoul.HitboxSize.Y * 0.5f - 20f);

        // —— 中间踏脚石 ——
        var step1X = midX - T(8f);
        var step1Y = bottom - T(10f);
        var step1W = T(5f);
        AddPlatform(step1X, step1Y, step1W, T(1.2f));

        var step2X = midX + T(2f);
        var step2Y = bottom - T(14f);
        AddPlatform(step2X, step2Y, T(4.5f), T(1.2f));

        AddPlatform(midX - T(3f), bottom - T(18f), T(6f), T(1.2f));

        // —— 右侧高台 + 可攀爬立柱 ——
        var pillarW = T(2f);
        var pillarH = T(12f);
        var pillarX = right - T(8f);
        var pillarY = bottom - T(8f) - pillarH;
        AddPlatform(pillarX, pillarY, pillarW, pillarH);

        var roofX = pillarX - T(6f);
        var roofY = pillarY - T(1.2f);
        var roofW = T(8f);
        var roofH = T(1.2f);
        AddPlatform(roofX, roofY, roofW, roofH);

        // —— 天花板短梁 ——
        AddPlatform(left + T(14f), top + T(4f), T(12f), T(1.2f));

        // —— 尖刺：Up = 尖朝上（地板/平台顶）；Down = 尖朝下（挂在底面）——
        var upSize = SpikeVisualSize(DanmakuCelesteSpikeDir.Up);
        var leftSize = SpikeVisualSize(DanmakuCelesteSpikeDir.Left);

        var pitX = startX + startW + T(1f);
        var pitW = midX - T(2f) - pitX;
        PlaceSpikeRow(DanmakuCelesteSpikeDir.Up, pitX, bottom - upSize.Y, pitW);

        PlaceSpikeRow(DanmakuCelesteSpikeDir.Up, step1X, step1Y - upSize.Y, step1W);

        PlaceSpikeColumn(
            DanmakuCelesteSpikeDir.Left,
            pillarX - leftSize.X,
            pillarY + T(2f),
            T(8f));

        PlaceSpikeRow(DanmakuCelesteSpikeDir.Down, roofX, roofY + roofH, roofW - T(2f));
    }

    private void AddPlatform(float x, float y, float w, float h)
    {
        DanmakuParkourSolids.Add(x, y, w, h);

        var plate = new ColorRect
        {
            Name = "ParkourSolid",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2(x, y),
            Size = new Vector2(w, h),
            Color = new Color(0.75f, 0.82f, 0.95f, 0.92f),
        };
        _root.AddChildSafely(plate);

        var edge = new ColorRect
        {
            Name = "ParkourSolidEdge",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = Vector2.Zero,
            Size = new Vector2(w, Mathf.Max(2f, TilePx * 0.12f)),
            Color = new Color(0.95f, 0.98f, 1f, 1f),
        };
        plate.AddChildSafely(edge);
    }

    private void PlaceSpikeRow(DanmakuCelesteSpikeDir dir, float x, float y, float width)
    {
        var size = SpikeVisualSize(dir);
        if (size.X <= 0f)
            return;

        var count = Mathf.Max(1, Mathf.FloorToInt(width / size.X));
        for (var i = 0; i < count; i++)
            AddSpike(dir, x + i * size.X, y);
    }

    private void PlaceSpikeColumn(DanmakuCelesteSpikeDir dir, float x, float y, float height)
    {
        var size = SpikeVisualSize(dir);
        if (size.Y <= 0f)
            return;

        var count = Mathf.Max(1, Mathf.FloorToInt(height / size.Y));
        for (var i = 0; i < count; i++)
            AddSpike(dir, x, y + i * size.Y);
    }

    private void AddSpike(DanmakuCelesteSpikeDir dir, float x, float y)
    {
        var visual = SpikeVisualSize(dir);
        var texturePath = TexturePath(dir);
        Control node;

        if (ResourceLoader.Exists(texturePath))
        {
            var tex = GD.Load<Texture2D>(texturePath);
            var sprite = new TextureRect
            {
                Name = $"Spike_{dir}",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Position = new Vector2(x, y),
                Size = visual,
                Texture = tex,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            };
            node = sprite;
        }
        else
        {
            node = new ColorRect
            {
                Name = $"SpikeFallback_{dir}",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Position = new Vector2(x, y),
                Size = visual,
                Color = new Color(0.85f, 0.9f, 1f, 0.95f),
            };
        }

        _root.AddChildSafely(node);

        var damage = DamageHitbox(dir, x, y, visual);
        var graze = GrazeHitbox(dir, x, y, visual);
        var hazard = new SpikeHazard(damage);
        _spikes.Add(hazard);

        var grazeTarget = new DanmakuGrazeTarget
        {
            GetHitbox = () => graze,
            GrazePoints = SpikeGrazePoints,
        };
        _grazeTargets.Add(grazeTarget);
    }

    private static string TexturePath(DanmakuCelesteSpikeDir dir) =>
        dir switch
        {
            DanmakuCelesteSpikeDir.Up => $"{SpikeRoot}/spike_up.png",
            DanmakuCelesteSpikeDir.Down => $"{SpikeRoot}/spike_down.png",
            DanmakuCelesteSpikeDir.Left => $"{SpikeRoot}/spike_left.png",
            DanmakuCelesteSpikeDir.Right => $"{SpikeRoot}/spike_right.png",
            _ => $"{SpikeRoot}/spike_down.png",
        };

    /// <summary>源艺术约 9×7 / 7×9，按 Celeste 8px 格对齐到 TilePx。</summary>
    private static Vector2 SpikeVisualSize(DanmakuCelesteSpikeDir dir)
    {
        // 原生像素（含透明边）；横向刺 7×9，纵向 9×7
        var native = dir is DanmakuCelesteSpikeDir.Left or DanmakuCelesteSpikeDir.Right
            ? new Vector2(7f, 9f)
            : new Vector2(9f, 7f);
        return native * SpikeArtScale;
    }

    /// <summary>伤害盒略小于贴图，尖端可擦弹。</summary>
    private static Rect2 DamageHitbox(DanmakuCelesteSpikeDir dir, float x, float y, Vector2 visual)
    {
        const float inset = 0.18f;
        return dir switch
        {
            DanmakuCelesteSpikeDir.Down => new Rect2(
                x + visual.X * inset,
                y + visual.Y * 0.15f,
                visual.X * (1f - inset * 2f),
                visual.Y * 0.85f),
            DanmakuCelesteSpikeDir.Up => new Rect2(
                x + visual.X * inset,
                y,
                visual.X * (1f - inset * 2f),
                visual.Y * 0.85f),
            DanmakuCelesteSpikeDir.Left => new Rect2(
                x,
                y + visual.Y * inset,
                visual.X * 0.85f,
                visual.Y * (1f - inset * 2f)),
            DanmakuCelesteSpikeDir.Right => new Rect2(
                x + visual.X * 0.15f,
                y + visual.Y * inset,
                visual.X * 0.85f,
                visual.Y * (1f - inset * 2f)),
            _ => new Rect2(x, y, visual.X, visual.Y),
        };
    }

    private static Rect2 GrazeHitbox(DanmakuCelesteSpikeDir dir, float x, float y, Vector2 visual)
    {
        // 比伤害盒略大，便于擦边拿 TP
        var damage = DamageHitbox(dir, x, y, visual);
        return damage.Grow(TilePx * 0.15f);
    }

    private readonly record struct SpikeHazard(Rect2 DamageHitbox);
}

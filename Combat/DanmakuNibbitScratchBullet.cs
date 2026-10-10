using Godot;

namespace BBT_STR.Combat;

/// <summary>
/// 小啃兽抓痕：贴图原生尺寸居中不拉伸；碰撞约为贴图的 90%，居中于行/列带。
/// 纵扫直接播 <c>strike_u_0–5</c>（自上而下）。
/// 横扫把同一套帧顺时针转 90°（自右而左），不用 <c>strike_F_*</c>（爪痕仍是竖的，且有空帧）。
/// 存活期内播完一遍。
/// </summary>
internal static class DanmakuNibbitScratchBullet
{
    internal const string TypeId = "nibbit_scratch";

    internal const int FrameCount = DanmakuBulletAssets.NibbitStrikeFrameCount;

    internal const float DefaultGrazePoints = 3f;

    internal const float DefaultLifeSeconds = 0.75f;

    internal const float FadeOutSeconds = 0.12f;

    /// <summary>碰撞相对贴图尺寸的比例。</summary>
    private const float HitboxScale = 0.9f;

    internal const int BandCount = 3;

    private static readonly Vector2 FallbackHorizontalVisualSize = new(336f, 112f);

    private static readonly Vector2 FallbackVerticalVisualSize = new(112f, 336f);

    private static Texture2D[]? _horizontalFrames;

    private static Texture2D[]? _verticalFrames;

    internal static DanmakuBullet CreateLane(
        Rect2 playableBounds,
        int laneIndex,
        int damage,
        float lifeSeconds = DefaultLifeSeconds) =>
        CreateBand(
            GetLaneRect(playableBounds, laneIndex),
            vertical: false,
            FallbackHorizontalVisualSize,
            damage,
            lifeSeconds);

    internal static DanmakuBullet CreateColumn(
        Rect2 playableBounds,
        int columnIndex,
        int damage,
        float lifeSeconds = DefaultLifeSeconds) =>
        CreateBand(
            GetColumnRect(playableBounds, columnIndex),
            vertical: true,
            FallbackVerticalVisualSize,
            damage,
            lifeSeconds);

    private static DanmakuBullet CreateBand(
        Rect2 band,
        bool vertical,
        Vector2 fallbackVisualSize,
        int damage,
        float lifeSeconds)
    {
        var visualSize = GetFrameTexture(vertical, 0)?.GetSize() ?? fallbackVisualSize;
        var hitboxSize = visualSize * HitboxScale;
        var position = band.GetCenter() - hitboxSize * 0.5f;

        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = position,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = hitboxSize,
            TexturePath = FramePath(0),
            FlipHorizontal = false,
            GrazePoints = DefaultGrazePoints,
            Indestructible = true,
            Damage = damage,
            NibbitScratchRuntime = new DanmakuNibbitScratchRuntime
            {
                LifeSeconds = lifeSeconds,
                FadeOutSeconds = FadeOutSeconds,
                HitboxSize = hitboxSize,
                Vertical = vertical,
            },
        };
    }

    internal static string FramePath(int index) =>
        DanmakuBulletAssets.NibbitStrikeVertical(index);

    internal static Texture2D? GetFrameTexture(bool vertical, int index)
    {
        var frames = vertical ? VerticalFrames() : HorizontalFrames();
        if (frames.Length == 0)
            return null;

        return frames[Math.Clamp(index, 0, frames.Length - 1)];
    }

    internal static int GetFrameIndex(DanmakuBullet bullet)
    {
        var runtime = bullet.NibbitScratchRuntime;
        if (runtime == null || runtime.LifeSeconds <= 0.0001f)
            return 0;

        var t = Math.Clamp(runtime.Elapsed / runtime.LifeSeconds, 0f, 0.9999f);
        return Math.Clamp((int)(t * FrameCount), 0, FrameCount - 1);
    }

    private static Texture2D[] HorizontalFrames() =>
        _horizontalFrames ??= LoadHorizontalFrames();

    private static Texture2D[] VerticalFrames() =>
        _verticalFrames ??= LoadVerticalFrames();

    private static Texture2D[] LoadVerticalFrames()
    {
        var frames = new List<Texture2D>(FrameCount);
        for (var i = 0; i < FrameCount; i++)
        {
            var path = FramePath(i);
            if (!ResourceLoader.Exists(path))
                continue;

            var texture = GD.Load<Texture2D>(path);
            if (texture != null)
                frames.Add(texture);
        }

        return frames.ToArray();
    }

    private static Texture2D[] LoadHorizontalFrames()
    {
        var vertical = VerticalFrames();
        if (vertical.Length == 0)
            return [];

        var frames = new Texture2D[vertical.Length];
        for (var i = 0; i < vertical.Length; i++)
            frames[i] = RotateClockwise(vertical[i]) ?? vertical[i];

        return frames;
    }

    private static Texture2D? RotateClockwise(Texture2D source)
    {
        var image = source.GetImage();
        if (image == null)
            return null;

        image = (Image)image.Duplicate();
        if (image.IsCompressed())
            image.Decompress();

        image.Rotate90(ClockDirection.Clockwise);
        return ImageTexture.CreateFromImage(image);
    }

    internal static Rect2 GetLaneRect(Rect2 playableBounds, int laneIndex)
    {
        var clamped = Math.Clamp(laneIndex, 0, BandCount - 1);
        var rowH = playableBounds.Size.Y / BandCount;
        return new Rect2(
            playableBounds.Position.X,
            playableBounds.Position.Y + clamped * rowH,
            playableBounds.Size.X,
            rowH);
    }

    internal static Rect2 GetColumnRect(Rect2 playableBounds, int columnIndex)
    {
        var clamped = Math.Clamp(columnIndex, 0, BandCount - 1);
        var colW = playableBounds.Size.X / BandCount;
        return new Rect2(
            playableBounds.Position.X + clamped * colW,
            playableBounds.Position.Y,
            colW,
            playableBounds.Size.Y);
    }

    internal static float GetLaneCenterY(Rect2 playableBounds, int laneIndex) =>
        GetLaneRect(playableBounds, laneIndex).GetCenter().Y;

    internal static float GetColumnCenterX(Rect2 playableBounds, int columnIndex) =>
        GetColumnRect(playableBounds, columnIndex).GetCenter().X;

    internal static int GetLaneIndexForY(Rect2 playableBounds, float fieldY)
    {
        var localY = fieldY - playableBounds.Position.Y;
        var rowH = playableBounds.Size.Y / BandCount;
        if (rowH <= 0.0001f)
            return 1;

        return Math.Clamp((int)(localY / rowH), 0, BandCount - 1);
    }

    internal static int GetColumnIndexForX(Rect2 playableBounds, float fieldX)
    {
        var localX = fieldX - playableBounds.Position.X;
        var colW = playableBounds.Size.X / BandCount;
        if (colW <= 0.0001f)
            return 1;

        return Math.Clamp((int)(localX / colW), 0, BandCount - 1);
    }

    internal static bool TickLifetime(DanmakuBullet bullet, float delta)
    {
        var runtime = bullet.NibbitScratchRuntime;
        if (runtime == null)
            return false;

        runtime.Elapsed += delta;
        return runtime.Elapsed >= runtime.LifeSeconds;
    }

    internal static float GetAlpha(DanmakuBullet bullet)
    {
        var runtime = bullet.NibbitScratchRuntime;
        if (runtime == null)
            return 1f;

        var fadeStart = runtime.LifeSeconds - runtime.FadeOutSeconds;
        if (runtime.Elapsed < fadeStart || runtime.FadeOutSeconds <= 0f)
            return 1f;

        return 1f - Math.Clamp((runtime.Elapsed - fadeStart) / runtime.FadeOutSeconds, 0f, 1f);
    }

    /// <summary>贴图按原生尺寸居中叠在碰撞盒上，不拉伸；按存活进度切帧。</summary>
    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        var hitboxSize = data.NibbitScratchRuntime?.HitboxSize ?? data.HitboxSize;
        var visualSize = data.VisualSize;
        var centered = data.Position + (hitboxSize - visualSize) * 0.5f;

        node.Position = centered;
        node.Size = visualSize;
        node.CustomMinimumSize = visualSize;
        node.Modulate = Colors.White with { A = GetAlpha(data) };

        if (node.GetChildCount() > 0 && node.GetChild(0) is TextureRect sprite)
        {
            var vertical = data.NibbitScratchRuntime?.Vertical ?? false;
            var frame = GetFrameTexture(vertical, GetFrameIndex(data));
            if (frame != null)
                sprite.Texture = frame;

            sprite.Position = Vector2.Zero;
            sprite.Size = visualSize;
            sprite.CustomMinimumSize = visualSize;
            sprite.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
            sprite.StretchMode = TextureRect.StretchModeEnum.Keep;
        }
    }
}

internal sealed class DanmakuNibbitScratchRuntime
{
    internal float LifeSeconds { get; init; } = DanmakuNibbitScratchBullet.DefaultLifeSeconds;

    internal float FadeOutSeconds { get; init; } = DanmakuNibbitScratchBullet.FadeOutSeconds;

    /// <summary>碰撞尺寸（约贴图 90%；与 <see cref="DanmakuBullet.Position"/> 组成 hitbox）。</summary>
    internal Vector2 HitboxSize { get; init; }

    internal bool Vertical { get; init; }

    internal float Elapsed { get; set; }
}

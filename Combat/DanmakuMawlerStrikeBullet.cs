using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace BBT_STR.Combat;

/// <summary>
/// 蛮兽撕扯：<c>strike_0–5</c> 从上扫到下，铺满一列扁框。不可消弹。
/// 判定在渐隐开始时结束，便于跟在刚打完的一列后面躲下一爪。
/// </summary>
internal static class DanmakuMawlerStrikeBullet
{
    internal const string TypeId = "mawler_strike";

    internal const int FrameCount = DanmakuBulletAssets.MawlerStrikeFrameCount;

    internal const float DefaultGrazePoints = 2f;

    /// <summary>有伤判定时长。必须短于相邻列出爪间隔，否则跟进躲避会夹死。</summary>
    internal const float DefaultHitSeconds = 0.28f;

    internal const float FadeOutSeconds = 0.1f;

    internal const float DefaultLifeSeconds = DefaultHitSeconds + FadeOutSeconds;

    internal const string VisualChildName = "Sprite";

    private static readonly Vector2 FallbackVisualSize = new(
        DanmakuMawlerCorridor.StrikeNativeWidth,
        DanmakuMawlerCorridor.StrikeNativeHeight);

    private static Texture2D[]? _frames;

    internal static DanmakuBullet Create(Rect2 column, int damage, bool flipHorizontal = false)
    {
        var visualSize = TryGetTextureSize(FramePath(0)) ?? FallbackVisualSize;
        var hitboxSize = new Vector2(
            Mathf.Min(column.Size.X, visualSize.X),
            column.Size.Y);
        var position = column.GetCenter() - hitboxSize * 0.5f;

        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = position,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = hitboxSize,
            TexturePath = FramePath(0),
            FlipHorizontal = flipHorizontal,
            GrazePoints = DefaultGrazePoints,
            Indestructible = true,
            Damage = damage,
            MawlerStrikeRuntime = new DanmakuMawlerStrikeRuntime
            {
                HitSeconds = DefaultHitSeconds,
                LifeSeconds = DefaultLifeSeconds,
                FadeOutSeconds = FadeOutSeconds,
                Column = column,
            },
        };
    }

    internal static string FramePath(int index) =>
        DanmakuBulletAssets.MawlerStrike(index);

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var visualSize = data.VisualSize;
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = visualSize,
            Size = visualSize,
            Position = data.Position,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };

        if (ResourceLoader.Exists(data.TexturePath))
        {
            var texture = GD.Load<Texture2D>(data.TexturePath);
            node.AddChildSafely(new TextureRect
            {
                Name = VisualChildName,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep,
                FlipH = data.FlipHorizontal,
                CustomMinimumSize = visualSize,
                Size = visualSize,
            });
        }

        SyncVisual(node, data);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        var column = data.MawlerStrikeRuntime?.Column ?? new Rect2(data.Position, data.HitboxSize);
        var visualSize = data.VisualSize;
        node.Position = column.GetCenter() - visualSize * 0.5f;
        node.Size = visualSize;
        node.CustomMinimumSize = visualSize;
        node.Modulate = Colors.White with { A = GetAlpha(data) };

        if (node.GetChildCount() == 0 || node.GetChild(0) is not TextureRect sprite)
            return;

        var frame = GetFrameTexture(GetFrameIndex(data));
        if (frame != null)
            sprite.Texture = frame;

        sprite.FlipH = data.FlipHorizontal;
        sprite.Position = Vector2.Zero;
        sprite.Size = visualSize;
        sprite.CustomMinimumSize = visualSize;
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet) =>
        IsHitActive(bullet)
            ? new Rect2(bullet.Position, bullet.HitboxSize)
            : new Rect2(new Vector2(-100000f, -100000f), Vector2.Zero);

    internal static bool IsHitActive(DanmakuBullet bullet)
    {
        var runtime = bullet.MawlerStrikeRuntime;
        if (runtime == null)
            return true;

        return runtime.Elapsed < runtime.HitSeconds;
    }

    internal static bool TickLifetime(DanmakuBullet bullet, float delta)
    {
        var runtime = bullet.MawlerStrikeRuntime;
        if (runtime == null)
            return false;

        runtime.Elapsed += delta;
        return runtime.Elapsed >= runtime.LifeSeconds;
    }

    internal static int GetFrameIndex(DanmakuBullet bullet)
    {
        var runtime = bullet.MawlerStrikeRuntime;
        if (runtime == null || runtime.LifeSeconds <= 0.0001f)
            return 0;

        var t = Math.Clamp(runtime.Elapsed / runtime.LifeSeconds, 0f, 0.9999f);
        return Math.Clamp((int)(t * FrameCount), 0, FrameCount - 1);
    }

    private static float GetAlpha(DanmakuBullet bullet)
    {
        var runtime = bullet.MawlerStrikeRuntime;
        if (runtime == null)
            return 1f;

        var fadeStart = runtime.LifeSeconds - runtime.FadeOutSeconds;
        if (runtime.Elapsed < fadeStart || runtime.FadeOutSeconds <= 0f)
            return 1f;

        return 1f - Math.Clamp((runtime.Elapsed - fadeStart) / runtime.FadeOutSeconds, 0f, 1f);
    }

    private static Texture2D? GetFrameTexture(int index)
    {
        var frames = Frames();
        if (frames.Length == 0)
            return null;

        return frames[Math.Clamp(index, 0, frames.Length - 1)];
    }

    private static Texture2D[] Frames() =>
        _frames ??= LoadFrames();

    private static Texture2D[] LoadFrames()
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

    private static Vector2? TryGetTextureSize(string texturePath)
    {
        if (!ResourceLoader.Exists(texturePath))
            return null;

        var texture = GD.Load<Texture2D>(texturePath);
        return texture?.GetSize();
    }
}

internal sealed class DanmakuMawlerStrikeRuntime
{
    internal float HitSeconds { get; init; } = DanmakuMawlerStrikeBullet.DefaultHitSeconds;

    internal float LifeSeconds { get; init; } = DanmakuMawlerStrikeBullet.DefaultLifeSeconds;

    internal float FadeOutSeconds { get; init; } = DanmakuMawlerStrikeBullet.FadeOutSeconds;

    internal Rect2 Column { get; init; }

    internal float Elapsed { get; set; }
}

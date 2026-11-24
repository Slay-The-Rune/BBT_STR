using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace BBT_STR.Combat;

/// <summary>
/// 放狗的红爪。一只爪从头到尾是同一颗弹：浮现 → 跟随（压暗的 <c>strike_3</c>）→ 锁定前摇 → 斩下（<c>strike_0–5</c>）→ 淡出。
/// 跟随总时长（含浮现）是 A，见 <see cref="FollowLockSeconds"/>。只有斩下的前段有伤害判定。
/// </summary>
internal static class DanmakuRubyRaiderHoundBullet
{
    internal const string TypeId = "ruby_raider_hound";

    /// <summary>文档里的 A。d=0 跟这么久再锁死；d≥1 用 A−0.1 秒。</summary>
    internal const float FollowLockSeconds = 0.55f;

    /// <summary>场上没有其他怪物在行动时，按意图连斩这么多次。</summary>
    internal const int SoloStrikes = 8;

    private const float AppearSeconds = 0.12f;

    /// <summary>锁死后、斩下前的前摇。爪收紧、变亮，给玩家看清落点。</summary>
    private const float LockSeconds = 0.14f;

    private const float SlashSeconds = 0.24f;

    private const float HitSeconds = 0.15f;

    private const float FadeSeconds = 0.16f;

    /// <summary>跟随的指数平滑速率。直接贴灵魂会跟着每帧抖，平滑后像被拖着走。</summary>
    private const float FollowRate = 16f;

    private const int FollowFrame = 3;

    private const float FollowBrightness = 0.42f;

    private const float FlashSeconds = 0.06f;

    private const float FlashBrightness = 1.9f;

    private const float ClawHeightFraction = 0.2f;

    private const string VisualChildName = "Sprite";

    private static Texture2D[]? _frames;

    internal static DanmakuBullet Create(Rect2 bounds, Vector2 soulCenter, float followSeconds, int damage)
    {
        var visual = VisualSize(bounds);
        var center = ClampCenter(soulCenter, visual, bounds);
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - visual * 0.5f,
            Velocity = Vector2.Zero,
            VisualSize = visual,
            HitboxSize = visual,
            TexturePath = DanmakuMawlerStrikeBullet.FramePath(FollowFrame),
            GrazePoints = DanmakuMawlerStrikeBullet.DefaultGrazePoints,
            Indestructible = true,
            Damage = Math.Max(1, damage),
            HoundRuntime = new DanmakuRubyRaiderHoundRuntime
            {
                Bounds = bounds,
                Center = center,
                FollowSeconds = Mathf.Max(AppearSeconds, followSeconds),
            },
        };
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var runtime = bullet.HoundRuntime;
        if (runtime is not { Phase: HoundPhase.Slash } || runtime.Elapsed >= HitSeconds)
            return new Rect2(new Vector2(-100000f, -100000f), Vector2.Zero);

        var shrink = bullet.VisualSize * 0.14f;
        return new Rect2(bullet.Position + shrink, bullet.VisualSize - shrink * 2f);
    }

    /// <returns>淡完，该从弹场移除。</returns>
    internal static bool Tick(DanmakuBullet bullet, float delta, Vector2? soulCenter)
    {
        var runtime = bullet.HoundRuntime;
        if (runtime == null)
            return true;

        runtime.Elapsed += delta;
        switch (runtime.Phase)
        {
            case HoundPhase.Follow:
                if (soulCenter is Vector2 target)
                {
                    var goal = ClampCenter(target, bullet.VisualSize, runtime.Bounds);
                    runtime.Center = runtime.Center.Lerp(goal, 1f - Mathf.Exp(-FollowRate * delta));
                }

                if (runtime.Elapsed >= runtime.FollowSeconds)
                    Enter(runtime, HoundPhase.Lock);
                break;

            case HoundPhase.Lock:
                if (runtime.Elapsed >= LockSeconds)
                {
                    Enter(runtime, HoundPhase.Slash);
                    runtime.Slashed = true;
                    NGame.Instance?.ScreenShake(ShakeStrength.Weak, ShakeDuration.Short, 90f);
                }

                break;

            case HoundPhase.Slash:
                if (runtime.Elapsed >= SlashSeconds)
                    Enter(runtime, HoundPhase.Fade);
                break;

            case HoundPhase.Fade:
                if (runtime.Elapsed >= FadeSeconds)
                    return true;
                break;
        }

        bullet.Position = runtime.Center - bullet.VisualSize * 0.5f;
        return false;
    }

    private static void Enter(DanmakuRubyRaiderHoundRuntime runtime, HoundPhase phase)
    {
        runtime.Phase = phase;
        runtime.Elapsed = 0f;
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var visualSize = data.VisualSize;
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = visualSize,
            Size = visualSize,
            PivotOffset = visualSize * 0.5f,
            Position = data.Position,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };

        var texture = Frame(FollowFrame);
        if (texture != null)
        {
            node.AddChildSafely(new TextureRect
            {
                Name = VisualChildName,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Texture = texture,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                CustomMinimumSize = visualSize,
                Size = visualSize,
            });
        }

        SyncVisual(node, data);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        var runtime = data.HoundRuntime;
        if (runtime == null)
            return;

        node.Position = data.Position;
        node.Size = data.VisualSize;
        node.PivotOffset = data.VisualSize * 0.5f;
        var (frame, scale, tint) = Look(runtime);
        node.Scale = scale;
        node.Modulate = tint;

        if (node.GetChildCount() == 0 || node.GetChild(0) is not TextureRect sprite)
            return;

        var texture = Frame(frame);
        if (texture != null && sprite.Texture != texture)
            sprite.Texture = texture;
    }

    private static (int Frame, Vector2 Scale, Color Tint) Look(DanmakuRubyRaiderHoundRuntime runtime)
    {
        var t = runtime.Elapsed;
        switch (runtime.Phase)
        {
            case HoundPhase.Follow:
            {
                var appear = Mathf.Clamp(t / AppearSeconds, 0f, 1f);
                var ease = 1f - (1f - appear) * (1f - appear);
                var dim = Gray(FollowBrightness, ease);
                return (FollowFrame, Vector2.One * Mathf.Lerp(1.3f, 1f, ease), dim);
            }

            case HoundPhase.Lock:
            {
                var k = Mathf.Clamp(t / LockSeconds, 0f, 1f);
                var squeeze = new Vector2(Mathf.Lerp(1f, 1.1f, k), Mathf.Lerp(1f, 0.86f, k));
                return (FollowFrame, squeeze, Gray(Mathf.Lerp(FollowBrightness, 1f, k * k), 1f));
            }

            case HoundPhase.Slash:
            {
                var k = Mathf.Clamp(t / SlashSeconds, 0f, 0.9999f);
                var frame = Math.Min((int)(k * DanmakuMawlerStrikeBullet.FrameCount), DanmakuMawlerStrikeBullet.FrameCount - 1);
                var pop = 1f - Mathf.Clamp(t / (SlashSeconds * 0.6f), 0f, 1f);
                var scale = new Vector2(1f + 0.08f * pop, 1f + 0.22f * pop * pop);
                var flash = Mathf.Clamp(1f - t / FlashSeconds, 0f, 1f);
                return (frame, scale, Gray(Mathf.Lerp(1f, FlashBrightness, flash), 1f));
            }

            default:
            {
                var k = Mathf.Clamp(t / FadeSeconds, 0f, 1f);
                return (
                    DanmakuMawlerStrikeBullet.FrameCount - 1,
                    Vector2.One * (1f + 0.06f * k),
                    Gray(1f, 1f - k * k));
            }
        }
    }

    private static Color Gray(float brightness, float alpha) =>
        new(brightness, brightness, brightness, alpha);

    private static Vector2 VisualSize(Rect2 bounds)
    {
        var native = Frame(0)?.GetSize() ?? new Vector2(
            DanmakuMawlerCorridor.StrikeNativeWidth,
            DanmakuMawlerCorridor.StrikeNativeHeight);
        if (native.Y <= 0.01f)
            return native;

        var height = Math.Max(native.Y, bounds.Size.Y * ClawHeightFraction);
        return native * (height / native.Y);
    }

    private static Vector2 ClampCenter(Vector2 center, Vector2 visual, Rect2 bounds)
    {
        var half = visual * 0.5f;
        return new Vector2(
            Mathf.Clamp(center.X, bounds.Position.X + half.X, bounds.End.X - half.X),
            Mathf.Clamp(center.Y, bounds.Position.Y + half.Y, bounds.End.Y - half.Y));
    }

    private static Texture2D? Frame(int index)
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
        var frames = new List<Texture2D>(DanmakuMawlerStrikeBullet.FrameCount);
        for (var i = 0; i < DanmakuMawlerStrikeBullet.FrameCount; i++)
        {
            var path = DanmakuMawlerStrikeBullet.FramePath(i);
            if (!ResourceLoader.Exists(path))
                continue;

            var texture = GD.Load<Texture2D>(path);
            if (texture != null)
                frames.Add(texture);
        }

        return frames.ToArray();
    }
}

internal enum HoundPhase
{
    Follow,
    Lock,
    Slash,
    Fade,
}

internal sealed class DanmakuRubyRaiderHoundRuntime
{
    internal Rect2 Bounds { get; init; }

    internal float FollowSeconds { get; init; }

    internal Vector2 Center { get; set; }

    internal HoundPhase Phase { get; set; }

    internal float Elapsed { get; set; }

    /// <summary>已经斩下。图案用它对齐猪的拱击和音效。</summary>
    internal bool Slashed { get; set; }
}

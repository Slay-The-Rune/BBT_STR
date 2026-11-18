using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models.Powers;

namespace BBT_STR.Combat;

internal enum DanmakuFlyconidSporeKind
{
    White,
    Vulnerable,
    Frail,
}

/// <summary>
/// 飞蝇菌子孢子：原版 <c>spore_particle</c> 染色；可消弹；擦弹 1。
/// 白弹造成招式伤害；红/蓝弹 0 伤，命中分别 +1 易伤 / +1 脆弱。
/// </summary>
internal static class DanmakuFlyconidSporeBullet
{
    internal const string TypeId = "flyconid_spore";

    internal const float GrazePoints = 1f;

    internal const float FadeOutSeconds = 10f / 30f;

    internal const float HitboxScale = 0.62f;

    internal static readonly Vector2 VisualSize = new(40f, 40f);

    internal static readonly Rect2 AtlasRegion = new(0f, 12f, 69f, 56f);

    private static readonly Color VulnerableTint = new(0.95f, 0.32f, 0.32f);

    private static readonly Color FrailTint = new(0.42f, 0.78f, 1f);

    internal static bool IsSuppressingVanillaSpores { get; set; }

    internal static Color TintFor(DanmakuFlyconidSporeKind kind) =>
        kind switch
        {
            DanmakuFlyconidSporeKind.Vulnerable => VulnerableTint,
            DanmakuFlyconidSporeKind.Frail => FrailTint,
            _ => Colors.White,
        };

    internal static DanmakuBullet Create(
        Vector2 center,
        float speedPxPerSec,
        DanmakuFlyconidSporeKind kind,
        int damage,
        float sineAmplitudePx = 0f,
        float sineOmega = 0f,
        float sinePhase = 0f,
        float driftYPxPerSec = 0f)
    {
        var visualSize = VisualSize;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = center - visualSize * 0.5f,
            Velocity = new Vector2(-speedPxPerSec, 0f),
            VisualSize = visualSize,
            HitboxSize = visualSize * HitboxScale,
            TexturePath = DanmakuBulletAssets.FlyconidSpore,
            GrazePoints = GrazePoints,
            Indestructible = false,
            Damage = kind == DanmakuFlyconidSporeKind.White ? damage : 0,
            OutOfBoundsFadeSeconds = FadeOutSeconds,
            FlyconidSporeRuntime = new DanmakuFlyconidSporeRuntime
            {
                Kind = kind,
                Tint = TintFor(kind),
                BaseY = center.Y,
                SpeedX = -speedPxPerSec,
                SineAmplitude = sineAmplitudePx,
                SineOmega = sineOmega,
                SinePhase = sinePhase,
                DriftY = driftYPxPerSec,
            },
        };
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.FlyconidSporeRuntime;
        if (rt == null)
        {
            bullet.Position += bullet.Velocity * delta;
            return;
        }

        rt.Elapsed += delta;
        var x = bullet.Position.X + rt.SpeedX * delta;
        var centerY = rt.BaseY + rt.DriftY * rt.Elapsed;
        if (rt.SineAmplitude > 0.01f)
            centerY += rt.SineAmplitude * Mathf.Sin(rt.SinePhase + rt.Elapsed * rt.SineOmega);
        bullet.Position = new Vector2(x, centerY - bullet.VisualSize.Y * 0.5f);
        bullet.RotationRadians += Mathf.DegToRad(120f) * delta;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        var alpha = DanmakuBulletOutOfBoundsLifetime.GetAlpha(data);
        var tint = data.FlyconidSporeRuntime?.Tint ?? Colors.White;
        node.PivotOffset = data.VisualSize * 0.5f;
        node.Rotation = data.RotationRadians;
        node.Position = data.Position;
        node.Modulate = tint with { A = tint.A * alpha };
    }

    internal static bool TickLifetime(DanmakuBullet bullet, Rect2 playableBounds, float delta) =>
        DanmakuBulletOutOfBoundsLifetime.Tick(bullet, playableBounds, delta);

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static Texture2D? CreateAtlasTexture()
    {
        if (!ResourceLoader.Exists(DanmakuBulletAssets.FlyconidSpore))
            return null;

        var source = GD.Load<Texture2D>(DanmakuBulletAssets.FlyconidSpore);
        if (source == null)
            return null;

        return new AtlasTexture
        {
            Atlas = source,
            Region = AtlasRegion,
            FilterClip = true,
        };
    }

    internal static void OnHitPlayer(DanmakuBullet bullet, Creature target) =>
        TaskHelper.RunSafely(ApplySporeAsync(bullet.FlyconidSporeRuntime?.Kind, target, bullet.DamageSource?.Creature));

    internal static Task ApplySporeAsync(DanmakuFlyconidSporeKind? kind, Creature target, Creature? source)
    {
        if (target.IsDead || source == null
            || kind is not (DanmakuFlyconidSporeKind.Vulnerable or DanmakuFlyconidSporeKind.Frail))
            return Task.CompletedTask;

        return kind == DanmakuFlyconidSporeKind.Vulnerable
            ? PowerCmd.Apply<VulnerablePower>(new ThrowingPlayerChoiceContext(), target, 1m, source, null)
            : PowerCmd.Apply<FrailPower>(new ThrowingPlayerChoiceContext(), target, 1m, source, null);
    }
}

internal sealed class DanmakuFlyconidSporeRuntime
{
    internal DanmakuFlyconidSporeKind Kind { get; init; }

    internal Color Tint { get; init; }

    internal float BaseY { get; init; }

    internal float SpeedX { get; init; }

    internal float SineAmplitude { get; init; }

    internal float SineOmega { get; init; }

    internal float SinePhase { get; init; }

    internal float DriftY { get; init; }

    internal float Elapsed { get; set; }
}

using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;

namespace BBT_STR.Combat;

/// <summary>
/// 感染蛆虫：无伤害、可消弹、可擦弹；命中将 1 张感染加入弃牌堆。
/// </summary>
internal static class DanmakuMaggotBullet
{
    internal const string TypeId = "phrog_maggot";

    internal const float GrazePoints = 3f;

    internal const float GravityFieldPxPerSecSq = 260f;

    internal const float MinSpinDegPerSec = 80f;

    internal const float MaxSpinDegPerSec = 220f;

    /// <summary>完全离开可玩区后的渐隐时长（与刀扇 / 酸液一致，约 10 帧）。</summary>
    internal const float FadeOutSeconds = 10f / 30f;

    internal static string TexturePath(int variant) =>
        variant == 0 ? DanmakuBulletAssets.PhrogMaggot0 : DanmakuBulletAssets.PhrogMaggot1;

    internal static DanmakuBullet Create(Vector2 position, int variant, Vector2 visualSize)
    {
        var spinSign = Random.Shared.Next(2) == 0 ? -1f : 1f;
        var spinDeg = MinSpinDegPerSec
            + (float)Random.Shared.NextDouble() * (MaxSpinDegPerSec - MinSpinDegPerSec);
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = position,
            Velocity = Vector2.Zero,
            VisualSize = visualSize,
            HitboxSize = visualSize,
            TexturePath = TexturePath(variant),
            GrazePoints = GrazePoints,
            Indestructible = false,
            Damage = 0,
            OutOfBoundsFadeSeconds = FadeOutSeconds,
            RotationRadians = (float)Random.Shared.NextDouble() * Mathf.Tau,
            MaggotRuntime = new DanmakuMaggotRuntime
            {
                Velocity = Vector2.Zero,
                AngularVelocityRadians = Mathf.DegToRad(spinDeg) * spinSign,
            },
        };
    }

    internal static void TickMotion(DanmakuBullet bullet, float delta)
    {
        var rt = bullet.MaggotRuntime;
        if (rt == null)
            return;

        rt.Velocity += new Vector2(0f, GravityFieldPxPerSecSq * delta);
        bullet.Position += rt.Velocity * delta;
        bullet.RotationRadians += rt.AngularVelocityRadians * delta;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        var alpha = DanmakuBulletOutOfBoundsLifetime.GetAlpha(data);
        node.PivotOffset = data.VisualSize * 0.5f;
        node.Rotation = data.RotationRadians;
        node.Position = data.Position;
        node.Modulate = Colors.White with { A = alpha };
    }

    internal static bool TickLifetime(DanmakuBullet bullet, Rect2 playableBounds, float delta) =>
        DanmakuBulletOutOfBoundsLifetime.Tick(bullet, playableBounds, delta);

    internal static Vector2 ResolveVisualSize(int variant)
    {
        var path = TexturePath(variant);
        if (!ResourceLoader.Exists(path))
            return new Vector2(28f, 26f);

        var texture = GD.Load<Texture2D>(path);
        return texture?.GetSize() ?? new Vector2(28f, 26f);
    }

    internal static void SpawnFallingFromTop(
        DanmakuBulletField field,
        Rect2 bounds,
        MonsterModel enemy,
        int variant,
        Random rng,
        uint ordinal)
    {
        var size = ResolveVisualSize(variant);
        var inset = DanmakuPhrogInfectionHost.RingThicknessFieldPx + 4f;
        var minX = bounds.Position.X + inset;
        var maxX = bounds.End.X - inset - size.X;
        if (maxX < minX)
        {
            minX = bounds.Position.X;
            maxX = bounds.End.X - size.X;
        }

        var x = minX + (float)rng.NextDouble() * Mathf.Max(1f, maxX - minX);
        var pos = new Vector2(x, bounds.Position.Y - size.Y);
        field.SpawnAt(Create(pos, variant, size), enemy, "phrog.falling.maggot", ordinal);
    }

    internal static Task ApplyInfectionAsync(Creature target) => target.IsDead
        ? Task.CompletedTask
        : CardPileCmd.AddToCombatAndPreview<Infection>(target, PileType.Discard, 1, null);
}

internal sealed class DanmakuMaggotRuntime
{
    internal Vector2 Velocity { get; set; }

    internal float AngularVelocityRadians { get; init; }
}

using System;
using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;

namespace BBT_STR.Combat;

/// <summary>
/// Ceremonial beast id=62 d=0 Flappy pillars.
/// DISPLAY reuse of ceremonial_beast_death_particle (cyan additive), stretched tall.
/// Motion rides <see cref="DanmakuOrangeSoulGameplay.FakeCamXDr"/>. No self-scroll on top.
/// Does NOT use DeathStarBullet gravity seek.
/// </summary>
internal enum DanmakuCeremonialBeastPillarMotion
{
    /// <summary>Both halves stay on this column's own gap. The hole does not move.</summary>
    Static = 0,

    /// <summary>Upper edge starts higher and descends onto this column's gap. The hole stays open.</summary>
    TopDescend = 1,

    /// <summary>Lower edge starts lower and rises onto this column's gap. The hole stays open.</summary>
    BottomAscend = 2,
}

/// <summary>Shared seal state for one upper+lower column pair.</summary>
internal sealed class DanmakuCeremonialBeastPillarColumn
{
    internal required DanmakuCeremonialBeastPillarMotion Motion { get; init; }

    /// <summary>Column center X in bullet coords when <see cref="EntryCamXDr"/> was sampled.</summary>
    internal float AnchorXAtEntry { get; init; }

    internal float EntryCamXDr { get; init; }

    /// <summary>Gap center Y at birth, before the moving edge slides.</summary>
    internal float OpenCenterY { get; init; }

    /// <summary>Gap center Y the soul has to thread. The slide ends here and does not seal shut.</summary>
    internal float FinalCenterY { get; init; }

    /// <summary>Current gap center Y. Layout reads this every frame.</summary>
    internal float CenterY { get; set; }

    /// <summary>Half-gap from <see cref="CenterY"/> to each inner edge at birth (screen px).</summary>
    internal float GapHalfOpen { get; init; }

    /// <summary>Half-gap after the edge slide. The hole stays this tall.</summary>
    internal float FinalGapHalf { get; init; }

    internal float GapHalfCurrent { get; set; }

    internal bool Telegraphing { get; set; }

    internal float TelegraphFramesLeft { get; set; }

    internal bool Sealed { get; set; }

    /// <summary>When column center X crosses this (vs soul), start seal telegraph.</summary>
    internal float SealTriggerSoulOffsetX { get; init; }

    internal bool SealArmed { get; set; }

    /// <summary>True once column center has scrolled past the soul (FakeCam scroll).</summary>
    internal bool Passed { get; set; }
}

internal sealed class DanmakuCeremonialBeastPillarRuntime
{
    internal required DanmakuCeremonialBeastPillarColumn Column { get; init; }

    internal bool IsUpper { get; init; }

    internal float DisplayWidth { get; init; }

    internal float FlashT { get; set; }
}

internal static class DanmakuCeremonialBeastPillarBullet
{
    internal const string TypeId = "ceremonial_beast_pillar";

    internal const float GrazePoints = 1f;

    internal const float HitboxScale = 0.75f;

    /// <summary>Display width (screen px). Source art is square; stretch height separately.</summary>
    internal const float DisplayWidthPx = 52f;

    internal static readonly Color CyanTint = new(0.45f, 0.908f, 1f);

    internal static readonly Color GlowTint = new(0.45f, 0.908f, 1f, 0.42f);

    internal static readonly Color WhiteFlash = new(1f, 1f, 1f, 1f);

    internal const string TexturePath =
        "res://images/vfx/monsters/ceremonial_beast/ceremonial_beast_death_particle.png";

    private static CanvasItemMaterial? _additive;

    private static CanvasItemMaterial AdditiveMaterial()
    {
        _additive ??= new CanvasItemMaterial
        {
            BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
            LightMode = CanvasItemMaterial.LightModeEnum.Unshaded,
        };
        return _additive;
    }

    internal static DanmakuBullet Create(
        DanmakuCeremonialBeastPillarColumn column,
        bool isUpper,
        float boundsTop,
        float boundsBottom,
        int damage,
        MonsterModel? damageSource)
    {
        var gap = column.GapHalfCurrent;
        var (pos, size) = Layout(column, isUpper, boundsTop, boundsBottom, gap, DisplayWidthPx);
        var hit = size * HitboxScale;
        return new DanmakuBullet
        {
            TypeId = TypeId,
            Position = pos,
            Velocity = Vector2.Zero,
            VisualSize = size,
            HitboxSize = hit,
            TexturePath = TexturePath,
            GrazePoints = GrazePoints,
            Indestructible = true,
            Damage = damage,
            DamageSource = damageSource,
            OutOfBoundsFadeSeconds = null,
            PillarRuntime = new DanmakuCeremonialBeastPillarRuntime
            {
                Column = column,
                IsUpper = isUpper,
                DisplayWidth = DisplayWidthPx,
            },
        };
    }

    internal static void TickMotion(DanmakuBullet data, Rect2 bounds)
    {
        var rt = data.PillarRuntime;
        if (rt == null)
            return;

        var col = rt.Column;
        var cam = DanmakuOrangeSoulGameplay.FakeCamXDr;
        var scale = DanmakuOrangeSoulAssets.PixelScale;
        // cam decreases, world scrolls left; same sign as gray rods (no double-apply).
        var x = col.AnchorXAtEntry + (cam - col.EntryCamXDr) * scale;
        var (pos, size) = Layout(
            col,
            rt.IsUpper,
            bounds.Position.Y,
            bounds.End.Y,
            col.GapHalfCurrent,
            rt.DisplayWidth);
        data.Position = new Vector2(x - size.X * 0.5f, pos.Y);
        data.VisualSize = size;
        data.HitboxSize = size * HitboxScale;

        // Seal telegraph: flash the moving half (both if static-seal path unused).
        var flashThis = col.Telegraphing && (
            col.Motion == DanmakuCeremonialBeastPillarMotion.TopDescend && rt.IsUpper
            || col.Motion == DanmakuCeremonialBeastPillarMotion.BottomAscend && !rt.IsUpper
            || col.Motion == DanmakuCeremonialBeastPillarMotion.Static);
        if (flashThis)
            rt.FlashT = 1f;
        else
            rt.FlashT = Mathf.Max(0f, rt.FlashT - 0.2f);
    }

    internal static bool TickLifetime(DanmakuBullet data, Rect2 bounds)
    {
        // Despawn once the column has scrolled fully past the left margin.
        var right = data.Position.X + data.VisualSize.X;
        return right < bounds.Position.X - 80f;
    }

    internal static Rect2 GetHitbox(DanmakuBullet bullet)
    {
        var visualCenter = bullet.Position + bullet.VisualSize * 0.5f;
        return new Rect2(visualCenter - bullet.HitboxSize * 0.5f, bullet.HitboxSize);
    }

    internal static Control CreateVisual(DanmakuBullet data)
    {
        var node = new Control
        {
            Name = $"Bullet_{data.TypeId}",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = data.VisualSize,
            Size = data.VisualSize,
            PivotOffset = data.VisualSize * 0.5f,
            Position = data.Position,
            Material = AdditiveMaterial(),
        };

        if (ResourceLoader.Exists(TexturePath))
        {
            var texture = GD.Load<Texture2D>(TexturePath);
            if (texture != null)
            {
                var glowSize = new Vector2(data.VisualSize.X * 1.35f, data.VisualSize.Y * 1.08f);
                node.AddChildSafely(new TextureRect
                {
                    Name = "Glow",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = texture,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    Size = glowSize,
                    Position = (data.VisualSize - glowSize) * 0.5f,
                    Modulate = GlowTint,
                    Material = AdditiveMaterial(),
                });
                node.AddChildSafely(new TextureRect
                {
                    Name = "Sprite",
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Texture = texture,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.Scale,
                    Size = data.VisualSize,
                    PivotOffset = data.VisualSize * 0.5f,
                    Modulate = CyanTint,
                    Material = AdditiveMaterial(),
                });
            }
        }

        SyncVisual(node, data);
        return node;
    }

    internal static void SyncVisual(Control node, DanmakuBullet data)
    {
        node.Position = data.Position;
        node.Size = data.VisualSize;
        node.CustomMinimumSize = data.VisualSize;
        node.PivotOffset = data.VisualSize * 0.5f;

        var flash = data.PillarRuntime?.FlashT ?? 0f;
        var tint = flash > 0.01f
            ? CyanTint.Lerp(WhiteFlash, Mathf.Clamp(flash, 0f, 1f))
            : CyanTint;

        if (node.GetNodeOrNull<TextureRect>("Sprite") is { } sprite)
        {
            sprite.Size = data.VisualSize;
            sprite.PivotOffset = data.VisualSize * 0.5f;
            sprite.Modulate = tint;
        }

        if (node.GetNodeOrNull<TextureRect>("Glow") is { } glow)
        {
            var glowSize = new Vector2(data.VisualSize.X * 1.35f, data.VisualSize.Y * 1.08f);
            glow.Size = glowSize;
            glow.Position = (data.VisualSize - glowSize) * 0.5f;
            glow.Modulate = flash > 0.01f
                ? GlowTint.Lerp(WhiteFlash with { A = 0.7f }, flash)
                : GlowTint;
        }
    }

    private static (Vector2 Pos, Vector2 Size) Layout(
        DanmakuCeremonialBeastPillarColumn column,
        bool isUpper,
        float boundsTop,
        float boundsBottom,
        float gapHalf,
        float width)
    {
        var mid = column.CenterY;
        if (isUpper)
        {
            var bottom = mid - gapHalf;
            var top = boundsTop - 8f;
            var h = Mathf.Max(8f, bottom - top);
            return (new Vector2(0f, top), new Vector2(width, h));
        }
        else
        {
            var top = mid + gapHalf;
            var bottom = boundsBottom + 8f;
            var h = Mathf.Max(8f, bottom - top);
            return (new Vector2(0f, top), new Vector2(width, h));
        }
    }
}

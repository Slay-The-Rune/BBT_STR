using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models.Monsters;

namespace BBT_STR.Combat;

/// <summary>墨迹大方框：外框正方形，可玩区给圆框弹跳和墨点点阵。</summary>
internal static class DanmakuVantomInkArena
{
    internal const float BorderWidthPx = 12f;

    /// <summary>可玩区边长；外框 = 本值 + 两边框。</summary>
    internal const float InteriorSizePx = 480f;

    internal const float CircleDiameterPx = 136f;

    internal const float CircleRadiusPx = CircleDiameterPx * 0.5f;

    /// <summary>撞墙回落后的巡航速度；低于灵魂 300。</summary>
    internal const float CircleSpeedPxPerSec = 140f;

    /// <summary>触手拍上时的初速，随后惯性减速到巡航。</summary>
    internal const float CircleSlamSpeedPxPerSec = 265f;

    internal const float CircleMaxSpeedPxPerSec = 340f;

    internal const float CircleBounceRestitution = 1.24f;

    internal const float CircleBounceImpulsePxPerSec = 170f;

    internal const float CircleAccelToCruisePxPerSec2 = 360f;

    internal const float CircleDragAboveCruisePxPerSec2 = 195f;

    /// <summary>撞墙时切向速度保留比例；更弹开，少贴墙滑。</summary>
    internal const float CircleWallTangentKeep = 0.72f;

    /// <summary>采不到触手高度时的下移回退。</summary>
    internal const float ExtraDownPx = 64f;

    /// <summary>对齐触手时允许大方框更低，好和小圆、墨点共用中心。</summary>
    internal const float AlignHandReservedBottomPx = 196f;

    private static Creature? _alignCreature;

    private static bool _pendingAlign;

    internal static Vector2 ComputeOuterSize() =>
        new(InteriorSizePx + BorderWidthPx * 2f, InteriorSizePx + BorderWidthPx * 2f);

    internal static void RequestArena(Creature? vantomCreature = null)
    {
        _alignCreature = vantomCreature;
        _pendingAlign = true;
        DanmakuArenaHost.RequestOuterSize(ComputeOuterSize());
    }

    internal static bool TryApplyPending(DanmakuArena arena)
    {
        if (!_pendingAlign)
            return false;

        _pendingAlign = false;
        ApplyTo(arena);
        return true;
    }

    internal static void ApplyTo(DanmakuArena arena)
    {
        arena.SetOuterSize(ComputeOuterSize());
        AlignLayout(arena);
        foreach (var soul in arena.Souls)
        {
            if (GodotObject.IsInstanceValid(soul.Node))
                soul.ResetToCenter();
        }

        arena.BulletField.ConfigureBounds(arena.BulletCoordinateBounds);
    }

    private static void AlignLayout(DanmakuArena arena)
    {
        var creature = _alignCreature ?? FindVantomCreature();
        _alignCreature = null;
        var tentacleY = DanmakuMonsterAnchor.TryGetVantomTentacleGlobalY(creature);
        if (tentacleY is float y)
        {
            arena.ApplyLayoutOffset(
                arena.ComputeLayoutOffsetToAlignInteriorCenterY(y, AlignHandReservedBottomPx));
            return;
        }

        arena.ApplyLayoutOffset(new Vector2(0f, ExtraDownPx));
    }

    private static Creature? FindVantomCreature()
    {
        var state = CombatManager.Instance?.DebugOnlyGetState();
        return state?.Enemies.FirstOrDefault(enemy => !enemy.IsDead && enemy.Monster is Vantom);
    }
}

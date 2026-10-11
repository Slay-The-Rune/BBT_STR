using Godot;

namespace BBT_STR.Combat;

/// <summary>紧绕藤蔓（<c>id=49</c>）可调参数。改手感只动这里。</summary>
internal static class DanmakuVineShamblerGraspingVinesConstants
{
    internal const int VineCount = 6;

    internal const int SpineSamples = 28;

    /// <summary>相邻两根藤开始出现的间隔。含预瞄，所以实际出招比这个再晚一截。</summary>
    internal const float StaggerSeconds = 0.8f;

    internal const float TelegraphSeconds = 0.62f;

    internal const float GrowSeconds = 0.46f;

    internal const float HoldSeconds = 0.58f;

    internal const float SnapSeconds = 0.18f;

    internal const float DebrisSeconds = 0.38f;

    internal const float StrikeFlashSeconds = 0.09f;

    internal const float SnapFlashSeconds = 0.06f;

    internal const float DrainTimeoutSeconds =
        (VineCount - 1) * StaggerSeconds
        + TelegraphSeconds
        + GrowSeconds
        + HoldSeconds
        + SnapSeconds
        + DebrisSeconds
        + 0.55f;

    /// <summary>自机狙预瞄。红魂约走到这个距离；更远的速度（蓝魂冲刺）会被 <see cref="MaxLeadPx"/> 截住。</summary>
    internal const float AimLeadSeconds = 0.18f;

    internal const float MaxLeadPx = 56f;

    internal const float AimMarginPx = 26f;

    internal const float MinReachPx = 112f;

    internal const float AnchorOutsidePx = 10f;

    internal const float AlongJitter = 0.1f;

    internal const float AlongMin = 0.16f;

    internal const float AlongMax = 0.84f;

    internal const float BulgeMinPx = 46f;

    internal const float BulgeMaxPx = 82f;

    internal const float WobbleTurns = 1.15f;

    internal const float WobbleAmpPx = 7f;

    internal const float WobbleFineTurns = 2.4f;

    internal const float WobbleFineAmpPx = 2.4f;

    internal const float SwayHz = 1.05f;

    internal const float SwayAmpPx = 12f;

    internal const float SwayFineHz = 0.37f;

    internal const float SwayFineAmpPx = 3.5f;

    internal const float GrowSwayScale = 0.22f;

    internal const float HookStartT = 0.78f;

    internal const float TipHookPx = 16f;

    internal const float TendrilLength = 0.72f;

    internal const float TendrilOffsetPx = 5f;

    internal const float TipWidthFactor = 0.2f;

    internal const float GlowWidthPx = 22f;

    internal const float ShadowWidthPx = 15f;

    internal const float BodyWidthPx = 12f;

    internal const float HighlightWidthPx = 3.2f;

    internal const float TendrilWidthPx = 4.2f;

    internal const float TelegraphWidthPx = 2.6f;

    internal const float BudRadiusPx = 6.4f;

    internal const float BudCoreRadiusPx = 3.1f;

    internal const float HitRootPx = 12f;

    internal const float HitTipPx = 7f;

    internal const float GrazeRootPx = 22f;

    internal const float GrazeTipPx = 13f;

    internal const float GrazePoints = 2f;

    internal const int DebrisCount = 9;

    internal const float DebrisGravity = 460f;

    internal const float DebrisDrag = 1.6f;

    internal const string AttackAnim = "Attack";

    internal static readonly Color GlowColor = new(0.05f, 0.28f, 0.08f, 0.42f);

    internal static readonly Color ShadowColor = new(0.02f, 0.07f, 0.03f, 0.8f);

    internal static readonly Color BodyColor = new(0.16f, 0.58f, 0.14f, 1f);

    internal static readonly Color HighlightColor = new(0.78f, 0.96f, 0.42f, 0.9f);

    internal static readonly Color TendrilColor = new(0.08f, 0.34f, 0.1f, 0.95f);

    internal static readonly Color TelegraphColor = new(0.86f, 0.95f, 0.38f, 1f);

    internal static readonly Color BudColor = new(0.74f, 0.95f, 0.36f, 1f);

    internal static readonly Color BudCoreColor = new(0.93f, 1f, 0.72f, 1f);

    internal static readonly Color FlashColor = new(0.92f, 1f, 0.7f, 1f);

    internal static readonly Color LeafColor = new(0.42f, 0.72f, 0.22f, 1f);

    internal static readonly Color KnotColor = new(0.04f, 0.16f, 0.05f, 0.95f);

    internal static readonly Color DebrisLeafColor = new(0.35f, 0.66f, 0.18f, 1f);

    internal static readonly Color DebrisSplinterColor = new(0.55f, 0.42f, 0.16f, 1f);

    internal static readonly DanmakuVineSpawnSlot[] Slots =
    [
        new(DanmakuVineSide.Left, 0.32f),
        new(DanmakuVineSide.Right, 0.7f),
        new(DanmakuVineSide.Top, 0.36f),
        new(DanmakuVineSide.Bottom, 0.64f),
        new(DanmakuVineSide.Top, 0.74f),
        new(DanmakuVineSide.Bottom, 0.24f),
    ];

    internal static readonly float[] LeafTs = [0.3f, 0.46f, 0.62f, 0.8f];

    internal static readonly float[] KnotTs = [0.22f, 0.48f, 0.7f];
}

internal enum DanmakuVineSide
{
    Left,
    Right,
    Top,
    Bottom,
}

internal readonly record struct DanmakuVineSpawnSlot(DanmakuVineSide Side, float Along);

internal enum DanmakuGraspingVinePhase
{
    Telegraph,
    Grow,
    Hold,
    Snap,
    Debris,
}

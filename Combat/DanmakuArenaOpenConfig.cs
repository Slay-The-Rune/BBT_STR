using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;

namespace BBT_STR.Combat;

internal enum DanmakuArenaLayout { Default, Custom, Orange, BlueTest, Celeste, VantomInk, VantomSpin }
internal enum DanmakuOrangeMode { Scroll, FreeFlight, Dive }

/// <summary>阶段创建时提交的不可变配置。首个进入者决定布局，后续招式共享，不再保留待消费槽。</summary>
internal sealed record DanmakuArenaOpenConfig
{
    internal DanmakuArenaLayout Layout { get; init; }
    internal Vector2 OuterSize { get; init; }
    internal Vector2 LayoutOffset { get; init; }
    internal bool AllowThinHeight { get; init; }
    internal bool AllowTight { get; init; }
    internal bool SquareShield { get; init; }
    internal IReadOnlyDictionary<ulong, Vector2>? SoulArrivals { get; init; }
    internal bool ClampVerticalOffset { get; init; }
    internal DanmakuSoulColor? SoulColor { get; init; }
    internal DanmakuOrangeMode OrangeMode { get; init; }
    internal float OrangeParameter { get; init; }
    internal bool InstantCeleste { get; init; }
    internal Creature? AlignCreature { get; init; }
    // The animation itself awaits the ordinary soul flight while moving the frame.
    internal bool SoulInTransition { get; init; }
    internal Func<DanmakuArena, Task>? Unfold { get; init; }
    internal Func<DanmakuArena, Task>? Fold { get; init; }
    // Follow the ordinary frame exit without replacing the SOUL flight or frame transition.
    internal Action<float>? FrameExitProgress { get; init; }
    internal Func<bool>? WaitingForPlayers { get; init; }
    internal float MoveTimeoutSeconds { get; init; } = 120f;

    internal static DanmakuArenaOpenConfig Default { get; } = new();
    internal static DanmakuArenaOpenConfig Custom(Vector2 size, bool allowThinHeight = false,
        Vector2? layoutOffset = null, bool allowTight = false) => new()
    {
        Layout = DanmakuArenaLayout.Custom,
        OuterSize = size,
        LayoutOffset = layoutOffset ?? Vector2.Zero,
        AllowThinHeight = allowThinHeight,
        AllowTight = allowTight
    };
}

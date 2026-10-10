using Godot;

namespace BBT_STR.Combat;

/// <summary>光波弧段上的一点：独立位置与速度，碰框时仅该点反弹。</summary>
internal sealed class DanmakuShrinkWaveSegment
{
    internal required Vector2 Position { get; set; }

    internal required Vector2 Velocity { get; set; }
}

/// <summary>缩小甲虫弧形光波运行时：分段运动、独立碰框反弹、擦边缩小接触追踪。</summary>
internal sealed class DanmakuShrinkWaveRuntime
{
    internal float ArcRadius { get; init; }

    internal List<DanmakuShrinkWaveSegment> Segments { get; } = [];

    internal float AgeSeconds { get; set; }

    internal bool IsFading { get; set; }

    internal readonly HashSet<ulong> OverlappingPlayerNetIds = [];

    internal void BeginFadeOut() => IsFading = true;

    internal void ClearShrinkContacts() => OverlappingPlayerNetIds.Clear();
}

using Godot;

namespace BBT_STR.Combat;

/// <summary>非弹幕擦弹源（如缩小甲虫头装饰）。</summary>
internal sealed class DanmakuGrazeTarget
{
    internal required Func<Rect2> GetHitbox { get; init; }

    /// <summary>Scrolling room hazards share the SOUL's parent, not the bullet field's origin.</summary>
    internal bool InSoulParentSpace { get; init; }

    internal required float GrazePoints { get; init; }

    internal System.Action? OnFirstGraze { get; init; }

    internal bool HasEnteredGrazeMask { get; set; }
}

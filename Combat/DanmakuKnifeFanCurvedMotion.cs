using Godot;

namespace BBT_STR.Combat;

/// <summary>刀扇弹二次贝塞尔曲轨（非匀速参数化）。</summary>
internal sealed class DanmakuKnifeFanCurvedMotion
{
    internal required Vector2 StartAnchor { get; init; }

    internal required Vector2 EndAnchor { get; init; }

    internal required Vector2 ControlAnchor { get; init; }

    internal required float DurationSeconds { get; init; }

    internal float ElapsedSeconds { get; set; }

    internal bool IsComplete => ElapsedSeconds >= DurationSeconds;

    internal Vector2 SampleAnchor()
    {
        var duration = Mathf.Max(0.0001f, DurationSeconds);
        var linearT = Mathf.Clamp(ElapsedSeconds / duration, 0f, 1f);
        var easedT = EaseInOutCubic(linearT);
        return QuadraticBezier(StartAnchor, ControlAnchor, EndAnchor, easedT);
    }

    private static float EaseInOutCubic(float t) =>
        t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;

    private static Vector2 QuadraticBezier(Vector2 a, Vector2 b, Vector2 c, float t)
    {
        var u = 1f - t;
        return u * u * a + 2f * u * t * b + t * t * c;
    }
}

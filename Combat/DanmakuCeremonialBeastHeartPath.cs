using Godot;

namespace BBT_STR.Combat;

/// <summary>横冲直撞分身的四角星。两路各画半颗横过来的心，尖端朝左。</summary>
internal readonly record struct DanmakuCeremonialBeastHeartPath(float Height, int Slot)
{
    internal const int BurstCount = 8;
    internal const float EjectSec = 0.14f;
    internal const float TurnSec = 0.32f;
    internal const float ReturnSec = 0.58f;
    internal const float ExitSec = 0.42f;
    internal const float DurationSec = EjectSec + TurnSec + ReturnSec + ExitSec;
    internal const float FadeSec = 0.16f;

    internal float DelaySec => (Slot / 2) * 0.055f;

    internal Vector2 OffsetAt(float age)
    {
        var height = (Slot % 2 == 0 ? -1f : 1f) * Height;
        var notch = new Vector2(72f, 0f);
        var lobe = new Vector2(144f, 0.87f * height);
        var tip = new Vector2(-170f, 0f);
        if (age <= EjectSec)
            return notch * Mathf.Clamp(age / EjectSec, 0f, 1f);

        age -= EjectSec;
        if (age <= TurnSec)
        {
            return notch.BezierInterpolate(
                new Vector2(112f, 0f), new Vector2(175f, 0.25f * height), lobe, age / TurnSec);
        }

        age -= TurnSec;
        if (age <= ReturnSec)
        {
            return lobe.BezierInterpolate(
                new Vector2(105f, 1.35f * height), new Vector2(0f, 0.8f * height), tip, age / ReturnSec);
        }

        age -= ReturnSec;
        return tip + new Vector2(-720f, -4f * height) * Mathf.Min(age, ExitSec);
    }
}

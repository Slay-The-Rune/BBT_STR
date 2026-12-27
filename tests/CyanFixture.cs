using BBT_STR.Combat;
using Godot;

// Geometry for controller and transport tests only. The first four targets
// of the practice fork give a minimal lesson. Two moving circles stress the
// 20-target packet limit, including one target left after a successful cut.
internal static class CyanFixture
{
    internal static Vector2 Fork(int index, float frame) => CyanPracticeLayout.Position(index, frame - 46);

    internal static Vector2 Rings(int index, float frame)
    {
        var inner = index < 9;
        var slot = inner ? index : index - 9;
        var angle = (slot + 0.5f) * Mathf.Tau / (inner ? 10 : 13)
            + (inner ? 0.70f - frame * 0.018f : 2.3f + frame * 0.012f);
        var radius = inner ? 84 + 18 * Mathf.Cos(frame * 0.055f) : 190 - 61 * Mathf.SmoothStep(0, 56, frame);
        return new Vector2(168,168) + Vector2.FromAngle(angle) * radius;
    }
}

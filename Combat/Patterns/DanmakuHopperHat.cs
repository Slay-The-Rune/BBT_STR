using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class DanmakuHopperHat : Node2D
{
    private static readonly Vector2[] Crown = [new(-35, 16), new(-39, -25), new(-34, -31), new(34, -31), new(39, -25), new(35, 16)];
    private static readonly Color Felt = new("211a2c");
    private static readonly Color Edge = new("a496ac");

    private float _lift;
    private Color? _ribbon;

    internal void SetPose(float lift, Color? ribbon = null)
    {
        _lift = lift;
        _ribbon = ribbon;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawSetTransform(new Vector2(0f, -_lift), -_lift * 0.0035f);
        DrawColoredPolygon(Crown, Felt);
        DrawPolyline([.. Crown, Crown[0]], Edge, 2f, true);
        DrawRect(new Rect2(-36f, 3f, 72f, 13f), _ribbon ?? new Color("734559"));
        DrawRect(new Rect2(13f, 3f, 15f, 12f), new Color("e4bc77"), false, 2f);
        DrawRect(new Rect2(-53f, 16f, 106f, 10f), Felt);
        DrawLine(new Vector2(-53f, 17f), new Vector2(53f, 17f), Edge, 2f, true);
        DrawLine(new Vector2(-49f, 25f), new Vector2(49f, 25f), new Color("625370"), 2f, true);
        if (_ribbon is { } ribbon)
            DrawRect(new Rect2(-57f, -35f, 114f, 65f), ribbon, false, 2f);
    }
}

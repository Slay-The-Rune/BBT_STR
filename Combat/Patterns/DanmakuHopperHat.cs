using Godot;

namespace BBT_STR.Combat.Patterns;

// Keep drawing on a plain canvas item. The spin and the contact both use its centre.
internal sealed class DanmakuHopperHat
{
    private static readonly Vector2[] Crown = [new(-36, 14), new(-40, -23), new(-36, -29),
        new(-24, -32), new(23, -32), new(36, -29), new(40, -23), new(36, 14), new(-36, 14)];
    private static readonly Vector2[] Brim = Enumerable.Range(0, 32)
        .Select(i => new Vector2(0, 18) + Vector2.FromAngle(Mathf.Tau * i / 32) * new Vector2(49, 8)).ToArray();
    private static readonly Color Edge = new("d6c5ec");
    private static readonly Color Gold = new("ffd792");
    private readonly Node2D _hat = new();
    private float _lift;
    private Color? _ribbon;

    internal Vector2 Position { get => _hat.Position; set => _hat.Position = value; }

    internal DanmakuHopperHat(Node layer, Vector2 position)
    {
        Position = position;
        _hat.Draw += Paint;
        layer.AddChild(_hat);
    }

    internal void SetPose(float lift, Color? ribbon = null)
    {
        _lift = lift;
        _ribbon = ribbon;
        _hat.QueueRedraw();
    }

    private void Paint()
    {
        var accent = _ribbon ?? new Color("da4260");
        _hat.DrawSetTransform(new Vector2(0, -_lift), -_lift * 0.002f);
        _hat.DrawColoredPolygon(Crown, new Color("241a36"));
        _hat.DrawColoredPolygon([new(-36, -23), new(-20, -26), new(-17, 10), new(-32, 8)], new Color("51406c"));
        _hat.DrawColoredPolygon([new(16, -28), new(36, -24), new(32, 9), new(13, 9)], new Color("120e20"));
        _hat.DrawPolyline(Crown, _ribbon ?? Edge, 2.3f, true);
        _hat.DrawLine(new(-32, -24), new(28, -24), new Color("8c77a6"), 1.6f, true);
        _hat.DrawColoredPolygon([new(-36, -3), new(0, 0), new(36, -3), new(35, 12), new(0, 16), new(-35, 12)], accent);
        _hat.DrawLine(new(-31, -1), new(-12, 1), new Color("ffb598"), 2.5f, true);
        _hat.DrawColoredPolygon(Brim, new Color("20142e"));
        _hat.DrawPolyline(Brim, _ribbon ?? Edge, 2, true);
        _hat.DrawLine(Brim[^1], Brim[0], _ribbon ?? Edge, 2, true);
        _hat.DrawLine(new(-46, 20), new(46, 20), new Color("987aac"), 2, true);
        _hat.DrawColoredPolygon([new(19, -4), new(28, 4), new(19, 14), new(10, 4)], Gold);
        _hat.DrawColoredPolygon([new(19, 0), new(23, 4), new(19, 9), new(15, 4)], new Color("853449"));
        if (_ribbon is { } selected)
        {
            _hat.DrawArc(Vector2.Zero, 54, 0.35f, Mathf.Pi - 0.35f, 28, selected, 3f, true);
            _hat.DrawColoredPolygon([new(-9, -48), new(9, -48), new(0, -38)], selected);
        }
    }
}

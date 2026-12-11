using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed class DanmakuHopperAntenna : IDisposable
{
    private const string AtlasPath = "res://animations/monsters/thieving_hopper/thievinghopper.png";
    private static readonly Color AntennaColor = new("161218");
    private static readonly Color EdgeColor = new("cba879");
    private static Texture2D? _openPincer;
    private static Texture2D? _closedPincer;
    private readonly Line2D _edge;
    private readonly Line2D _line;
    private readonly Sprite2D _pincer;

    internal DanmakuHopperAntenna(Node2D layer)
    {
        LoadPincers();
        _edge = new Line2D
        {
            Width = 7f,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            DefaultColor = EdgeColor,
            Antialiased = true,
        };
        _line = new Line2D { Width = 4f, DefaultColor = AntennaColor, Antialiased = true };
        _pincer = new Sprite2D { Scale = Vector2.One * 1.65f };
        layer.AddChild(_edge);
        _edge.AddChild(_line);
        _edge.AddChild(_pincer);
    }

    internal Vector2 Trace(Vector2 root, Vector2 tip, float time, float t)
    {
        var chord = tip - root;
        var along = chord.Normalized();
        var side = along.Orthogonal();
        var bend = Mathf.Min(chord.Length() * 0.33f, 108f);
        var first = root + chord * 0.24f + side * (Mathf.Sin(time * 7f) * bend);
        var second = root + chord * 0.76f - side * (Mathf.Cos(time * 9f) * bend);
        return root.BezierInterpolate(first, second, tip, t);
    }

    internal void SetPose(Vector2 root, Vector2 tip, float time, bool grabbing = false)
    {
        var points = new Vector2[25];
        for (var i = 0; i < points.Length; i++)
            points[i] = Trace(root, tip, time, i / (float)(points.Length - 1));

        _edge.Points = points;
        _line.Points = points;
        _pincer.Texture = grabbing ? _closedPincer : _openPincer;
        _pincer.Position = tip;
        _pincer.Rotation = (tip - points[^2]).Angle();
        _pincer.Visible = root.DistanceSquaredTo(tip) > 9f;
    }

    private static void LoadPincers()
    {
        if (_openPincer != null || GD.Load<Texture2D>(AtlasPath) is not { } texture)
            return;

        using var source = texture.GetImage();
        if (source == null || source.GetWidth() < 1091 || source.GetHeight() < 183)
            return;

        using var open = source.GetRegion(new Rect2I(1075, 177, 16, 6));
        using var closed = source.GetRegion(new Rect2I(931, 2, 16, 11));
        open.Rotate90(ClockDirection.Clockwise);
        closed.Rotate90(ClockDirection.Clockwise);
        _openPincer = ImageTexture.CreateFromImage(open);
        _closedPincer = ImageTexture.CreateFromImage(closed);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_edge))
        {
            _edge.Hide();
            _edge.QueueFree();
        }
    }
}

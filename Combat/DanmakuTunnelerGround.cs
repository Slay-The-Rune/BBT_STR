using Godot;

namespace BBT_STR.Combat;

internal sealed class DanmakuTunnelerGround : IDisposable
{
    private const int EllipseSegments = 64;
    private const int TrailCapacity = 8;

    private readonly DanmakuArena _arena;
    private readonly Rect2 _bounds;
    private readonly Node2D _floor;
    private readonly Node2D _mound;
    private readonly Sprite2D _eyes;
    private readonly Control? _border;
    private readonly ColorRect? _interiorFill;
    private readonly bool _borderVisible;
    private readonly Color _fillColor;
    private readonly Queue<Vector2> _trail = new(TrailCapacity);
    private readonly Vector2[] _oval = new Vector2[EllipseSegments];

    private float _perspective;
    private Rect2? _danger;
    private float _warningStrength;
    private bool _striking;

    internal DanmakuTunnelerGround(DanmakuArena arena, Rect2 bounds)
    {
        _arena = arena;
        _bounds = bounds;
        _border = arena.Node.GetNodeOrNull<Control>("Border");
        _borderVisible = _border?.Visible ?? false;
        _interiorFill = arena.Interior as ColorRect;
        _fillColor = _interiorFill?.Color ?? Colors.Transparent;

        _floor = new Node2D { Name = "TunnelerGround", ZIndex = -1 };
        _floor.Draw += DrawGround;
        arena.Interior.AddChild(_floor);

        _mound = new Node2D { Name = "TunnelerMound", ZAsRelative = false, Visible = false };
        _mound.AddChild(new Sprite2D { Texture = DanmakuTunnelerVisuals.DirtBack, Position = new Vector2(0, -5), Scale = new Vector2(0.32f, 0.32f) });
        _eyes = new Sprite2D { Texture = DanmakuTunnelerVisuals.Eyes, Position = new Vector2(0, -8), Scale = new Vector2(0.41f, 0.41f), Visible = false };
        _mound.AddChild(_eyes);
        _mound.AddChild(new Sprite2D { Texture = DanmakuTunnelerVisuals.DirtTop, Position = new Vector2(0, 4), Scale = new Vector2(0.32f, 0.32f) });
        arena.Interior.AddChild(_mound);

        arena.SetDefaultChromeVisible(false);
    }

    internal void SetPerspective(float amount)
    {
        _perspective = amount;
        Update();
    }

    internal Vector2 Project(Vector2 logical)
    {
        // Leave screen-space room for the heart's visible outline where perspective is strongest.
        var inset = new Vector2(13f, 15f) * _perspective;
        var unit = (logical - _bounds.Position) / _bounds.Size;
        return ProjectPlane(_bounds.Position + inset + unit * (_bounds.Size - inset * 2f));
    }

    // A homography with two horizontal edges. The two sloping edges meet above the frame.
    private Vector2 ProjectPlane(Vector2 logical)
    {
        var unit = (logical - _bounds.Position) / _bounds.Size;
        var far = Mathf.Lerp(1f, 0.52f, _perspective);
        var denominator = 1f - (1f - far) * unit.Y;
        var width = far / denominator;
        return _bounds.Position + new Vector2(0.5f + (unit.X - 0.5f) * width, unit.Y * width) * _bounds.Size;
    }

    internal float ScaleAt(Vector2 logical) =>
        Mathf.Lerp(1f, Mathf.Lerp(0.75f, 1.12f, Depth(logical)), _perspective);

    internal int DrawDepth(Vector2 logical) => 10 + Mathf.RoundToInt(Depth(logical) * 500f);

    private float Depth(Vector2 logical) => Mathf.Clamp((logical.Y - _bounds.Position.Y) / _bounds.Size.Y, 0f, 1f);

    internal void SetMound(Vector2 logical, float shake = 0f, bool showEyes = false)
    {
        _mound.Position = Project(logical) + new Vector2(shake, 0f);
        _mound.Scale = Vector2.One * ScaleAt(logical);
        _mound.ZIndex = DrawDepth(logical);
        _eyes.Visible = showEyes;
        _mound.Show();
    }

    internal void HideMound() => _mound.Hide();

    internal void LeaveTrail(Vector2 logical)
    {
        if (_trail.Count == TrailCapacity)
            _trail.Dequeue();
        _trail.Enqueue(logical);
    }

    internal void FadeTrailStep()
    {
        if (_trail.Count > 0)
            _trail.Dequeue();
    }

    internal void SetDanger(Rect2? danger, float strength = 0f, bool striking = false)
    {
        _danger = danger;
        _warningStrength = strength;
        _striking = striking;
    }

    internal void Update()
    {
        foreach (var soul in _arena.Souls)
        {
            if (!GodotObject.IsInstanceValid(soul.Node))
                continue;

            var center = soul.GetHitbox().GetCenter();
            soul.SetGroundProjection(Project(center), ScaleAt(center), DrawDepth(center) + 1);
        }

        _floor.QueueRedraw();
    }

    private void DrawGround()
    {
        var topLeft = ProjectPlane(_bounds.Position);
        var topRight = ProjectPlane(new Vector2(_bounds.End.X, _bounds.Position.Y));
        var bottom = ProjectPlane(_bounds.End);
        var bottomLeft = ProjectPlane(new Vector2(_bounds.Position.X, _bounds.End.Y));
        Vector2[] corners = [topLeft, topRight, bottom, bottomLeft];
        _floor.DrawColoredPolygon(corners, Colors.Black.Lerp(new Color(0.065f, 0.049f, 0.037f), _perspective));

        var grid = new Color(0.72f, 0.48f, 0.29f, 0.17f * _perspective);
        for (var i = 1; i < 8; i++)
        {
            var offset = _bounds.Size * (i / 8f);
            _floor.DrawLine(ProjectPlane(_bounds.Position + new Vector2(offset.X, 0f)), ProjectPlane(new Vector2(_bounds.Position.X + offset.X, _bounds.End.Y)), grid, 1f, true);
            _floor.DrawLine(ProjectPlane(_bounds.Position + new Vector2(0f, offset.Y)), ProjectPlane(new Vector2(_bounds.End.X, _bounds.Position.Y + offset.Y)), grid, 1f, true);
        }

        var index = 0;
        foreach (var logical in _trail)
        {
            var size = new Vector2(48f, 10f) * ScaleAt(logical);
            var opacity = ++index * (0.48f / TrailCapacity);
            _floor.DrawTextureRect(DanmakuTunnelerVisuals.DirtBack, new Rect2(Project(logical) - size * 0.5f, size), false, new Color(1f, 1f, 1f, opacity));
        }

        _floor.DrawPolyline([topLeft, topRight, bottom, bottomLeft, topLeft], DanmakuArena.FrameGreen, DanmakuArena.FrameBorderWidth, true);

        if (_danger is not { } danger)
            return;

        var center = danger.GetCenter();
        var radius = danger.Size * 0.5f;
        for (var i = 0; i < EllipseSegments; i++)
            _oval[i] = Project(center + Vector2.FromAngle(i * Mathf.Tau / EllipseSegments) * radius);

        var fill = _striking ? new Color(1f, 0.30f, 0.16f, 0.45f) : new Color(0.91f, 0.13f, 0.16f, 0.14f + 0.19f * _warningStrength);
        var edge = _striking ? new Color(1f, 0.79f, 0.53f) : new Color(1f, 0.27f, 0.31f, 0.61f + 0.35f * _warningStrength);
        foreach (var polygon in Geometry2D.IntersectPolygons(_oval, corners))
        {
            _floor.DrawColoredPolygon(polygon, fill);
            _floor.DrawPolyline([.. polygon, polygon[0]], edge, 2f, true);
        }
    }

    public void Dispose()
    {
        foreach (var soul in _arena.Souls)
            if (GodotObject.IsInstanceValid(soul.Node))
                soul.ClearGroundProjection();

        if (GodotObject.IsInstanceValid(_border))
            _border!.Visible = _borderVisible;
        if (GodotObject.IsInstanceValid(_interiorFill))
            _interiorFill!.Color = _fillColor;
        if (GodotObject.IsInstanceValid(_mound))
        {
            _mound.Hide();
            _mound.QueueFree();
        }
        if (GodotObject.IsInstanceValid(_floor))
        {
            _floor.Hide();
            _floor.QueueFree();
        }
    }
}

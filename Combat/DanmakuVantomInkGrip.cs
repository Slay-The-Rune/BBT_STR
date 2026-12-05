using Godot;

namespace BBT_STR.Combat;

/// <summary>原版触手网格跟随右框边，尖端顺着框边绕紧。</summary>
internal sealed class DanmakuVantomInkGrip : IDisposable
{
    private static readonly Color Ink = new(0.036f, 0.028f, 0.057f);
    private static readonly Color Sheen = new(0.46f, 0.36f, 0.58f, 0.78f);
    private readonly DanmakuVantomSpinWhip _spine;
    private readonly Line2D _shaft;
    private readonly Line2D _coil;
    private readonly Line2D _rim;
    private readonly Vector2[] _coilPoints = new Vector2[25];
    private readonly Vector2[] _sheenPoints = new Vector2[25];

    internal DanmakuVantomInkGrip(Control parent)
    {
        _shaft = AddLine(parent, "InkGripShaft", Ink, 12f, 17);
        var taper = new Curve { MaxValue = 1.5f };
        taper.AddPoint(new Vector2(0f, 1.4f));
        taper.AddPoint(new Vector2(1f, 0.72f));
        _shaft.WidthCurve = taper;
        _spine = new DanmakuVantomSpinWhip(parent, transverseScale: 0.19f);
        _coil = AddLine(parent, "InkGripCoil", Ink, 14f, 19);
        _rim = AddLine(parent, "InkGripSheen", Sheen, 2.1f, 20);
    }

    internal void StartSwing(float seconds) => _spine.StartSwing(seconds);

    internal void Pose(Vector2 root, Rect2 frame, float extension, float wrap, int direction)
    {
        var edge = new Vector2(frame.End.X - 6f, frame.GetCenter().Y);
        var contact = edge + Vector2.Right * 10f;
        var tip = root.Lerp(contact, extension);
        _shaft.Points = [root, root.Lerp(tip, 0.47f), tip];
        _shaft.Visible = extension > 0.01f;
        _spine.Aim(root, tip, Mathf.SmoothStep(0f, 0.22f, extension));

        _coil.Visible = _rim.Visible = wrap > 0f;
        if (wrap <= 0f)
            return;

        for (var i = 0; i < _coilPoints.Length; i++)
        {
            var t = i / (float)(_coilPoints.Length - 1);
            var angle = t * (Mathf.Tau * 1.35f) * wrap;
            var point = edge + new Vector2(Mathf.Cos(angle) * (11f - 4f * t),
                direction * (Mathf.Sin(angle) * 7f + t * 27f * wrap));
            _coilPoints[i] = point;
            _sheenPoints[i] = point + new Vector2(-1.6f, -2.5f);
        }
        _coil.Points = _coilPoints;
        _rim.Points = _sheenPoints;
    }

    internal static Line2D AddLine(Control parent, string name, Color color, float width, int z)
    {
        var line = new Line2D
        {
            Name = name,
            DefaultColor = color,
            Width = width,
            Antialiased = true,
            JointMode = Line2D.LineJointMode.Round,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            Visible = false,
            ZIndex = z,
        };
        parent.AddChild(line);
        return line;
    }

    public void Dispose()
    {
        _spine.Dispose();
        foreach (var line in new[] { _shaft, _coil, _rim })
            if (GodotObject.IsInstanceValid(line))
                line.QueueFree();
    }
}

internal sealed class DanmakuVantomInkImpact : IDisposable
{
    private readonly Line2D _seam;
    private readonly Line2D _burst;
    private readonly Vector2 _center;
    private readonly float _width;
    private readonly Vector2[] _ring = new Vector2[29];

    internal DanmakuVantomInkImpact(Control parent, Vector2 center, float width)
    {
        _center = center;
        _width = width;
        _seam = DanmakuVantomInkGrip.AddLine(parent, "InkSlamFlash", new Color(0.93f, 0.93f, 0.75f), 5f, 21);
        _burst = DanmakuVantomInkGrip.AddLine(parent, "InkSlamRipple", new Color(0.75f, 0.64f, 0.94f), 3f, 21);
    }

    internal void Pose(float alpha)
    {
        _seam.Visible = _burst.Visible = alpha > 0f;
        if (alpha <= 0f)
            return;

        var span = Vector2.Right * (_width * 0.5f + (1f - alpha) * 23f);
        _seam.Points = [_center - span, _center + span];
        _seam.Modulate = Colors.White with { A = alpha * alpha };
        var scale = 1f - alpha;
        for (var i = 0; i < _ring.Length; i++)
        {
            var unit = Vector2.FromAngle(i * Mathf.Tau / (_ring.Length - 1));
            _ring[i] = _center + unit * new Vector2(14f + scale * 104f, 5f + scale * 42f);
        }
        _burst.Points = _ring;
        _burst.Modulate = Colors.White with { A = alpha * 0.75f };
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_seam))
            _seam.QueueFree();
        if (GodotObject.IsInstanceValid(_burst))
            _burst.QueueFree();
    }
}

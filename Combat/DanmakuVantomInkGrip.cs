using Godot;

namespace BBT_STR.Combat;

/// <summary>墨迹二档的出招进度，由招式按 120 Hz 写入两根触手。</summary>
internal struct InkGripDrive
{
    internal float Reach;
    internal float Wrap;
    internal float Retract;
    internal float Load;
    internal float Tension;
}

/// <summary>墨迹二档的软体触手。根部跟随本体骨骼，尖端绕右框边成螺旋，背面半圈画在框体之后。</summary>
internal sealed class DanmakuVantomInkGrip : IDisposable
{
    private const float Step = 1f / 120f;
    private const float CoilRadius = 19f;
    private const float CoilPitch = 30f;
    private const float CoilAngle = Mathf.Tau * 1.4f;
    private const float CoilStep = 0.1f;
    private const float HookLength = 22f;
    private const float PulseSeconds = 0.22f;
    private const int BodySegments = 44;
    private const int MaxPoints = 200;

    private static readonly Color Ink = new("0c0712");
    private static readonly Color Rim = new("8a5c99");
    private static readonly Color Shine = new(0.78f, 0.66f, 0.92f);
    private static readonly Color Spot = new("e9e49a");
    private static readonly float[] Spots = [0.24f, 0.47f, 0.69f];

    private readonly Control _front;
    private readonly Control _back;
    private readonly int _side;
    private readonly float _stiffness;
    private readonly float _follow;
    private readonly int _impactDelay;
    private readonly float _phase;

    private readonly Vector2[] _points = new Vector2[MaxPoints];
    private readonly float[] _widths = new float[MaxPoints];
    private readonly float[] _glow = new float[MaxPoints];
    private readonly float[] _emerge = new float[MaxPoints];
    private readonly bool[] _behind = new bool[MaxPoints];
    private readonly Vector2[] _vertices = new Vector2[MaxPoints * 4];
    private readonly Color[] _colors = new Color[MaxPoints * 4];
    private readonly int[] _indices = new int[MaxPoints * 18];
    private readonly List<float> _pulses = [];
    private int _count;
    private int _bodyCount;
    private float _alpha;

    private InkGripDrive _drive;
    private Rect2 _frame;
    private Vector2 _root;
    private Vector2 _lastAnchor;
    private Vector2 _lastVelocity;
    private bool _tracking;
    private float _load;
    private float _tension;
    private float _bow;
    private float _bowSpeed;
    private float _wave;
    private float _waveSpeed;
    private float _squeeze;
    private float _squeezeSpeed;
    private bool _cinched;
    private int _pendingImpact = -1;
    private float _rootShock;
    private float _time;

    /// <param name="side">-1 为上框，1 为下框；线圈朝远离接缝的方向盘绕。</param>
    /// <param name="trailing">下根触手稍软、跟随稍慢，冲击晚几拍到达。</param>
    internal DanmakuVantomInkGrip(Control parent, int side, bool trailing)
    {
        _side = side;
        _stiffness = trailing ? 0.87f : 1f;
        _follow = trailing ? 9f : 14f;
        _impactDelay = trailing ? 3 : 0;
        _phase = trailing ? 2.1f : 0f;

        _back = AddCanvas(parent, "InkGripBack", -1);
        // 和框同层并排在框之前：只被框体挡住，框外的部分仍压在战斗背景之上。
        if (parent.GetNodeOrNull("SplitSoulFrames") is { } frames)
            parent.MoveChild(_back, frames.GetIndex());
        else
            _back.ZIndex = -2;
        _front = AddCanvas(parent, "InkGripFront", 19);
        _back.Draw += () => DrawLayer(_back, behind: true);
        _front.Draw += () => DrawLayer(_front, behind: false);
    }

    internal void Impact() => _pendingImpact = _impactDelay;

    internal void Advance(Vector2 root, Rect2 frame, InkGripDrive drive)
    {
        _root = root;
        _frame = frame;
        _drive = drive;
        _time += Step;

        var anchor = CoilPoint(0f, CoilRadius, CoilPitch);
        var velocity = _tracking ? (anchor - _lastAnchor) / Step : Vector2.Zero;
        var acceleration = _tracking ? (velocity - _lastVelocity) / Step : Vector2.Zero;
        _tracking = true;
        _lastAnchor = anchor;
        _lastVelocity = velocity;

        var follow = 1f - Mathf.Exp(-_follow * Step);
        _load += (drive.Load - _load) * follow;
        _tension += (drive.Tension - _tension) * follow;

        // 两阶弯曲模态。框边的加速度在弦的随动系里是反向惯性力，急停和起步都会把中段甩开。
        var chord = anchor - root;
        var length = Mathf.Max(chord.Length(), 1f);
        var push = Mathf.Clamp(acceleration.Dot(Outward(chord / length)), -2.6e5f, 2.6e5f);
        var omega = Mathf.Tau * Mathf.Lerp(2.4f, 5.6f, _tension) * _stiffness;
        Spring(ref _bow, ref _bowSpeed, length * (0.03f + 0.15f * _load - 0.03f * _tension), omega, 0.2f, -0.7f * push);
        Spring(ref _wave, ref _waveSpeed, -length * 0.035f * _load, omega * 2.4f, 0.28f, 0.2f * push);
        _bow = Mathf.Clamp(_bow, -0.3f * length, 0.3f * length);
        _wave = Mathf.Clamp(_wave, -0.12f * length, 0.12f * length);

        var gripped = drive.Wrap >= 1f;
        if (gripped && !_cinched)
            _squeezeSpeed += 10f;
        _cinched = gripped;
        Spring(ref _squeeze, ref _squeezeSpeed, (gripped ? 0.3f : 0f) + 0.5f * _tension * drive.Wrap,
            Mathf.Tau * 5.5f, 0.32f, 0f);

        if (_pendingImpact >= 0 && _pendingImpact-- == 0)
        {
            _pulses.Add(0f);
            _squeezeSpeed += 8f;
            _waveSpeed += _impactDelay > 0 ? -260f : 260f;
        }
        for (var i = _pulses.Count - 1; i >= 0; i--)
        {
            var before = 1f - _pulses[i] / PulseSeconds;
            _pulses[i] += Step;
            if (before > 0.06f && 1f - _pulses[i] / PulseSeconds <= 0.06f)
                _rootShock = 1f;
            if (_pulses[i] > PulseSeconds + 0.3f)
                _pulses.RemoveAt(i);
        }
        _rootShock = Mathf.Max(0f, _rootShock - Step * 5f);
    }

    internal void Present()
    {
        BuildPath();
        _back.QueueRedraw();
        _front.QueueRedraw();
    }

    private void BuildPath()
    {
        _count = 0;
        var drive = _drive;
        _alpha = 1f - Mathf.SmoothStep(0.7f, 1f, drive.Retract);
        if (drive.Reach <= 0f || _alpha <= 0f)
            return;

        var squeeze = _squeeze * drive.Wrap;
        var loosen = 1f + 0.6f * (1f - drive.Wrap) * (1f - drive.Wrap);
        var radius = CoilRadius * loosen * (1f - 0.16f * squeeze);
        var pitch = CoilPitch * (1f - 0.14f * squeeze);
        var anchor = CoilPoint(0f, radius, pitch);
        var toAnchor = anchor - _root;
        var distance = Mathf.Max(toAnchor.Length(), 1f);
        var outward = Outward(toAnchor / distance);
        var root = _root - toAnchor / distance * (4f * _rootShock);
        var settle = (Vector2.Right + (root - anchor).Normalized() * 0.6f).Normalized();

        Vector2 tip;
        Vector2 approach;
        var curl = 0f;
        var curlLength = 0f;
        var dynamics = 1f;
        if (drive.Retract > 0f)
        {
            // 收回时先慢后快，尖端沿内侧弧线卷回本体。
            var t = drive.Retract * drive.Retract;
            tip = Quad(anchor, (root + anchor) * 0.5f - outward * (0.22f * distance), root, t);
            approach = settle.Lerp((root - tip).Normalized(), t).Normalized();
            curl = Mathf.SmoothStep(0f, 0.6f, drive.Retract);
            curlLength = 30f * (1f - 0.5f * t);
            dynamics = 1f - t;
        }
        else if (drive.Wrap <= 0f && drive.Reach < 1f)
        {
            // 外弧探出，尖端领先并带一点过冲，卷着的末梢在途中展开。
            var t = drive.Reach;
            var u = t - 1f;
            var eased = 1f + 2.2f * u * u * u + 1.2f * u * u;
            var bend = (root + anchor) * 0.5f + outward * (0.28f * distance);
            tip = Quad(root, bend, anchor, eased);
            var heading = 2f * (1f - eased) * (bend - root) + 2f * eased * (anchor - bend);
            approach = (-heading.Normalized()).Lerp(settle, t * t).Normalized();
            curl = 1f - Mathf.SmoothStep(0.15f, 1f, t);
            curlLength = 34f * (1f - t);
            dynamics = 0.4f;
        }
        else
        {
            tip = anchor;
            approach = settle;
        }

        AppendBody(root, tip, approach, outward, dynamics, drive.Retract);
        _bodyCount = _count;
        if (drive.Retract <= 0f && drive.Wrap > 0f)
            AppendCoil(drive.Wrap, radius, pitch);
        else if (curlLength > 0.5f)
            AppendCurl(-approach, curlLength, curl * 4.2f, _side);
        ApplyWidths(_bodyCount, drive.Retract);
    }

    private void AppendBody(Vector2 root, Vector2 tip, Vector2 approach, Vector2 outward, float dynamics, float retract)
    {
        var chord = tip - root;
        var length = chord.Length();
        if (length < 2f)
        {
            Add(root, false, 1f, 0f);
            return;
        }

        var along = chord / length;
        var taut = 0.75f * _tension;
        var leave = (along * 0.55f + Vector2.Left * 0.45f + outward * 0.35f).Normalized();
        var p1 = (root + leave * (length * 0.34f)).Lerp(root + along * (length * 0.34f), taut);
        var p2 = (tip + approach * (length * 0.24f)).Lerp(tip - along * (length * 0.24f), taut);
        var slack = 2.4f * (1f - _tension);
        for (var i = 0; i <= BodySegments; i++)
        {
            var s = i / (float)BodySegments;
            var envelope = Mathf.Sin(Mathf.Pi * s);
            var offset = (_bow * envelope + _wave * Mathf.Sin(Mathf.Tau * s)) * dynamics
                + envelope * (slack * Mathf.Sin(_time * 6.5f + _phase - s * 8f)
                    + 1.6f * _tension * Mathf.Sin(_time * 57f + _phase + s * 3f));
            var scale = 1f - 0.13f * _tension * envelope;
            var glow = 0.25f * _tension;
            var pinned = Mathf.SmoothStep(0f, 0.1f, s) * Mathf.SmoothStep(1f, 0.86f, s);
            foreach (var age in _pulses)
            {
                var pulse = Mathf.Exp(-Mathf.Pow((s - (1f - age / PulseSeconds)) / 0.085f, 2f)) * Mathf.Exp(-age * 3f);
                offset -= 14f * pulse * pinned;
                scale += 0.9f * pulse;
                glow += 1.3f * pulse;
            }
            Add(Cubic(root, p1, p2, tip, s) + outward * offset, false, scale * (1f - 0.35f * retract), glow);
        }
    }

    private void AppendCoil(float wrap, float radius, float pitch)
    {
        var reached = (1f - (1f - wrap) * (1f - wrap)) * CoilAngle;
        for (var angle = CoilStep; angle < reached; angle += CoilStep)
            Add(CoilPoint(angle, radius, pitch), Mathf.Sin(angle) < 0f, 1f, 0.15f);
        Add(CoilPoint(reached, radius, pitch), Mathf.Sin(reached) < 0f, 1f, 0.15f);

        // 绕满后尖端翻回框边，形成勾住的倒钩。
        var hook = Mathf.SmoothStep(0.82f, 1f, wrap);
        if (hook > 0f)
        {
            var heading = new Vector2(-radius * Mathf.Sin(reached), _side * pitch / Mathf.Tau);
            AppendCurl(heading, HookLength * hook, 2.5f, -_side);
        }
    }

    private void AppendCurl(Vector2 heading, float length, float angle, float turn)
    {
        const int Steps = 10;
        var direction = heading.Angle();
        var point = _points[_count - 1];
        for (var i = 1; i <= Steps; i++)
        {
            direction += turn * angle * 2f * i / (Steps * Steps);
            point += Vector2.FromAngle(direction) * (length / Steps);
            Add(point, false, 1f, 0f);
        }
    }

    private void ApplyWidths(int bodyCount, float retract)
    {
        Span<float> distance = stackalloc float[_count];
        for (var i = 1; i < _count; i++)
            distance[i] = distance[i - 1] + _points[i].DistanceTo(_points[i - 1]);
        var total = Mathf.Max(distance[_count - 1], 1f);
        var body = Mathf.Max(distance[bodyCount - 1], 1f);
        var tail = Mathf.Max(total - body, 1f);
        for (var i = 0; i < _count; i++)
        {
            var at = distance[i];
            var core = i < bodyCount
                ? Mathf.Lerp(28f, 15f, Mathf.Pow(at / body, 0.8f))
                : Mathf.Lerp(14f, 6f, (at - body) / tail);
            var flare = 1f + 0.5f * (1f - Mathf.SmoothStep(0f, 60f, at));
            var taper = 0.22f + 0.78f * Mathf.SmoothStep(0f, 30f, total - at);
            _emerge[i] = Mathf.SmoothStep(0f, 50f, at);
            _widths[i] *= core * flare * taper * (i < bodyCount ? 1f : 1f - 0.35f * retract);
        }
    }

    private void Add(Vector2 point, bool behind, float scale, float glow)
    {
        if (_count >= MaxPoints)
            return;
        _points[_count] = point;
        _behind[_count] = behind;
        _widths[_count] = scale;
        _glow[_count] = glow;
        _count++;
    }

    private Vector2 CoilPoint(float angle, float radius, float pitch)
    {
        var border = DanmakuArena.FrameBorderWidth;
        var axis = _frame.End.X - border * 0.5f;
        var span = pitch * CoilAngle / Mathf.Tau;
        var start = _frame.GetCenter().Y - _side * span * 0.5f;
        return new Vector2(axis + radius * Mathf.Cos(angle), start + _side * pitch * angle / Mathf.Tau);
    }

    private Vector2 Outward(Vector2 along)
    {
        var normal = along.Orthogonal();
        return normal.Y * _side >= 0f ? normal : -normal;
    }

    private void DrawLayer(Control canvas, bool behind)
    {
        if (_count < 2)
            return;
        if (!behind)
            DrawRoot(canvas);

        var start = -1;
        for (var i = 0; i <= _count; i++)
        {
            var inside = i < _count && _behind[i] == behind;
            if (inside && start < 0)
                start = Math.Max(0, i - 1);
            else if (!inside && start >= 0)
            {
                DrawRun(canvas, start, Math.Min(i, _count - 1), behind);
                start = -1;
            }
        }
        if (behind)
            return;
        DrawSpots(canvas);
        if (_rootShock > 0f)
        {
            var radius = _widths[0] * (1f + 0.9f * (1f - _rootShock));
            Blob(canvas, _points[0], Vector2.Right * (radius * 1.2f), radius,
                Shine with { A = 0.5f * _rootShock * _alpha }, Shine with { A = 0f });
        }
    }

    private void DrawRun(Control canvas, int start, int end, bool behind)
    {
        if (end <= start)
            return;
        // 轮廓和高光在根部淡出，触手才像从本体的墨里长出来，而不是钉在表面。
        Strip(canvas, start, end, 1f, 3.4f, 0f, Rim with { A = behind ? 0.45f : 0.95f }, 1.4f, false, true);
        Strip(canvas, start, end, 1f, 0f, 0f, behind ? Ink.Darkened(0.35f) : Ink, 1f, false, false);
        if (!behind)
            Strip(canvas, start, end, 0.2f, 0f, 0.22f, Shine with { A = 0.6f }, 1.4f, true, true);
    }

    private void DrawSpots(Control canvas)
    {
        if (_bodyCount <= BodySegments)
            return;
        foreach (var at in Spots)
        {
            var place = (at + (_phase > 0f ? 0.05f : 0f)) * BodySegments;
            var i = (int)place;
            var along = _points[i + 1] - _points[i];
            if (along.LengthSquared() < 0.0001f)
                continue;
            var center = _points[i].Lerp(_points[i + 1], place - i);
            var size = _widths[i] * 0.24f;
            var stretch = 1.5f + 0.9f * _tension + _glow[i];
            Blob(canvas, center, along.Normalized() * (size * stretch), size,
                Spot with { A = 0.62f * _alpha }, Spot with { A = 0f });
        }
    }

    private void Strip(Control canvas, int start, int end, float scale, float pad, float shift,
        Color color, float feather, bool lit, bool emerge)
    {
        var vertex = 0;
        var index = 0;
        var normal = Vector2.Up;
        for (var i = start; i <= end; i++)
        {
            var tangent = _points[Math.Min(i + 1, end)] - _points[Math.Max(i - 1, start)];
            if (tangent.LengthSquared() > 0.0001f)
                normal = tangent.Orthogonal().Normalized();
            var half = _widths[i] * scale * 0.5f + pad * 0.5f;
            var center = _points[i];
            if (shift != 0f)
                center += (normal.Y <= 0f ? normal : -normal) * (shift * _widths[i]);
            var alpha = color.A * _alpha * (lit ? Mathf.Clamp(0.35f + _glow[i], 0f, 1f) : 1f) * (emerge ? _emerge[i] : 1f);
            var solid = color with { A = alpha };
            var clear = color with { A = 0f };
            _vertices[vertex] = center + normal * (half + feather);
            _vertices[vertex + 1] = center + normal * half;
            _vertices[vertex + 2] = center - normal * half;
            _vertices[vertex + 3] = center - normal * (half + feather);
            _colors[vertex] = clear;
            _colors[vertex + 1] = solid;
            _colors[vertex + 2] = solid;
            _colors[vertex + 3] = clear;
            if (i > start)
            {
                for (var band = 0; band < 3; band++)
                {
                    var a = vertex - 4 + band;
                    var b = vertex + band;
                    _indices[index++] = a;
                    _indices[index++] = a + 1;
                    _indices[index++] = b;
                    _indices[index++] = a + 1;
                    _indices[index++] = b + 1;
                    _indices[index++] = b;
                }
            }
            vertex += 4;
        }
        Submit(canvas, index, vertex);
    }

    private void DrawRoot(Control canvas)
    {
        // 根部铺一团向外渐淡的墨，让触手像从本体里长出来。
        var center = _points[0];
        var radius = _widths[0] * (1.2f + 0.45f * _rootShock);
        Blob(canvas, center, Vector2.Right * (radius * 1.2f), radius, Ink with { A = 0.95f * _alpha }, Ink with { A = 0f });
    }

    private void Blob(Control canvas, Vector2 center, Vector2 major, float minor, Color inner, Color outer)
    {
        const int Sides = 16;
        var across = major.Orthogonal().Normalized() * minor;
        _vertices[0] = center;
        _colors[0] = inner;
        for (var i = 0; i < Sides; i++)
        {
            var angle = i * Mathf.Tau / Sides;
            _vertices[i + 1] = center + major * Mathf.Cos(angle) + across * Mathf.Sin(angle);
            _colors[i + 1] = outer;
            _indices[i * 3] = 0;
            _indices[i * 3 + 1] = i + 1;
            _indices[i * 3 + 2] = (i + 1) % Sides + 1;
        }
        Submit(canvas, Sides * 3, Sides + 1);
    }

    // 这一版引擎的 count 参数会越界拷贝索引，只能交出刚好等长的数组。
    private void Submit(Control canvas, int indices, int vertices)
    {
        if (indices == 0)
            return;
        RenderingServer.CanvasItemAddTriangleArray(canvas.GetCanvasItem(), _indices[..indices],
            _vertices[..vertices], _colors[..vertices]);
    }

    private static void Spring(ref float value, ref float speed, float target, float omega, float damping, float force)
    {
        speed += (omega * omega * (target - value) - 2f * damping * omega * speed + force) * Step;
        value += speed * Step;
    }

    private static Vector2 Quad(Vector2 a, Vector2 b, Vector2 c, float t) =>
        a.Lerp(b, t).Lerp(b.Lerp(c, t), t);

    private static Vector2 Cubic(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
    {
        var u = 1f - t;
        return a * (u * u * u) + b * (3f * u * u * t) + c * (3f * u * t * t) + d * (t * t * t);
    }

    private static Control AddCanvas(Control parent, string name, int z)
    {
        var canvas = new Control { Name = name, MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = z };
        parent.AddChild(canvas);
        return canvas;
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
        foreach (var canvas in new[] { _back, _front })
            if (GodotObject.IsInstanceValid(canvas))
                canvas.QueueFree();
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

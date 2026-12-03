using Godot;

namespace BBT_STR.Combat;

/// <summary>共框演出的坐标系。屏幕竖切的截面与灵魂夹紧使用同一份冻结姿态。</summary>
internal sealed class DanmakuVantomSpinFrame
{
    private const float Drag = 1.65f;
    private const float WhipImpulse = 4.3f;
    private const float EdgeWidth = 5f;
    private static readonly Color WarningColor = new(1f, 0.24f, 0.19f);
    private static readonly Rect2 BladeRegion = new(1444f, 320f, 335f, 123f);
    private readonly DanmakuArena _arena;
    private readonly Vector2 _fullSize;
    private readonly Texture2D? _blade = GD.Load<Texture2D>(DanmakuBulletAssets.VantomAtlas);
    private float _halfGap;
    private float _seamX;
    private float _flash;
    private float _cutFlash;
    private (float Top, float Bottom) _cutSpan;
    private Vector2 _markLocal;
    private Vector2 _markTangent;
    private float? _warningX;
    private float _warningProgress;
    private float _bladeTipY;
    private float _bladeOpacity;
    private Vector2[] _whip = [];
    private float _whipWidth;

    internal Node2D Node { get; }
    internal Rect2 Bounds { get; private set; }
    internal float Angle { get; private set; }
    internal float AngularSpeed { get; private set; }
    internal int CutCount { get; private set; }
    internal int WhipCount { get; private set; }
    internal bool IsCut { get; private set; }
    internal float HalfGap => _halfGap;
    internal Vector2 Center => Bounds.GetCenter();

    internal DanmakuVantomSpinFrame(DanmakuArena arena)
    {
        _arena = arena;
        Bounds = arena.BulletCoordinateBounds;
        _fullSize = Bounds.Size;
        Node = new Node2D { Name = "VantomSpinFrame", ZIndex = -1 };
        Node.Draw += Draw;
        arena.Interior.AddChild(Node);
    }

    internal void ExpandFrom(Vector2 packedSize, float progress)
    {
        var center = Center;
        var size = packedSize.Lerp(_fullSize, progress);
        Bounds = new Rect2(center - size * 0.5f, size);
        Node.QueueRedraw();
    }

    internal void Advance(float delta)
    {
        var drag = Mathf.Exp(-Drag * delta);
        Angle += AngularSpeed * (1f - drag) / Drag;
        AngularSpeed *= drag;
        _flash = Mathf.Max(0f, _flash - delta * 3.7f);
        _cutFlash = Mathf.Max(0f, _cutFlash - delta * 6f);
        _arena.ConstrainVantomSpinSouls();
        Node.QueueRedraw();
    }

    internal (Vector2 Contact, Vector2 Tangent) WhipTarget(Vector2 root)
    {
        var local = (root - Center).Rotated(-Angle);
        var normal = Mathf.Abs(local.X) > Mathf.Abs(local.Y)
            ? new Vector2(local.X >= 0f ? 1f : -1f, 0f)
            : new Vector2(0f, local.Y >= 0f ? 1f : -1f);
        var tangent = new Vector2(-normal.Y, normal.X);
        var size = Bounds.Size * 0.5f;
        var edge = normal * size - tangent * size * 0.53f;
        return (Center + edge.Rotated(Angle), tangent.Rotated(Angle));
    }

    internal void AddWhipImpulse(Vector2 contact, Vector2 tangent)
    {
        WhipCount++;
        AngularSpeed += WhipImpulse;
        _markLocal = (contact - Center).Rotated(-Angle);
        _markTangent = tangent.Rotated(-Angle);
        _flash = 1f;
        Node.QueueRedraw();
    }

    internal void DrawWhip(Vector2 root, Vector2 tip, Vector2 bend, float width, float wave)
    {
        _whipWidth = width;
        _whip = new Vector2[21];
        for (var i = 0; i < _whip.Length; i++)
        {
            var u = (float)i / (_whip.Length - 1);
            _whip[i] = root.Lerp(tip, u) + bend * (4f * u * (1f - u))
                + Vector2.Down * (Mathf.Sin(u * 10f - wave) * Mathf.Sin(u * Mathf.Pi) * 14f);
        }
        Node.QueueRedraw();
    }

    internal void HideWhip()
    {
        _whip = [];
        Node.QueueRedraw();
    }

    internal void Aim(float x, float progress, float bladeTipY, float opacity = 1f)
    {
        _warningX = x;
        _warningProgress = progress;
        _bladeTipY = bladeTipY;
        _bladeOpacity = opacity;
        Node.QueueRedraw();
    }

    internal void BeginCut(float x)
    {
        AngularSpeed = 0f;
        IsCut = true;
        CutCount++;
        _seamX = x;
        _cutSpan = CutSpan(x);
        _cutFlash = 1f;
        _warningX = null;
        Node.QueueRedraw();
    }

    internal void Spread(float gap)
    {
        foreach (var soul in _arena.Souls)
        {
            Carry(soul);
            if (soul.RightHalf is { } right)
                Carry(right);
        }
        _halfGap = gap;
        _arena.ConstrainVantomSpinSouls();
        Node.QueueRedraw();

        void Carry(DanmakuSoul soul)
        {
            if (soul.SpinFrame == this && soul.ParticipatesInDanmaku)
                soul.Node.Position += Vector2.Right * Side(soul.GetPlayableClampWorldRect().GetCenter().X) * (gap - _halfGap);
        }
    }

    internal void Join()
    {
        Spread(0f);
        IsCut = false;
        _arena.ConstrainVantomSpinSouls();
        Node.QueueRedraw();
    }

    internal Vector2 ClosedPoint(Vector2 point) => point - Vector2.Right * Side(point.X) * _halfGap;

    internal Vector2 OpenPoint(Vector2 point) => point + Vector2.Right * Side(point.X) * _halfGap;

    internal Vector2 Mirror(Vector2 point)
    {
        var local = (ClosedPoint(point) - Center).Rotated(-Angle);
        local.X = -local.X;
        return OpenPoint(Center + local.Rotated(Angle));
    }

    internal Vector2 ClampHeart(Vector2 point, Vector2 size, float previousX)
    {
        var side = Side(previousX);
        var offset = Vector2.Right * side * _halfGap;
        var cos = Mathf.Abs(Mathf.Cos(Angle));
        var sin = Mathf.Abs(Mathf.Sin(Angle));
        var inset = new Vector2(cos * size.X + sin * size.Y, sin * size.X + cos * size.Y) * 0.5f;
        var extents = (Bounds.Size * 0.5f - inset).Max(Vector2.Zero);
        var local = (point - offset - Center).Rotated(-Angle).Clamp(-extents, extents);
        var clamped = Center + local.Rotated(Angle);
        if (!IsCut)
            return clamped;

        var edgeX = _seamX + side * (size.X * 0.5f + EdgeWidth);
        if ((clamped.X - edgeX) * side >= 0f)
            return clamped + offset;
        var (top, bottom) = VerticalSpan(Corners(extents), edgeX);
        return new Vector2(edgeX, Mathf.Clamp(clamped.Y, top, bottom)) + offset;
    }

    internal (float Top, float Bottom) CutSpan(float x) => VerticalSpan(Corners(Bounds.Size * 0.5f), x);

    internal void Fade(float opacity) => Node.Modulate = Colors.White with { A = opacity };

    private void Draw()
    {
        var corners = Corners(Bounds.Size * 0.5f);
        if (IsCut)
        {
            DrawPiece(Clip(corners, -1f), -_halfGap);
            DrawPiece(Clip(corners, 1f), _halfGap);
        }
        else
        {
            DrawPiece(corners, 0f);
        }

        if (_flash > 0f && !IsCut)
        {
            var mark = Center + _markLocal.Rotated(Angle);
            var tangent = _markTangent.Rotated(Angle);
            var glow = new Color(0.84f, 1f, 0.76f, _flash);
            Node.DrawLine(mark - tangent * 24f, mark + tangent * 24f, glow, 5f, true);
            Node.DrawCircle(mark, 12f, glow with { A = _flash * 0.45f }, false, 3f, true);
        }

        if (_warningX is float x)
        {
            var (top, bottom) = CutSpan(x);
            var start = new Vector2(x, top);
            var end = new Vector2(x, bottom);
            Node.DrawLine(start, end, WarningColor with { A = 0.27f }, 28f, true);
            var pulse = 0.65f + Mathf.Sin(_warningProgress * 19f) * 0.28f;
            Node.DrawLine(start, end, WarningColor with { A = pulse }, 3f, true);
            Node.DrawLine(start + Vector2.Up * 20f, start + Vector2.Up * 10f, WarningColor, 3f, true);
            Node.DrawCircle(start + Vector2.Up * 5f, 1.8f, WarningColor);
        }

        if (_bladeOpacity > 0f)
            DrawBlade(new Vector2(_warningX ?? _seamX, _bladeTipY));

        if (_cutFlash > 0f)
        {
            var start = new Vector2(_seamX, _cutSpan.Top);
            var end = new Vector2(_seamX, _cutSpan.Bottom);
            Node.DrawLine(start, end, new Color(1f, 0.53f, 0.34f, _cutFlash * 0.48f), 15f * _cutFlash, true);
            Node.DrawLine(start, end, new Color(1f, 0.95f, 0.81f, _cutFlash), 3f, true);
            for (var i = 0; i < 10; i++)
            {
                var origin = start.Lerp(end, (i + 1f) / 11f);
                var direction = new Vector2(i % 2 == 0 ? -1f : 1f, (i % 3 - 1) * 0.4f);
                var spark = origin + direction * ((1f - _cutFlash) * (21f + i * 3f));
                Node.DrawLine(spark, spark + direction * 10f, new Color(1f, 0.81f, 0.62f, _cutFlash), 2f, true);
            }
        }

        for (var i = 1; i < _whip.Length; i++)
        {
            var width = Mathf.Lerp(_whipWidth, 2f, (float)i / _whip.Length);
            Node.DrawLine(_whip[i - 1], _whip[i], new Color(0.25f, 0.27f, 0.32f), width + 3f, true);
            Node.DrawLine(_whip[i - 1], _whip[i], new Color(0.04f, 0.035f, 0.065f), width, true);
        }
    }

    internal void RetractBlade(float tipY, float opacity)
    {
        _bladeTipY = tipY;
        _bladeOpacity = opacity;
        Node.QueueRedraw();
    }

    private float Side(float x) => x < _seamX ? -1f : 1f;

    private Vector2[] Corners(Vector2 half)
    {
        var x = Vector2.Right.Rotated(Angle) * half.X;
        var y = Vector2.Down.Rotated(Angle) * half.Y;
        var center = Center;
        return [center - x - y, center + x - y, center + x + y, center - x + y];
    }

    private Vector2[] Clip(Vector2[] polygon, float side)
    {
        var points = new List<Vector2>(5);
        var previous = polygon[^1];
        foreach (var current in polygon)
        {
            var inside = (current.X - _seamX) * side >= 0f;
            if (inside != ((previous.X - _seamX) * side >= 0f))
                points.Add(AtX(previous, current, _seamX));
            if (inside)
                points.Add(current);
            previous = current;
        }
        return points.ToArray();
    }

    private (float Top, float Bottom) VerticalSpan(Vector2[] polygon, float x)
    {
        var top = float.PositiveInfinity;
        var bottom = float.NegativeInfinity;
        var previous = polygon[^1];
        foreach (var current in polygon)
        {
            if (!Mathf.IsEqualApprox(previous.X, current.X)
                && x >= Mathf.Min(previous.X, current.X) && x <= Mathf.Max(previous.X, current.X))
            {
                var y = AtX(previous, current, x).Y;
                top = Mathf.Min(top, y);
                bottom = Mathf.Max(bottom, y);
            }
            previous = current;
        }
        return top <= bottom ? (top, bottom) : (Center.Y, Center.Y);
    }

    private static Vector2 AtX(Vector2 a, Vector2 b, float x) =>
        new(x, Mathf.Lerp(a.Y, b.Y, (x - a.X) / (b.X - a.X)));

    private void DrawPiece(Vector2[] points, float shift)
    {
        for (var i = 0; i < points.Length; i++)
            points[i].X += shift;
        Node.DrawColoredPolygon(points, DanmakuArena.FrameInteriorFill);
        for (var i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            var seam = IsCut && Mathf.IsEqualApprox(a.X, _seamX + shift)
                && Mathf.IsEqualApprox(b.X, _seamX + shift);
            var color = seam ? new Color(1f, 0.78f, 0.58f, _halfGap / 35f) : DanmakuArena.FrameGreen;
            Node.DrawLine(a, b, color, seam ? 3f : EdgeWidth, true);
        }
    }

    private void DrawBlade(Vector2 tip)
    {
        var tint = Colors.White with { A = _bladeOpacity };
        Node.DrawSetTransform(tip, Mathf.Pi * 0.5f);
        if (_blade != null)
            Node.DrawTextureRectRegion(_blade, new Rect2(-184f, 0f, 184f, 68f), BladeRegion, tint);
        else
            Node.DrawColoredPolygon([new(-181f, -18f), new(-162f, 45f), new(-50f, 36f), Vector2.Zero],
                new Color(0.78f, 0.91f, 0.57f, _bladeOpacity));
        Node.DrawSetTransform(Vector2.Zero);
    }
}

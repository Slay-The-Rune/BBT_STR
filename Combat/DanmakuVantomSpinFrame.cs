using Godot;

namespace BBT_STR.Combat;

/// <summary>共框演出的坐标系。屏幕竖切的截面与灵魂夹紧使用同一份冻结姿态。</summary>
internal sealed class DanmakuVantomSpinFrame
{
    private const float Drag = 1.65f;
    private const float WhipImpulse = 4.3f;
    private const float EdgeWidth = 5f;
    private const float SlashBlurSeconds = 0.16f;
    private const string SlashBlurShader = """
        shader_type canvas_item;
        uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;
        uniform float stretch_px;
        uniform float strength;

        void fragment() {
            vec3 color = vec3(0.0);
            for (int i = 0; i < 5; i++) {
                vec2 offset = vec2(0.0, float(i) * stretch_px * 0.25) * SCREEN_PIXEL_SIZE;
                color += texture(screen_texture, SCREEN_UV - offset).rgb * (5.0 - float(i)) / 15.0;
            }
            vec2 rim = min(UV, 1.0 - UV);
            float edge_fade = smoothstep(0.0, 0.35, rim.x) * smoothstep(0.0, 0.16, rim.y);
            COLOR = vec4(color, strength * edge_fade);
        }
        """;
    private readonly DanmakuArena _arena;
    private readonly Vector2 _fullSize;
    private readonly TextureRect _warningFlow;
    private readonly ShaderMaterial? _flowMaterial;
    private readonly BackBufferCopy _slashBlurCopy;
    private readonly ColorRect _slashBlurBand;
    private readonly ShaderMaterial _slashBlurMaterial;
    private float _halfGap;
    private float _seamX;
    private float _flash;
    private float _cutAge = -1f;
    private (float Top, float Bottom) _cutSpan;
    private Vector2 _markLocal;
    private Vector2 _markTangent;
    private float? _warningX;
    private float _warningAge;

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
        DanmakuBoxSplitterAssets.ApplyNearest(Node);
        Node.Draw += Draw;
        _warningFlow = new TextureRect
        {
            Name = "SpinCutWarningFlow",
            Texture = DanmakuBoxSplitterAssets.PxWhite10,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Rotation = Mathf.Pi * 0.5f,
            Visible = false,
        };
        if (DanmakuBoxSplitterAssets.Flow is { } flow)
        {
            _flowMaterial = new ShaderMaterial { Shader = new Shader { Code = DanmakuVantomBoxSplitHost.FlowShaderCode } };
            _flowMaterial.SetShaderParameter("flow_tex", flow);
            _warningFlow.Material = _flowMaterial;
        }
        Node.AddChild(_warningFlow);
        _slashBlurCopy = new BackBufferCopy
        {
            Name = "SpinSlashMotionBlur",
            CopyMode = BackBufferCopy.CopyModeEnum.Rect,
            ZIndex = 8,
            Visible = false,
        };
        _slashBlurMaterial = new ShaderMaterial { Shader = new Shader { Code = SlashBlurShader } };
        _slashBlurBand = new ColorRect { Material = _slashBlurMaterial, MouseFilter = Control.MouseFilterEnum.Ignore };
        _slashBlurCopy.AddChild(_slashBlurBand);
        Node.AddChild(_slashBlurCopy);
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
        if (_cutAge >= 0f)
        {
            _cutAge += delta;
            UpdateSlashBlur();
        }
        if (_warningX != null)
            _warningAge += delta;
        _arena.ConstrainVantomSpinSouls();
        Node.QueueRedraw();
    }

    internal Vector2 PickWhipFace(Vector2 root, float windupSeconds)
    {
        var hitAngle = Angle + AngularSpeed * (1f - Mathf.Exp(-Drag * windupSeconds)) / Drag;
        var local = (root - Center).Rotated(-hitAngle);
        return Mathf.Abs(local.X) > Mathf.Abs(local.Y)
            ? new Vector2(local.X >= 0f ? 1f : -1f, 0f)
            : new Vector2(0f, local.Y >= 0f ? 1f : -1f);
    }

    internal (Vector2 Contact, Vector2 Tangent) WhipTarget(Vector2 normal)
    {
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

    internal void Aim(float x)
    {
        if (_warningX != x)
            _warningAge = 0f;
        _warningX = x;
        var (top, bottom) = CutSpan(x);
        var time = Mathf.Clamp(_warningAge / 0.42f, 0f, 1f);
        var width = Mathf.Lerp(30f, 9f, 1f - Mathf.Pow(1f - time, 3f));
        _warningFlow.Size = new Vector2(Mathf.Max(1f, bottom - top), width);
        _warningFlow.PivotOffset = _warningFlow.Size * 0.5f;
        _warningFlow.Position = new Vector2(x, (top + bottom) * 0.5f) - _warningFlow.PivotOffset;
        _warningFlow.Modulate = new Color(1f, 0.08f, 0.08f, 0.5f + time * 0.5f);
        if (_flowMaterial != null)
        {
            _flowMaterial.SetShaderParameter("tint", new Color(1f, 0.08f, 0.08f, 0.5f + time * 0.5f));
            _flowMaterial.SetShaderParameter("time", _warningAge * 30f);
        }
        _warningFlow.Show();
        Node.QueueRedraw();
    }

    internal void BeginCut(float x)
    {
        AngularSpeed = 0f;
        IsCut = true;
        CutCount++;
        _seamX = x;
        _cutSpan = CutSpan(x);
        _cutAge = 0f;
        _warningX = null;
        _warningFlow.Hide();
        _slashBlurBand.Position = new Vector2(x - 93f, _cutSpan.Top - 210f);
        _slashBlurBand.Size = new Vector2(186f, _cutSpan.Bottom - _cutSpan.Top + 276f);
        _slashBlurCopy.Rect = new Rect2(_slashBlurBand.Position, _slashBlurBand.Size).Grow(56f);
        UpdateSlashBlur();
        Node.QueueRedraw();
    }

    private void UpdateSlashBlur()
    {
        _slashBlurCopy.Visible = _cutAge < SlashBlurSeconds;
        if (!_slashBlurCopy.Visible)
            return;

        var amount = 1f - Mathf.SmoothStep(0.04f, SlashBlurSeconds, _cutAge);
        _slashBlurMaterial.SetShaderParameter("strength", 0.86f * amount);
        _slashBlurMaterial.SetShaderParameter("stretch_px", (16f + 35f * amount) * Node.GetGlobalTransformWithCanvas().Y.Length());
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
        // 以屏幕上的竖直中线镜像，框的转角只参与边界限制。
        var offset = ClosedPoint(point) - Center;
        return OpenPoint(Center + new Vector2(-offset.X, offset.Y));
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
            DrawSeamFlames();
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

        if (_cutAge is >= 0f and < 0.27f)
            DrawQuickslash();
    }

    private void DrawSeamFlames()
    {
        if (_halfGap <= 0.5f)
            return;
        var frame = Mathf.FloorToInt(_cutAge * 15f);
        var big = DanmakuBoxSplitterAssets.FlameBig(frame % DanmakuBoxSplitterAssets.FlameBigFrames);
        var edge = DanmakuBoxSplitterAssets.FlameEdge(frame % DanmakuBoxSplitterAssets.FlameEdgeFrames);
        var centerY = (_cutSpan.Top + _cutSpan.Bottom) * 0.5f;
        var length = _cutSpan.Bottom - _cutSpan.Top;
        var tint = new Color(0.55f, 0.55f, 0.55f, Mathf.Clamp(_halfGap / 12f, 0f, 1f));
        DrawSide(-1f);
        DrawSide(1f);
        Node.DrawSetTransform(Vector2.Zero);

        void DrawSide(float side)
        {
            Node.DrawSetTransform(new Vector2(_seamX + side * _halfGap, centerY), -side * Mathf.Pi * 0.5f);
            if (big != null)
            {
                var height = big.GetHeight() * 1.7f;
                Node.DrawTextureRect(big, new Rect2(-length * 0.5f, -height, length, height), false, tint);
            }
            if (edge != null)
                Node.DrawTextureRect(edge, new Rect2(-length * 0.5f, -4f, length, 8f), false, tint);
        }
    }

    private void DrawQuickslash()
    {
        var frame = Mathf.FloorToInt(_cutAge * 30f);
        var tint = Colors.White with { A = 1f - Mathf.SmoothStep(0.10f, 0.27f, _cutAge) };
        var length = _cutSpan.Bottom - _cutSpan.Top;
        var center = new Vector2(_seamX, (_cutSpan.Top + _cutSpan.Bottom) * 0.5f);
        Node.DrawSetTransform(center, Mathf.Pi * 0.5f);
        DrawPass(DanmakuBoxSplitterAssets.Quickslash(frame), length + 55f, 2f);
        DrawPass(DanmakuBoxSplitterAssets.QuickslashUpper(frame), length, 1.6f);
        if (DanmakuBoxSplitterAssets.SlashMark is { } mark)
        {
            for (var i = 0; i < 8; i++)
            {
                var side = i % 2 == 0 ? -1f : 1f;
                var travel = 20f + _cutAge * (175f + i * 26f);
                var offset = new Vector2(side * (length * 0.48f + travel), (i / 2 - 1.5f) * travel * 0.15f);
                Node.DrawTextureRect(mark, new Rect2(offset, new Vector2(26f - _cutAge * 55f, 3f)), false, tint);
            }
        }
        Node.DrawSetTransform(Vector2.Zero);

        void DrawPass(Texture2D? texture, float width, float heightScale)
        {
            if (texture == null)
                return;
            var size = new Vector2(width, texture.GetHeight() * heightScale);
            Node.DrawTextureRect(texture, new Rect2(-size * 0.5f, size), false, tint);
        }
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
            if (!seam)
                Node.DrawLine(a, b, DanmakuArena.FrameGreen, EdgeWidth, true);
        }
    }
}

using Godot;

namespace BBT_STR.Combat;

/// <summary>Draw in field coordinates, above the monochrome screen pass. All state used
/// by Draw is captured during the simulation step, including in the editor viewport.</summary>
internal sealed partial class CyanView : IDisposable
{
    private static readonly Color Ice = new("62fff8"), Snow = new("e4ffff"), Sea = new("009aaf"),
        Night = new("04131e"), Alarm = new("ff9c61");
    private static readonly Lazy<Font> Type = new(Events.ProphecyTypography.Create);
    private static readonly Lazy<GradientTexture2D> Light = new(() => new GradientTexture2D
    {
        Width = 96, Height = 96,
        Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = Vector2.One / 2, FillTo = new(1, 0.5f),
        Gradient = new Gradient
        {
            Offsets = [0, 0.22f, 0.55f, 1],
            Colors = [Colors.White, new Color(1, 1, 1, 0.67f), new Color(1, 1, 1, 0.18f), new Color(1, 1, 1, 0)],
        },
    });
    private readonly Node2D _art = new()
    {
        Name = "CyanKnife", ZAsRelative = false, ZIndex = 192,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest, ProcessMode = Node.ProcessModeEnum.Always,
    };
    private readonly DanmakuBulletField _field;
    private readonly Texture2D? _heart = DanmakuCyanSoulAssets.HeartForCharges(1);
    private readonly bool _practice = SoulSimulation.IsPractice;
    private readonly Vector2 _size;
    private readonly List<Rect2> _danger = [];
    private readonly List<StrikeFx> _cuts = [];
    private Vector2? _soul;
    private float _scale = 1;
    private CyanTarget? _target;
    private CyanLink[] _path = [];
    private Vector2 _direction = Vector2.Up;
    private Vector2 _bladeOffset, _chargesAxis = Vector2.Down;
    private float _age, _intro, _time, _angle = -Mathf.Pi / 2, _pop, _refused, _swing;
    private float _thaw = -1;
    private int _knives, _lastChain;
    private readonly CyanHint _hint = new();
    private bool _disposed;

    internal CyanView(DanmakuArena arena)
    {
        _field = arena.BulletField;
        _size = _field.PlayableBounds.Size;
        _art.Draw += Draw;
        _field.Node.AddChild(_art);
    }

    internal void Tick(float dt, bool blocked, float intro, float remaining, Vector2? center,
        CyanBlade blade, CyanCuts cuts, List<Rect2> hazards)
    {
        _art.Visible = !blocked;
        _soul = center;
        _scale = 1 - (SoulSimulation.Practice?.Soul ?? SoulSimulation.CurrentArena?.LocalSoul)?.ArenaShrinkFraction ?? 1;
        _intro = intro;
        _time = remaining;
        _knives = cuts.Knives;
        _target = blade.Target;
        _path = blade.Preview;
        _direction = blade.Direction;
        _danger.Clear();
        _danger.AddRange(hazards);
        if (center is { } position)
        {
            var aim = blade.Aiming ? _direction.Angle() :
                _target is { } dot ? (dot.Center - position).Angle() : -1.1f;
            _angle = Mathf.LerpAngle(_angle, aim, 1 - Mathf.Exp(-dt * 38));
            PlaceKnives(position, cuts.Choices);
        }
        var teach = !_practice && _field.CyanLesson && _knives == CyanChain.Blades && center != null
            && cuts.Choices.Count > 0 && intro > 0.65f;
        var release = blade.Aiming && (_direction.Y < -0.9f || _path.Length >= 4 || _time < 0.24f);
        _hint.Set(!teach ? null : _target == null ? "near" : release ? "release" : "aim");
        Advance(dt);
    }

    internal void Strike(CyanCutMessage cut, bool local)
    {
        if (_disposed) return;
        _cuts.Add(new StrikeFx(cut));
        DanmakuTimeStopSounds.Cut();
        if (cut.Path.Length == 1) DanmakuTimeStopSounds.Hit(1, false);
        if (!local) return;
        _lastChain = cut.Path.Length;
        _pop = 0.65f;
        _swing = 0.21f;
    }

    internal void Refused() => _refused = 0.27f;

    internal void Thaw()
    {
        _thaw = 0;
        _path = [];
        _target = null;
        _hint.Set(null);
        _danger.Clear();
        _art.QueueRedraw();
    }

    internal void TickTail(float dt)
    {
        if (_disposed || _thaw < 0) return;
        _thaw += dt;
        if (_thaw >= 1.0f) Dispose();
        else Advance(dt);
    }

    private void Advance(float dt)
    {
        _pop = Mathf.Max(0, _pop - dt);
        _refused = Mathf.Max(0, _refused - dt);
        _swing = Mathf.Max(0, _swing - dt);
        _age += dt;
        foreach (var fx in _cuts) fx.Advance(dt);
        _art.QueueRedraw();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cuts.Clear();
        if (!GodotObject.IsInstanceValid(_art)) return;
        _art.Hide();
        _art.Draw -= Draw;
        _art.QueueFree();
    }

    private void Draw()
    {
        if (_disposed) return;
        if (!_practice && _thaw < 0.32f) DrawDial();
        if (_thaw < 0)
        {
            DrawFrame();
            DrawPath();
        }
        foreach (var fx in _cuts) fx.Draw(this, _thaw);
        if (_soul is not { } pos) return;
        if (_thaw < 0)
        {
            DrawClock(pos);
            DrawDanger(pos);
            _hint.Draw(_art, _size);
        }
        else if (_thaw < 0.26f)
        {
            var u = _thaw / 0.26f;
            _art.DrawArc(pos, 26 + 51 * Ease(u), 0, Mathf.Tau, 40, new Color(Ice, 0.6f * (1 - u)), 2, true);
        }
        if (_path.Length > 0 || _pop > 0) DrawCount(_path.Length > 0 ? _path.Length : _lastChain);
    }

    // Two quiet halves of a clock outside the frame. Leave the count, dialogue and
    // anything in the reachable area unobstructed. Sweep backwards at the reveal.
    private void DrawDial()
    {
        if (_size.X > 570 || _size.Y > 480) return;
        var c = _size * 0.5f;
        var scale = _thaw < 0 ? Ease(_intro) : 1 + Ease(_thaw / 0.32f) * 0.33f;
        var r = (c.Length() + 30) * scale;
        if (r < c.X + 16) return;
        var fade = _thaw < 0 ? 0.85f + 0.15f * Mathf.Cos(_age * 3.2f) : 1 - _thaw / 0.32f;
        var span = Mathf.Pi * 0.32f;
        var light = _time < 0.20f ? Alarm : Ice;
        var adjust = 1 - Mathf.Min(1,scale);
        for (var i = 0; i < 2; i++)
        {
            var side = i * Mathf.Pi;
            var spin = side - (i == 0 ? 1 : -1) * adjust * 0.8f;
            _art.DrawArc(c, r, spin - span, spin + span, 72, new Color(Ice, 0.24f * fade), 1.5f, true);
            _art.DrawArc(c, r + 18, spin - span, spin + span, 72, new Color(Sea, 0.21f * fade), 1, true);
            var end = spin + span * (2 * _time - 1);
            _art.DrawArc(c, r + 18, spin - span, end, 64, new Color(light, 0.40f * fade), 2, true);
            var head = c + Vector2.FromAngle(end) * (r + 18);
            Glow(head, 18, new Color(light, 0.32f * fade));
            Star(head, 7, 0.85f * fade);
            for (var j = 0; j <= 30; j++)
            {
                var v = Vector2.FromAngle(spin + span * (j / 15f - 1));
                var bright = j % 5 == 0;
                var ink = new Color(j / 30f <= _time ? light : Sea, (bright ? 0.55f : 0.30f) * fade);
                _art.DrawLine(c + v * (r + 4), c + v * (r + (bright ? 15 : 9)), ink, bright ? 2 : 1, true);
                if (j == 15)
                {
                    var p = c + v * (r + 32);
                    _art.DrawPolyline([p - v*7, p + v.Orthogonal()*5, p + v*7, p - v.Orthogonal()*5, p - v*7], ink, 2, true);
                    _art.DrawLine(p + v*12, p + v*44, new Color(Sea,fade*0.44f), 1);
                }
            }
        }
    }

    private void DrawFrame()
    {
        var lit = Mathf.SmoothStep(0.2f, 1, _intro);
        if (_soul is { } center)
        {
            Glow(center, 75, new Color(Sea, 0.15f));
            if (_intro < 1)
            {
                for (var i = 0; i < 24; i++)
                {
                    var axis = Vector2.FromAngle(i * Mathf.Tau / 24 + 0.25f * Ease(_intro));
                    var a = 45 + 140 * Ease(_intro);
                    var b = a + (i % 3 == 0 ? 30 : 12) * (1 - _intro);
                    _art.DrawLine(center + axis * a, center + axis * b, new Color(Snow, 1 - _intro), i % 3 == 0 ? 3 : 1, true);
                }
            }
        }
        // Corner cuts extend the regular arena border without masking the playable area.
        var side = _size + Vector2.One * 14;
        _art.DrawRect(new Rect2(-7, -7, side.X, side.Y), new Color(Sea, 0.6f * lit), false, 4);
        for (var i = 0; i < 4; i++)
        {
            var dir = new Vector2(i % 2 == 0 ? 1 : -1, i < 2 ? 1 : -1);
            var p = _size / 2 - dir * side / 2;
            var span = 14 + 34 * lit;
            _art.DrawPolyline([p + Vector2.Down * dir.Y * span, p, p + Vector2.Right * dir.X * span],
                new Color(Ice, lit), 4);
            _art.DrawRect(new Rect2(p - Vector2.One * 3, Vector2.One * 6), new Color(Snow, lit));
        }
    }

    private void DrawPath()
    {
        if (_target is not { } target || _soul is not { } soul) return;
        var pulse = 0.5f + 0.5f * Mathf.Sin(_age * 10);
        var start = target.Center;
        for (var i = 1; i < _path.Length; i++)
        {
            var hit = _path[i];
            var a = _path[hit.Parent].Target.Center;
            var b = hit.Target.Center;
            var v = (b - a).Normalized();
            var length = a.DistanceTo(b);
            if (length < 16) continue;
            var first = i == 1;
            a += v * Mathf.Min(first ? 17 : 13, length * 0.23f);
            b -= v * Mathf.Min(13, length * 0.23f);
            var end = b - v * 6;
            _art.DrawLine(a, b, new Color(Night, 0.78f), 6, true);
            if (first)
            {
                _art.DrawLine(a, b, Sea, 5, true);
                _art.DrawLine(a, end, Snow, 2.8f, true);
                var spot = a.Lerp(end, (_age * 2.2f) % 1);
                _art.DrawCircle(spot, 4, Ice);
            }
            else
            {
                var run = a.DistanceTo(end);
                for (var s = (_age * 22 % 10) - 10; s < run; s += 10)
                    if (s + 5 > 0)
                        _art.DrawLine(a + v * Mathf.Max(0, s), a + v * Mathf.Min(s + 5, run), Ice, 2.2f, true);
            }
            Arrow(b, v, first ? 11 : 8, first ? Snow : Ice);
        }
        for (var i = 1; i < _path.Length; i++)
        {
            var p = _path[i].Target.Center;
            Glow(p, 25, new Color(Ice, 0.19f));
            _art.DrawArc(p, 12, 0, Mathf.Tau, 26, Night, 5, true);
            _art.DrawArc(p, 12, 0, Mathf.Tau, 26, Ice, 2.1f, true);
            _art.DrawCircle(p, 8.5f, new Color(Ice, 0.24f));
        }
        var r = _path.Length == 0 ? 16 + 2 * pulse : 16;
        var diamond = new Vector2[] {start + Vector2.Up*r, start + Vector2.Right*r,
            start + Vector2.Down*r, start + Vector2.Left*r, start + Vector2.Up*r};
        _art.DrawPolyline(diamond, Night, 6, true);
        _art.DrawPolyline(diamond, _refused > 0 ? Alarm : Ice, 2.7f, true);
        if (_path.Length == 1)
        {
            // Show an empty direction without implying another target.
            var a = start + _direction * 18;
            var b = start + _direction * 39;
            _art.DrawLine(a, b, new Color(Ice, 0.55f), 1.5f);
            Arrow(b, _direction, 8, Ice);
        }
        if (_path.Length == 0 && soul.DistanceTo(start) > 44)
            _art.DrawDashedLine(soul.MoveToward(start, 26), start.MoveToward(soul, 18),
                new Color(Ice, 0.8f), 2, 3);
    }

    private void PlaceKnives(Vector2 p, List<CyanTarget> targets)
    {
        // Pick a clear side of the SOUL. In a ring the next relay can be exactly
        // where the blade or its two small reserve icons would normally sit.
        var forward = Vector2.FromAngle(_angle);
        var preferred = _path.Length == 0 ? forward.Rotated(1.22f) :
            new Vector2(_direction.X < -0.15f ? -1 : 1, -0.16f).Normalized();
        _chargesAxis = _target is { } selected && selected.Center.DistanceTo(p + Vector2.Down * 36) < 29
            ? Vector2.Up : Vector2.Down;
        var previous = _bladeOffset.Normalized();
        var best = float.PositiveInfinity;
        for (var i = 0; i < 8; i++)
        {
            var v = preferred.Rotated(i * Mathf.Pi/4);
            var pivot = v * 43;
            var score = -v.Dot(preferred) * 18 - v.Dot(previous) * 8;
            if (v.Dot(_chargesAxis) > 0.70f) score += 60;
            var axis = _path.Length == 0 && _target != null ? (_target.Value.Center - p - pivot).Normalized() : forward;
            foreach (var dot in targets)
            {
                var rel = dot.Center - p - pivot;
                var distance = (rel - axis * Mathf.Clamp(rel.Dot(axis), -14, 20)).Length();
                score += Mathf.Max(0, 17 - distance) * 6;
            }
            if (score >= best) continue;
            best = score;
            _bladeOffset = pivot;
        }
    }

    private void DrawClock(Vector2 p)
    {
        var lit = _time < 0.22f ? Alarm : Ice;
        var radius = 23 + 12 * (1 - Ease(_intro));
        var tip = -Mathf.Pi / 2;
        _art.DrawArc(p, radius, 0, Mathf.Tau, 64, new Color(Night, 0.9f), 4, true);
        _art.DrawArc(p, radius, tip, tip + Mathf.Tau * _time, 64, lit, 2.4f, true);
        for (var i = 0; i < 12; i++)
        {
            var v = Vector2.FromAngle(tip + i * Mathf.Tau / 12);
            var size = i % 4 == 0 ? 4 : 2;
            _art.DrawLine(p + v * (radius + 1), p + v * (radius + 1 + size),
                i / 12f < _time ? lit : Sea, 1.4f);
        }
        var mark = p + Vector2.FromAngle(tip + _time * Mathf.Tau) * radius;
        _art.DrawCircle(mark, 3, Snow);

        if (_heart != null)
        {
            var size = _heart.GetSize() * _scale;
            if (_intro < 1)
            {
                var ghost = size * (1 + _intro);
                _art.DrawTextureRect(_heart, new Rect2(p - ghost/2, ghost), false, new Color(Ice, 1 - _intro));
            }
            _art.DrawTextureRect(_heart, new Rect2(p - size/2, size), false);
        }
        for (var i = 0; i < CyanChain.Blades; i++)
        {
            var side = i == 0 ? -1 : 1;
            var origin = p + _chargesAxis * 36 + new Vector2(13 * side, 0);
            Knife(origin, _chargesAxis.Y * (-Mathf.Pi/2 + side*0.64f), 0.63f, i < _knives ? 1f : 0.14f);
        }
        if (_knives == 0) return;
        // Orbit through a full flip, then rest with the point on the selected diamond.
        var a = _angle - Mathf.Tau * (1 - Ease(_intro)) + _swing * 5;
        var blade = Vector2.FromAngle(a);
        var pivot = p + _bladeOffset;
        if (_target != null && _path.Length == 0 && _intro > 0.88f)
            a = (_target.Value.Center - pivot).Angle();
        if (_intro < 1)
        {
            var opacity = 1 - _intro;
            _art.DrawArc(p, 38, a - 1.8f, a, 24, new Color(Ice, opacity), 5, true);
            pivot = p + blade * (36 + opacity * 33);
        }
        Glow(pivot, 26, new Color(Sea,0.24f));
        Knife(pivot, a, 1, 1);
    }

    // A bevelled lilac toy blade, not a damage shape. Local +X is the point.
    private void Knife(Vector2 pivot, float angle, float scale, float alpha)
    {
        _art.DrawSetTransform(pivot, angle, Vector2.One * scale);
        Vector2[] edge = [new(-3,-4), new(11,-4), new(20,-1), new(13,3), new(5,5), new(-3,5)];
        _art.DrawLine(new(-14,0), new(-1,0), new Color(Night,alpha), 8);
        _art.DrawLine(new(-14,0), new(-1,0), new Color(Ice,alpha), 4);
        _art.DrawColoredPolygon(edge, new Color("a8a5ff") with { A = alpha });
        _art.DrawPolyline(edge, new Color(Night,alpha), 3, true);
        _art.DrawPolyline([new(-1,-3), new(11,-3), new(19,-1), new(11,3), new(3,4)],
            new Color(Snow,alpha), 2, true);
        _art.DrawLine(new(-3,-6),new(-3,6),new Color(Night,alpha),6);
        _art.DrawLine(new(-3,-6),new(-3,6),new Color(Ice,alpha),3);
        _art.DrawCircle(new(-13,0), 3, new Color(Snow,alpha));
        _art.DrawSetTransform(Vector2.Zero);
    }

    private void DrawDanger(Vector2 pos)
    {
        foreach (var rect in _danger)
        {
            var alpha = 0.74f + 0.26f * Mathf.Cos(_age * (_time < 0.3f ? 28 : 19));
            var center = rect.Size.Length() > 95 ? pos : rect.GetCenter();
            var r = Mathf.Clamp(rect.Size.Length() / 2 + 6, 16, 26);
            _art.DrawArc(center, r, 0, Mathf.Tau, 28, new Color("ff6036") with { A = alpha }, 3, true);
            for (var i = 0; i < 4; i++)
            {
                var v = Vector2.FromAngle((i + 0.5f) * Mathf.Pi / 2);
                var tip = center + v * (r + 8 * (1-alpha));
                Arrow(tip, -v, 12, Night);
                Arrow(tip, -v, 10, new Color(Alarm,alpha));
            }
        }
    }

    private void Arrow(Vector2 tip, Vector2 v, float size, Color color)
    {
        var basePoint = tip - v * size;
        var normal = v.Orthogonal() * size * 0.55f;
        _art.DrawColoredPolygon([tip, basePoint + normal, basePoint - normal], color);
    }

    private void Glow(Vector2 p, float radius, Color color) =>
        _art.DrawTextureRect(Light.Value, new Rect2(p - Vector2.One * radius, Vector2.One * (2 * radius)), false, color);

    private static float Ease(float v) => 1 - (1 - v) * (1 - v) * (1 - v);
}

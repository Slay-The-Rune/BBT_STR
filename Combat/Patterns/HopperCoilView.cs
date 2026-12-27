using Godot;
using static BBT_STR.Combat.Patterns.DanmakuHopperAntenna;

namespace BBT_STR.Combat.Patterns;

internal sealed class HopperCoilView : IDisposable
{
    internal const float WaveSeconds = .19f;
    internal readonly record struct Tug(Vector2 Point, float Age, bool Fling);
    private const int Samples = 112;
    private readonly Vector2[] _outline = new Vector2[2 * (Samples + 1)];
    private readonly Vector2[] _rim = new Vector2[2 * (Samples + 1) + 1];
    private readonly Vector2[] _path = new Vector2[HopperCoils.Segments + 1];
    private readonly Vector2[] _feeler = new Vector2[49];
    private readonly Vector2[] _curl = new Vector2[11];
    private readonly DanmakuArena _arena;
    private readonly DanmakuHopperStage _stage;
    private readonly ShaderMaterial? _skin;
    private readonly Node2D _pincer = new() { Name = "HopperCatch", ZIndex = 1 };
    private readonly Node2D _canvas = new() { Name = "HopperCoils" };
    private readonly float _width;
    private readonly Color _frame;
    private HopperCoils.Pose _pose;
    private Tug? _tug;
    private HopperCardFlight.Pose? _catcher;
    private bool _left, _right;

    internal HopperCoilView(DanmakuHopperStage stage, DanmakuArena arena)
    {
        _arena = arena;
        _stage = stage;
        _skin = Skin(stage.Actor?.Visuals.SpineBody);
        _width = arena.BulletCoordinateBounds.Size.X;
        _frame = arena.CurrentFrameColor;
        stage.Layer.AddChild(_canvas);
        stage.Layer.AddChild(_pincer);
        _canvas.Draw += Draw;
        _pincer.Draw += DrawCatch;
        arena.FrameHidden += Restore;
        arena.SetDefaultChromeVisible(false);
    }

    internal void Update(HopperCoils.Pose pose, Tug? tug, HopperCardFlight.Pose? catcher)
    {
        _pose = pose;
        _tug = tug;
        _catcher = catcher;
        SetExtended(pose.Release < 1 || tug.HasValue, catcher is { Reach: > 0 });
        _canvas.QueueRedraw();
        _pincer.QueueRedraw();
    }

    private void SetExtended(bool left, bool right)
    {
        if (GodotObject.IsInstanceValid(_skin))
        {
            if (_left != left) _skin!.SetShaderParameter("extend_left", left);
            if (_right != right) _skin!.SetShaderParameter("extend_right", right);
        }
        (_left, _right) = (left, right);
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_canvas))
        {
            _canvas.Draw -= Draw;
            _canvas.Hide();
        }
        if (GodotObject.IsInstanceValid(_pincer))
        {
            _pincer.Draw -= DrawCatch;
            _pincer.Hide();
        }
        if (DanmakuPhase.CanAccessArena) Restore();
    }

    private void Restore()
    {
        _arena.FrameHidden -= Restore;
        SetExtended(false, false);
        if (GodotObject.IsInstanceValid(_arena.Node)) _arena.SetDefaultChromeVisible(true);
    }

    // Peel the last turn off first, back over the lip. Expanding all the loops
    // with the released walls would momentarily draw a grille across the SOUL.
    private float Wound(int i) => 1 - HopperCoils.Ease(
        (_pose.Release - .36f * (_pose.Index - i) / (_pose.Index + 1)) / .24f);

    private void Draw()
    {
        if (_pose.Coils == null) return;
        // Feed the strand behind the box. Only the two rounded ends of a return
        // are exposed. A switch of side never drags a chord across the playfield.
        if (_pose.Release < 1)
        {
            if (!_tug.HasValue) DrawLead();
            for (var i = 0; i <= _pose.Index; ++i)
            {
                var wound = Wound(i);
                if (wound <= 0) continue;
                var arc = _pose.Front(i);
                var strand = _pose.At(i);
                var dir = Mathf.Sign(arc.Pitch);
                var feed = HopperCoils.Ease((_pose.Time / HopperCoils.Turn - i) / .17f);
                if (feed > 0)
                    Curl(arc.Point(0), new(-dir, 1), 1 - feed, 1);
                if (strand.Return > 0 && wound >= 1)
                    Curl(arc.Point(1), new(dir, -1), 0, strand.Return);
            }
        }

        for (var j = 0; j <= Samples; ++j)
        {
            var x = _width * j / Samples;
            var wall = _pose.Section(x);
            var k = _outline.Length - 1 - j;
            _outline[j] = new(x, wall.Top);
            _outline[k] = new(x, wall.Bottom);
            var edgeX = j == 0 ? -6 : j == Samples ? _width + 6 : x;
            _rim[j] = new(edgeX, wall.Top - 5);
            _rim[k] = new(edgeX, wall.Bottom + 5);
        }
        _rim[^1] = _rim[0];
        _canvas.DrawColoredPolygon(_outline, DanmakuArena.FrameInteriorFill);
        _canvas.DrawPolyline(_rim, _frame.Lerp(Gold, .48f * _pose.Pressure * (1 - _pose.Release)), 12, true);
        if (_tug.HasValue) DrawLead();
        if (_pose.Release >= 1) return;
        if (_pose.Fraction < .66f && _pose.Release <= 0)
            Warning();

        for (var i = 0; i <= _pose.Index; ++i)
        {
            var arc = _pose.Front(i);
            var length = Wound(i);
            if (arc.Reach == 0 || length <= 0) continue;
            for (var j = 0; j <= HopperCoils.Segments; ++j)
                _path[j] = arc.Point(length * j / HopperCoils.Segments);
            Rope(_canvas, _path, Gold.Lerp(Colors.White, .45f * _pose.Pressure), 3.2f);
            if (i != _pose.Index || arc.Reach >= 1) continue;
            var tip = _path[^1];
            var dir = (tip - _path[^2]).Normalized();
            var claw = dir.Orthogonal() * 4;
            Rope(_canvas, [tip + dir * 8 - claw, tip, tip + dir * 8 + claw], Gold, 2);
        }
    }

    private void Curl(Vector2 edge, Vector2 sign, float start, float end)
    {
        var rim = _pose.Section(Mathf.Clamp(edge.X + sign.X * 7, 0, _width));
        var depth = Mathf.Max(21, sign.Y > 0 ? rim.Top + 4 - edge.Y : edge.Y - rim.Bottom + 4);
        for (var j = 0; j < _curl.Length; ++j)
        {
            var t = Mathf.Lerp(start, end, j / (float)(_curl.Length - 1));
            _curl[j] = edge + sign * new Vector2(7 * Mathf.Sin(t * Mathf.Pi * .5f), depth * t * t);
        }
        Rope(_canvas, _curl, Gold.Darkened(.16f), 3);
    }

    private void Warning()
    {
        var plan = _pose.Current;
        var edge = _pose.Section(plan.End);
        var pulse = .65f + .3f * Mathf.Cos(_pose.Fraction * Mathf.Tau * 3);
        var x = plan.End;
        var h = edge.Bottom - edge.Top;
        var sign = plan.Left ? 1 : -1;
        var tint = new Color(Gold, pulse);
        for (var j = 0; j < 12; ++j)
        {
            var a = Mathf.Lerp(plan.Start, x, j / 12f);
            var b = Mathf.Lerp(plan.Start, x, (j + 1) / 12f);
            var left = _pose.Section(a);
            var right = _pose.Section(b);
            _canvas.DrawColoredPolygon([new(a, left.Top), new(b, right.Top),
                new(b, right.Bottom), new(a, left.Bottom)], new Color(Gold, .12f * pulse));
        }
        _canvas.DrawDashedLine(new(x, edge.Top), new(x, edge.Bottom), tint, 2, 8);
        var mid = new Vector2(x - sign * 11, edge.Top + h / 2);
        _canvas.DrawPolyline([mid + new Vector2(-sign * 10, -9), mid, mid + new Vector2(-sign * 10, 9)], tint, 4, true);
    }

    private static void Rope(Node2D canvas, Vector2[] path, Color color, float width)
    {
        canvas.DrawPolyline(path, Ink, width + 1.8f, true);
        canvas.DrawPolyline(path, color, width, true);
        for (var j = 4; j < path.Length - 1; j += 8)
        {
            canvas.DrawCircle(path[j], width * .78f, Ink);
            canvas.DrawCircle(path[j], width * .58f, Leaf);
        }
    }

    private void DrawLead()
    {
        var wall = _pose.Section(_width);
        var anchor = new Vector2(_width - 10, (wall.Top + wall.Bottom) * .5f);
        var reach = HopperCoils.Ease(_pose.Time / .15f) * (1 - HopperCoils.Ease((_pose.Release - .4f) / .6f));
        var bend = 56 + 8 * Mathf.Sin(_pose.Time * 7);
        var wave = -1f;
        if (_tug is { } tug)
        {
            // The taut strand replaces the feeding curve for the duration of a hit.
            // Do not add a separate whip for each player.
            var pull = HopperCoils.Ease((tug.Age - (tug.Fling ? WaveSeconds : 0)) / .22f);
            anchor = tug.Point.Lerp(anchor, pull);
            bend *= pull;
            if (tug.Fling) wave = tug.Age / WaveSeconds;
        }
        DrawFeeler(_canvas, false, anchor, reach, bend, wave);
    }

    private void DrawCatch()
    {
        if (!_right || _catcher is not { } card) return;
        DrawFeeler(_pincer, true, card.Grip, card.Reach, 97, -1);
        var tip = _feeler[^1];
        var dir = (tip - _feeler[^2]).Normalized();
        var claw = dir.Orthogonal() * (3 + 5 * (1 - card.Reach));
        Rope(_pincer, [tip + 9 * dir - claw, tip, tip + 9 * dir + claw], Gold, 2.4f);
    }

    private void DrawFeeler(Node2D canvas, bool right, Vector2 target, float reach, float bend, float wave)
    {
        var bounds = _arena.BulletCoordinateBounds;
        var tip = _stage.AntennaRoot(bounds, right ? "antenna_r7" : "antenna_l7");
        // When another material owns the rig, extend its live tip instead of
        // overlaying an extra strand from the head.
        var root = _skin == null ? tip : _stage.AntennaRoot(bounds, right ? "antenna_r" : "antenna_l");
        var mid = reach < 1 && _skin != null
            ? _stage.AntennaRoot(bounds, right ? "antenna_r3" : "antenna_l3") : root;
        var chord = target - root;
        var a = root + chord * .28f + Vector2.Up * bend;
        var b = target - chord * .22f + Vector2.Up * (bend * (right ? .93f : .27f));
        if (right)
        {
            a.X = root.X + 12;
            b.X = Mathf.Max(target.X + 52, root.X + 92);
        }
        for (var j = 0; j < _feeler.Length; ++j)
        {
            var t = j / (float)(_feeler.Length - 1);
            var rest = root.BezierInterpolate(mid, mid.Lerp(tip, .5f), tip, t);
            var p = rest.Lerp(root.BezierInterpolate(a, b, target, t), reach);
            var d = (t - wave) * 6;
            if (Mathf.Abs(d) < 1)
            {
                var weight = HopperCoils.Ease(8 * Mathf.Min(t, 1 - t));
                p.Y -= Mathf.Cos(d * Mathf.Pi * .5f) * 56 * (1 - d * d) * weight;
            }
            _feeler[j] = p;
        }
        Rope(canvas, _feeler, Gold, Mathf.Lerp(1.7f, 3.2f, reach));
    }
}

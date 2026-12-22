using Godot;
using static BBT_STR.Combat.Patterns.DanmakuHopperAntenna;

namespace BBT_STR.Combat.Patterns;

internal sealed class HopperCoilView : IDisposable
{
    internal const float WaveSeconds = .19f;
    private const int Samples = 112;
    private readonly Vector2[] _outline = new Vector2[2 * (Samples + 1)];
    private readonly Vector2[] _rim = new Vector2[2 * (Samples + 1) + 1];
    private readonly Vector2[] _path = new Vector2[HopperCoils.Segments + 1];
    private readonly Vector2[] _curl = new Vector2[11];
    private readonly DanmakuArena _arena;
    private readonly Node2D _canvas = new() { Name = "HopperCoils" };
    private readonly float _width;
    private readonly Color _frame;
    private HopperCoils.Pose _pose;
    private Vector2 _root;

    internal HopperCoilView(DanmakuHopperStage stage, DanmakuArena arena)
    {
        _arena = arena;
        _width = arena.BulletCoordinateBounds.Size.X;
        _frame = arena.CurrentFrameColor;
        stage.Layer.AddChild(_canvas);
        _canvas.Draw += Draw;
        arena.FrameHidden += Restore;
        arena.SetDefaultChromeVisible(false);
    }

    internal void Update(HopperCoils.Pose pose, Vector2 root)
    {
        _pose = pose;
        _root = root;
        _canvas.QueueRedraw();
    }

    public void Dispose()
    {
        if (GodotObject.IsInstanceValid(_canvas))
        {
            _canvas.Draw -= Draw;
            _canvas.Hide();
        }
        if (DanmakuPhase.CanAccessArena) Restore();
    }

    private void Restore()
    {
        _arena.FrameHidden -= Restore;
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
            var wall = _pose.Section(_width);
            var anchor = new Vector2(_width - 10, (wall.Top + wall.Bottom) * .5f);
            var chord = anchor - _root;
            var bow = new Vector2(0, -42 - 9 * Mathf.Sin(_pose.Time * 7));
            var reach = HopperCoils.Ease(_pose.Time / .12f) * (1 - HopperCoils.Ease((_pose.Release - .4f) / .6f));
            for (var j = 0; j < _path.Length; ++j)
            {
                var t = j * reach / HopperCoils.Segments;
                _path[j] = _root.BezierInterpolate(_root + chord * .35f + bow,
                    anchor - chord * .28f + bow * .25f, anchor, t);
            }
            if (reach > 0) Rope(_canvas, _path, Gold, 3);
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
        _canvas.DrawPolyline(_rim, _frame.Lerp(Gold, .48f * _pose.Pressure), 12, true);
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

    internal static void Whip(Node2D canvas, Vector2 root, Vector2 point, float age, bool fling)
    {
        var wave = age / WaveSeconds;
        var pull = HopperCoils.Ease((age - (fling ? WaveSeconds : 0)) / .22f);
        if (pull >= 1) return;
        var tip = point.Lerp(root, pull);
        var path = new Vector2[49];
        for (var j = 0; j < path.Length; ++j)
        {
            var t = j / (float)(path.Length - 1);
            var p = tip.Lerp(root, 1 - t);
            var d = (t - wave) * 6;
            if (fling && Mathf.Abs(d) < 1)
                p.Y -= Mathf.Cos(d * Mathf.Pi * .5f) * 56 * (1 - d * d);
            path[j] = p;
        }
        Rope(canvas, path, Gold.Lerp(Colors.White, .45f), 3.5f);
    }
}

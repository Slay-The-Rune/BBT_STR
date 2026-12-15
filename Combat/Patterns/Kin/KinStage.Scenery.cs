using Godot;
using static BBT_STR.Combat.Patterns.KinArt;
using static BBT_STR.Combat.Patterns.KinMotion;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KinStage
{
    private KinChase? _chase;
    private int _plannedEnd, _coastEnd;
    private float _aloneAt;
    private bool Following => _chase != null;
    private float Alone => _aloneAt < 0 ? 0 : Ease(_f, _aloneAt, _aloneAt + 13);
    private float RoadTime(float frame) => _coastEnd == _plannedEnd ? frame :
        frame + (_plannedEnd - _coastEnd) * Ease(frame, _aloneAt, _coastEnd - 12);
    private float Lap => ForestLap(RoadTime(_f), _plannedEnd);
    internal Vector2 CarryOffset(float frame) => RunOffset(RoadTime(frame), _plannedEnd, Following);

    private void CheckCarriers()
    {
        if (_aloneAt >= 0 || Present(KinRole.A) && Present(KinRole.B)) return;
        _aloneAt = _f;
        if (Present(KinRole.A)) return;
        // Thorns may cancel the whole return while the priest still has a
        // live volley. Start coasting now, not at the first vacant contact.
        // Only the camera and the runners change pace. Never retime a hit.
        var lost = _score.Beats.Find(b => b.Group.Part == KinPart.Back && b.At > _f);
        _coastEnd = lost == default ? _score.End : _score.WithdrawnEnd(lost);
    }

    private void EndChase()
    {
        if (_chase == null) return;
        if (GodotObject.IsInstanceValid(_chase.Behind)) _chase.Behind.Draw -= Roadside;
        _chase.Dispose();
        _chase = null;
    }

    private void Roadside()
    {
        if (_chase == null || _disposed) return;
        Undergrowth(_chase.Behind);
        // The far actors really pass behind the opaque arena, while both
        // carriers and the contacts stay on the player's side of the frame.
        foreach (var (role, actor) in _actors)
            if (role is KinRole.Priest or KinRole.C && actor.Showing)
                actor.Draw(_chase.Behind, actor.Current, Colors.White);
    }

    private static class Overgrowth
    {
        private const string Path = "res://images/rooms/overgrowth/overgrowth_";
        internal static readonly Texture2D Fern = GD.Load<Texture2D>(Path + "04_a_1.png");
        internal static readonly Texture2D Brush = GD.Load<Texture2D>(Path + "04_b_6.png");
        internal static readonly Texture2D Canopy = GD.Load<Texture2D>(Path + "06_b.png");
        internal static readonly Texture2D Reed = GD.Load<Texture2D>(Path + "06_b_02.png");
        internal static readonly Texture2D Bramble = GD.Load<Texture2D>(Path + "06_b_05.png");
        internal static readonly Texture2D Sprig = GD.Load<Texture2D>(Path + "04_b_13.png");
    }

    private void Undergrowth(Node2D layer)
    {
        var lap = Lap;
        var sun = Ease(lap, 0.06f, 0.22f) * (1 - Ease(lap, 0.75f, 0.96f));
        if (sun <= 0) return;
        var center = -_arena.LayoutOffset;
        // Small colonies of fireflies stay with the stone passages. The
        // larger foreground fronds cross faster, below the runners' feet.
        for (var i = 0; i < 54; i++)
        {
            var sweep = 1460 - Mathf.PosMod(lap * (4170 + 181 * (i % 5)) + i * (379 + i * 103), 2920);
            var y = 133 - Mathf.PosMod(i * (79 + i * 17) + _f * (0.31f + i % 3 * 0.16f), 515);
            var at = center + new Vector2(sweep + 12 * Mathf.Cos(_f * 0.1f + i), y);
            var glow = sun * (0.44f + 0.35f * Mathf.Sin(i * 3.7f + _f * 0.135f));
            Stamp(layer, Glow, at, new(50, 31), 0, Opacity(new Color("beea67"), glow * 0.68f));
            Stamp(layer, Glow, at, new(12 + i % 6, 9 + i % 4), -0.11f, Opacity(Sun, glow));
        }
        for (var i = 0; i < 8; i++)
        {
            var x = 1590 - Mathf.PosMod(lap * 5860 + i * 393 + 71 * (i % 3), 3180);
            var w = 91 + (i * 79 % 101);
            var pos = center + new Vector2(x, 153 - w * 0.48f);
            var face = i % 2 == 0 ? -1 : 1;
            Stamp(layer, i % 3 == 0 ? Overgrowth.Brush : Overgrowth.Fern, pos,
                new(face * w, w * 1.06f), 0.08f * Mathf.Sin(i + _f * 0.20f), Opacity(Bright, sun));
            Stamp(layer, Overgrowth.Sprig, pos + new Vector2(71 * face, w * 0.23f),
                new(face * w, w * 0.51f), -face * 0.16f, Opacity(Bright, sun));
        }
        for (var i = 0; i < 4; i++)
        {
            var x = 1920 - Mathf.PosMod(lap * 8230 + i * 943 + 379 * (i % 2), 3840);
            var height = 295 + i * 34;
            var pos = center + new Vector2(x, 658 - height * 0.50f);
            var frond = i switch { 0 => Overgrowth.Reed, 2 => Overgrowth.Bramble, _ => Overgrowth.Canopy };
            var width = height * frond.GetWidth() / frond.GetHeight();
            Stamp(layer, frond, pos, new(i == 1 ? -width : width, height),
                i * 0.17f - 0.24f, Opacity(Colors.White, sun));
        }
    }

    private void Footfalls()
    {
        var f = RoadTime(_f);
        var moving = Ease(_f, 28, 42) * (1 - Ease(f, _plannedEnd - 24, _plannedEnd - 11));
        if (moving <= 0) return;
        var brake = Pulse(f, _plannedEnd - 23, 13);
        foreach (var (role, actor) in _actors)
        {
            if (role is not (KinRole.A or KinRole.B) || !actor.Showing) continue;
            var pose = actor.Current;
            var floor = pose.Center + Vector2.Down * (pose.Scale * 212);
            Stamp(_back, Shadow, floor, new(132, 21), 0, Opacity(Colors.Black, 0.64f * moving));
            var phase = _f * 0.66f + (role == KinRole.A ? 1 : 0);
            for (var j = 0; j < 14; ++j)
            {
                var age = Mathf.PosMod(phase / Mathf.Pi + j * 0.19f, 1);
                var dust = floor + new Vector2(-33 - age * (47 + j * 7) + brake * 25,
                    -age * (1 - age) * (19 + j * 3 + brake * 73));
                var tint = Opacity(j % 3 == 0 ? Straw : LeafGold, moving * (1 - age) * (0.69f + brake * 0.31f));
                Stamp(_back, j % 3 == 0 ? Hay : Dirt, dust, j % 3 == 0 ? new(6, 17) : new(12, 8),
                    1.3f + age * (0.71f + brake * 2), tint);
            }
        }
    }

    private static readonly Vector2[] MirrorGlass =
    [
        new(-36, -54), new(10, -68), new(75, -34), new(62, 36),
        new(15, 53), new(-50, 41), new(-77, -7)
    ];

    private void Reflections(KinRig actor)
    {
        var crash = _score.Beats[^1].At;
        var age = Mathf.Max(_f - crash, 0);
        var grow = Ease(_f, 17, 41);
        var tint = grow * (1 - Ease(age, 6, 17));
        if (tint <= 0) return;
        var origin = actor.Current;
        var close = Ease(_f, crash - 15, crash);
        var c = new Vector2(0, -266 + 31 * close);
        for (var side = -1; side <= 1; side += 2)
        {
            var center = c + new Vector2(side * (123 - close * 62), 9 * Mathf.Sin(_f * 0.22f + side));
            var angle = -side * (0.11f + 0.16f * Mathf.Cos(_f * 0.13f));
            var mirror = origin with { Scale = 0.168f, Right = side < 0, Tilt = origin.Tilt + angle };
            var root = new Vector2(20 * side, 3);
            Stamp(_back, Glow, center, new(225, 164), angle, Opacity(Flame, tint * 0.36f));
            for (var i = 0; i < MirrorGlass.Length; ++i)
            {
                var a = MirrorGlass[i];
                var b = MirrorGlass[(i + 1) % MirrorGlass.Length];
                var direction = (a + b).Normalized();
                var separate = (1 - grow) * 42 + age * (5 + i * 0.86f);
                var p = center + direction * separate + Vector2.Down * (age * age * 0.26f);
                var rot = angle + (i % 2 == 0 ? 1 : -1) * age * 0.072f;
                var x = p + root.Rotated(rot);
                var y = p + a.Rotated(rot);
                var z = p + b.Rotated(rot);
                var shine = Pulse(_f, 36 + (i + 1) * 0.87f, 7) + Pulse(_f, crash - 4, 5);
                _back.DrawColoredPolygon([x, y, z], Opacity(new Color("639b91"), (0.21f + 0.28f * shine) * tint));
                actor.Shard(_back, mirror, [root, a, b], [x, y, z],
                    Opacity(new Color(0.89f, 1.25f, 1.29f), 0.86f * tint));
                _back.DrawLine(y, z, Opacity(i % 2 == 0 ? Ice : Flame, (0.47f + shine * 0.42f) * tint), 2);
                if (_f >= crash - 3) _back.DrawLine(x, y, Opacity(Bright, tint * 0.86f), 1.5f);
                if ((i & 1) == 0)
                    Stamp(_back, Flash, y, Vector2.One * (10 + shine * 21), _f * 0.18f, Opacity(Bright, tint));
            }
            if (age is > 0 and < 5)
                Stamp(_back, Burst, center, new(170, 136), angle, Opacity(Ice, 1 - age / 5));
        }
    }
}

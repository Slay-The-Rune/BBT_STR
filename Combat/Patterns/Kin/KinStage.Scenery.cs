using Godot;
using static BBT_STR.Combat.Patterns.KinArt;
using static BBT_STR.Combat.Patterns.KinMotion;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KinStage
{
    private Node2D? _scenery;
    private static class Forest
    {
        private const string Path = "res://images/rooms/overgrowth/overgrowth_";
        internal static readonly Texture2D Arch = GD.Load<Texture2D>(Path + "04_a.png");
        internal static readonly Texture2D Fern = GD.Load<Texture2D>(Path + "04_a_1.png");
        internal static readonly Texture2D Skyline = GD.Load<Texture2D>(Path + "02_a.png");
        // These are room paintings. The painter intentionally cropped the walls
        // at the top of the screen. Soften only the cut edges as they pass by,
        // keeping the silhouette, ground contact and little fires intact.
        internal static readonly Shader Horizon = new()
        {
            Code = """
                shader_type canvas_item;
                void fragment() {
                    float edge = min(min(UV.x, 1.0 - UV.x), 0.55 * UV.y);
                    COLOR.a *= smoothstep(0.0, 0.09, edge);
                }
                """
        };
    }

    private void RunScenery()
    {
        if (_shot != Shot.Play || _score.Id != 86)
        {
            _scenery?.Hide();
            return;
        }
        if (_scenery == null)
        {
            _scenery = new Node2D
            {
                Name = "KinOvergrowth",
                Material = new ShaderMaterial { Shader = Forest.Horizon }
            };
            _arena.Node.AddChild(_scenery);
            _arena.Node.MoveChild(_scenery, 0);
            _scenery.Draw += PassingTrees;
        }
        _scenery.Position = _arena.Interior.Position + _back.Position;
        _scenery.QueueRedraw();
    }

    private void PassingTrees()
    {
        if (_disposed || _scenery == null) return;
        var alpha = Ease(_f, 10, 31) * (1 - Ease(_f, _score.End - 38, _score.End - 14));
        if (alpha <= 0) return;
        var time = _f + (_f - 7) * Ease(_f, 6, 25) * 0.18f;
        // Draw only on the layer behind the box. Both the scroll and visual
        // braking have stopped when the actual actor nodes become visible again.
        var skyline = Forest.Skyline;
        var ruins = Forest.Arch;
        for (var i = 0; i < 3; ++i)
        {
            // Overlap by the width of the feather so the cut doesn't show at the tile boundary.
            var x = 2100 - Mathf.PosMod(time * 7 + i * 1400, 4200);
            _scenery.DrawTextureRectRegion(skyline, new Rect2(x - 770, -318, 1540, 432),
                new Rect2(0, 0, 2048, 575), Opacity(new Color(1.09f, 1.2f, 1.14f), alpha * 0.39f));
        }
        for (var i = 0; i < 5; ++i)
        {
            var x = 1750 - Mathf.PosMod(time * 17 + i * 700, 3500);
            var edge = 1 - Ease(Math.Abs(x), 584, 1113);
            _scenery.DrawTextureRectRegion(ruins, new Rect2(x - 266, -364, 532, 504),
                new Rect2(860, 0, 604, 572), Opacity(new Color(1.27f, 1.35f, 1.16f), edge * alpha * 0.67f));
            var fern = 1300 - Mathf.PosMod(time * 28 + i * 520, 2600);
            var growth = new Vector2(120 + i * 28, 92 + i % 3 * 47);
            Stamp(_scenery, Forest.Fern, new Vector2(fern, 249 - growth.Y * 0.41f), growth, -0.31f,
                Opacity(new Color(1.31f, 1.23f, 1.17f), (1 - Ease(Math.Abs(fern), 453, 787)) * alpha));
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

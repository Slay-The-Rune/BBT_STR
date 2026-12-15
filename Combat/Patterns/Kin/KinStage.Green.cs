using Godot;
using static BBT_STR.Combat.Patterns.KinArt;
using static BBT_STR.Combat.Patterns.KinMotion;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KinStage
{
    private static readonly Color Bright = new(1.66f, 1.68f, 1.75f);
    private static readonly Color Sun = new(2.7f, 2.5f, 1.96f);
    private static readonly Color Ice = new(1.6f, 1.92f, 2.14f);
    private static Color Opacity(Color c, float alpha) => new(c, Mathf.Clamp(alpha, 0, 1));

    private void DrawGreen()
    {
        var first = -1;
        var last = -1;
        var beats = _score.Beats;
        for (var i = 0; i < beats.Count; ++i)
        {
            var b = beats[i];
            var left = b.At - _f;
            if (left <= 0 || !Present(b.Group.Role)) continue;
            if (left > 26) break;
            if ((_score.Id == 84 || _score.Id == 88 && b.Group.Role == KinRole.A
                || _score.Id == 66 && b.Group.Part == KinPart.Back) && _f < _score.ChooseAt) continue;
            if (first == -1) first = i;
            last = i;
        }
        if (first == -1) return;
        for (var i = last; i >= first; --i)
        {
            var beat = beats[i];
            if (!Present(beat.Group.Role)) continue;
            var depth = i - first;
            var left = beat.At - _f;
            var live = !_spent.Contains(beat.Group);
            var priority = depth switch { 0 => 1, 1 => 0.78f, _ => 0.34f };
            var alpha = priority * Ease(left, 26, 22);
            var axis = Dir(beat.Side);
            var across = axis.Orthogonal();
            var hue = !live ? Quiet : beat.Fold ? Straw : depth == 0 ? Colors.White : Shield;
            var arrival = axis * (depth > 0 && beat.Side == beats[first].Side ? 191 : 166);
            // Draw the real edge before the turn. Repeated arrivals at one edge stack outward.
            if (left <= 21)
            {
                var size = depth == 0 ? 1.16f : 0.91f;
                var color = Opacity(hue, priority);
                var tip = arrival - axis * (9 * size);
                var right = arrival + across * (12 * size) + axis * 3;
                var leftEdge = arrival - across * (12 * size) + axis * 3;
                if (depth == 0)
                {
                    var edge = axis * 174;
                    var indent = 4 * Pulse(left, 17, 4);
                    _ink.DrawColoredPolygon([edge - across * 21 + axis * 7, edge - across * 13 - axis * (5 + indent),
                        edge + across * 13 - axis * (5 + indent), edge + across * 21 + axis * 7], Colors.Black);
                    _ink.DrawColoredPolygon([leftEdge, tip - axis * indent, right], color);
                }
                else _ink.DrawPolyline([leftEdge, tip, right], color, 3);
                if (beat.Fold)
                    _ink.DrawPolyline([leftEdge + axis * 7, tip + axis * 7, right + axis * 7], color, 2);
            }

            if (beat.Fold && left > 14)
            {
                // Scattered blades turn over in sequence, leaving the middle clear.
                for (var j = 0; j < 13; j++)
                {
                    var distance = 14 + j * (left - 14) / 13;
                    var leaf = Projectile(beat, beat.At - distance);
                    Stamp(_ink, Hay, leaf, new(5, 12), leaf.Angle() + j * 0.23f,
                        Opacity(Sun, 0.56f * alpha));
                }
            }

            if (beat is { Group.Part: KinPart.Slash, Last: true })
            {
                if (left <= 13)
                {
                    var v = 1 - Ramp(left, 0, 13);
                    var head = axis * (159 - 84 * v * v * v);
                    var along = axis * 53;
                    for (var k = -1; k <= 1; ++k)
                        _ink.DrawLine(head + across * (k * 26), head + along + across * (k * 31),
                            Opacity(hue, 0.32f + v * 0.4f), 2);
                    Stamp(_ink, Slash, head, new(39, 59), axis.Angle(), Opacity(hue, v));
                }
                continue;
            }

            if (left > 14) continue;
            var center = Projectile(beat, _f);
            var heading = (-axis).Angle();
            var tint = !live ? Quiet : beat.Fold ? new Color(2.1f, 1.77f, 0.64f) : Bright;
            var scale = depth == 0 ? 1 : 0.86f;
            var part = beat.Group.Part;
            if (part is KinPart.Frail or KinPart.Weak)
            {
                var wave = Mathf.Sin(_f * 0.62f + beat.At) * 0.11f;
                var stretch = part == KinPart.Weak ? 1.35f + wave : 1 + wave;
                var size = scale * (beat.Last ? 43 : 32);
                var extent = new Vector2(stretch, 1 / stretch) * size;
                var tail = Projectile(beat, _f - 2f);
                Ray(_ink, center, tail, extent.Y * 0.53f, Opacity(tint, alpha * 0.27f));
                Stamp(_ink, Ball, center, extent, heading, Opacity(tint, alpha));
                if (part == KinPart.Frail)
                    Stamp(_ink, Core, center, Vector2.One * size * 0.38f, _f * 0.11f, Opacity(Ice, alpha));
            }
            else if (part is KinPart.Slash or KinPart.Out or KinPart.Back)
            {
                var scythe = part != KinPart.Slash && (beat.Last || beat == _score.GiantHand?.Incoming);
                var size = scythe ? 50 : 38;
                for (var trail = 3; trail >= 0; --trail)
                {
                    var pose = Projectile(beat, _f - trail * 0.65f);
                    var c = Opacity(live ? (scythe ? Sun : tint) : Quiet,
                        alpha * (trail == 0 ? 1 : 0.34f - 0.08f * trail));
                    if (scythe)
                        Stamp(_ink, Hook, pose, new Vector2(0.87f, 1) * (size * scale),
                            (_f - trail) * 0.66f, c);
                    else
                        Stamp(_ink, Slash, pose, new Vector2(1.07f, 0.84f) * (size * scale), heading, c);
                }
                Stamp(_ink, Hay, center, new(10, 23), heading + 1.3f, Opacity(live ? Sun : Quiet, alpha));
            }
            else
            {
                // Once inside, the streak must follow the incoming edge. Sampling
                // the previous outside half turn draws a false diagonal on a fold.
                var trail = Projectile(beat, Mathf.Max(beat.At - 14, _f - 5));
                Ray(_ink, trail, center, 13 * scale, Opacity(tint, alpha));
                if (Theatre)
                    Stamp(_ink, Leaf, center, new Vector2(40, 16) * scale, heading, Opacity(tint, alpha));
                Stamp(_ink, Flash, center, Vector2.One * 32 * scale, _f * 0.17f, Opacity(tint, alpha));
            }

            // A sharp leading edge always points inward after a fold.
            if (left < 14 && depth == 0)
                _ink.DrawPolyline([center - axis * 12 - across * 7, center - axis * 19,
                    center - axis * 12 + across * 7], Opacity(hue, alpha), 2.5f);
        }
    }

    private void Sparks(Strike strike)
    {
        var dt = _f - strike.Beat.At;
        var axis = Dir(strike.Beat.Side);
        var heavy = strike.Beat.Group.Part == KinPart.Slash && strike.Beat.Last;
        var at = axis * (strike.Blocked ? 60 : 14);
        var heat = (strike.Live ? 1 : 0.35f) * (1 - Ease(dt, 0, heavy ? 17 : 8));
        if (heat <= 0) return;
        var shape = strike.Perfect ? Core : Flash;
        var energy = strike.Blocked ? strike.Perfect ? Ice : Colors.White : Warning;
        var scale = (heavy ? 88 : 44) * (0.65f + Mathf.Min(dt, 3) * 0.23f);
        Stamp(_ink, shape, at, Vector2.One * scale, axis.Angle() + dt * 0.22f, Opacity(energy, heat));
        var count = heavy ? 22 : 7;
        for (var k = 0; k < count; k++)
        {
            var u = MathF.Sin(k * 92.67f + strike.Beat.At);
            var speed = (heavy ? 8.5f : 4.7f) + 2.8f * Mathf.Cos(k * 13.27f);
            var velocity = axis.Rotated(1.53f * u) * speed;
            var p = at + velocity * dt + Vector2.Down * (0.26f * dt * dt);
            if ((k & 1) == 0)
                Stamp(_ink, Hay, p, new(5, 12), u * 8 + dt * 0.29f, Opacity(Sun, heat));
            else
                _ink.DrawLine(p, p - velocity * heat * 1.7f, Opacity(energy, heat), heavy ? 3 : 2);
        }
    }
}

using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private static readonly Color Slate = new("365262"), Rock = new("1b3441"), Cut = new("0b161f"), Exposed = new("8ea7a5");
    private void DrawFracture()
    {
        if (_disposed || _damageLayer is not { } layer) return;
        for (int wave = 0; wave < KnowledgeRules.Bursts; wave++)
        {
            var age = _clock - _impacts[wave];
            if (_impacts[wave] <= 0 || age < 0) continue;
            var hit = new Vector2(Center.X + (wave switch { 0 => -133, 1 => 112, 2 => -64, 3 => 58, _ => 0 }), _bar - 3);
            var flash = 1 - Ease(age / .24f);
            var progress = Ease(age / .18f);
            var origin = hit + Down * (Mathf.Sin(age * 147) * flash * 7);
            for (int j = 0; j < 5; j++)
            {
                var seed = j + wave * 11;
                var angle = -Mathf.Pi * (.085f + j * .192f);
                var axis = Dir(angle);
                float span = Mathf.Min((56 + 99 * Hash(seed, 4)) * (1 + wave * .095f), (_bar - 10) / Mathf.Max(.08f, -axis.Y));
                var p = origin;
                for (int k = 1; k <= 10 * progress; k++)
                {
                    var q = origin + axis * (span * k * .1f) + axis.Orthogonal() * (Hash(seed, k + 1) - .5f) * 13;
                    if (q.X < _fractureLeft) break;
                    var width = 4 - k * .28f;
                    Line(layer, p + Down * 1.7f, q + Down * 1.7f, A(Exposed, .77f), width + .65f);
                    Line(layer, p, q, Cut, width);
                    if (k is 3 or 6)
                    {
                        var twig = axis.Rotated(.84f * (k == 3 ? 1 : -1));
                        var tip = q + twig * 21;
                        tip.Y = Mathf.Clamp(tip.Y, 2, _bar);
                        if (tip.X >= _fractureLeft + 11)
                        {
                            Line(layer, q, tip, Cut, 1.9f);
                            Line(layer, tip, tip + axis * 11, Cut, .9f);
                        }
                    }
                    p = q;
                }
            }

            var w = (34 + wave * 7) * progress;
            if (w > 1)
            {
                var a = origin - Right * w;
                var b = origin + Right * w;
                Vector2[] rim = [a,origin+new Vector2(-w*.68f,-13*progress),origin-new Vector2(w*.15f,(17+4*wave)*progress),
                    origin+new Vector2(w*.25f,-13*progress),origin+new Vector2(w*.71f,-10*progress),b];
                layer.DrawColoredPolygon(rim, Cut);
                layer.DrawPolyline(rim, A(Exposed, .78f), 2, true);
                layer.DrawColoredPolygon([rim[1], rim[2], rim[3], origin + new Vector2(-w * .13f, -6 * progress)], Rock);
            }

            if (flash > 0)
            {
                Light(layer, origin, 192, A(Jade, .76f * flash));
                for (int i = 0; i < 15; i++)
                {
                    var v = Vector2.Down.Rotated(i * .199f - 1.42f);
                    var p = origin + v * age * 700;
                    Line(layer, p, p + v * (9 + Hash(i, 4) * 92) * flash, A(Ivory, flash), 1.8f);
                }
                Line(layer, origin - Right * 150 * flash, origin + Right * 150 * flash, A(Ivory, flash), flash * 8);
            }
            if (age > 1.17f) continue;
            for (int k = 0; k < 23 + wave * 8; k++)
            {
                var i = k + wave * 37;
                var t = age - Hash(i, 81) * .088f;
                if (t < 0) continue;
                var side = Hash(i, 20) * 2 - 1;
                var position = hit + new Vector2(side * (46 + t * 493), t * (51 - 196 * Hash(i, 13)) + t * t * 550);
                var alpha = 1 - Ease((t - .55f) / .58f);
                var r = 1 + Hash(i, 12) * 9;
                var axis = Dir(k + t * (11 + side * 7)) * r;
                if (k % 4 == 0) Star(layer, position, r * .7f, A(Gold, alpha));
                else
                {
                    var perpendicular = axis.Orthogonal();
                    var a = position + axis;
                    var b = position + perpendicular * .72f;
                    var c = position - axis * 1.17f;
                    var d = position - perpendicular * .44f;
                    layer.DrawColoredPolygon([a, b, c, d], A(k % 2 == 0 ? Rock : Slate, alpha));
                    Line(layer, b, c, A(Exposed, alpha), 1.6f);
                }
            }
        }
    }
}

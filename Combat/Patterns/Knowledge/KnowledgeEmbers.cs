using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private static readonly Color Soot = new("351b23"), LeafLight = new("85ffc2");
    private readonly string[] _mendingLabels = new string[KnowledgeWildfire.Waves];

    // Spine's shoulder and transformed wrist remain the endpoints. Interpolate
    // a separate bowed contour between them so a folded elbow cannot invert.
    private readonly Vector2[] _cordLine = new Vector2[31];
    private readonly Vector2[] _cordRidge = new Vector2[31];
    private readonly Vector2[] _thread = new Vector2[6];
    private void DrawCords()
    {
        if (_disposed || _rig == null || _cords is not { } c) return;
        float t = _wildfireTime;
        float bind = Ease((t - .05f) / .33f) * (1 - Ease((t - 15.36f) / .71f));
        if (bind < .008f) return;
        for (int i = 0; i < KnowledgeWildfire.Waves; i++)
        {
            var port = KnowledgeWildfire.Socket(i);
            int side = Math.Sign(port.X), row = Math.Sign(port.Y);
            float age = t - KnowledgeWildfire.Beat(i);
            float pulse = MathF.Exp(-Math.Abs(age - .16f) * 5.2f);
            var first = _rig.ShoulderPoints[i];
            if (first == Vector2.Zero) continue;
            var target = _rig.WristPoints[i];
            target = target.MoveToward(_sockets[i], 7 * _wildSpread);
            float stretch = (130 + row * 37 + _wildSpread * 60 + pulse * 34) * side;
            float kick = 23 * MathF.Sin(16 * age) * pulse;
            var a = first + new Vector2(stretch + side * (row <= 0 ? 96 : 26), row * 21 - 44 + kick);
            var b = target + new Vector2(stretch * .85f + 32 * side, 44 + row * 54 - kick);
            if (row < 0)
            {
                // The high pair passes behind the mantle, then sweeps around
                // the outside of the frame before turning back into the wrist.
                var under = Center + new Vector2(30 * side, -83).Rotated(_wildAngle);
                first = first.Lerp(under, _wildSpread);
                a = first + new Vector2(side * (205 + pulse * 34), 25 + kick);
                b = target + new Vector2(side * 177, -66 - kick);
            }
            for (int j = 0; j < _cordLine.Length; j++)
            {
                float u = j / 30f;
                var p = first.BezierInterpolate(a, b, target, u);
                _cordLine[j] = p;
                var n = first.BezierDerivative(a, b, target, u).Normalized().Orthogonal();
                _cordRidge[j] = p + n * (side * (2.1f + .82f * MathF.Sin(i + u * 13 + t * 1.8f)));
            }
            float weight = 13 - row;
            c.DrawPolyline(_cordLine, A(new Color("222128"), .86f * bind), weight + 3, true);
            c.DrawPolyline(_cordLine, A(new Color("53525b"), bind), weight, true);
            c.DrawPolyline(_cordRidge, A(new Color("999499"), .36f * bind), 2.2f, true);
            if (age is < -.54f or > .85f) continue;
            float flow = age < .14f ? Sat((age + .54f) / .54f) : 1 - Sat((age - .14f) / .71f);
            float bright = age < .14f ? 1 : .86f * flow;
            for (int j = 0; j < _thread.Length; j++)
                _thread[j] = first.BezierInterpolate(a, b, target, Sat(flow - (5 - j) * .039f));
            var color = age < .14f ? LeafLight : Jade;
            c.DrawPolyline(_thread, A(color, bright), 4.2f, true);
            Light(c, _thread[^1], 38, A(color, .76f * bright));
            Star(c, _thread[^1], 8, A(Ivory, bright));
        }
    }

    private void DrawEmbers()
    {
        if (_disposed || _embers == null || _sorts == null) return;
        var c = _embers;
        var origin = Center;
        float t = _wildfireTime;
        var half = new Vector2(KnowledgeWildfire.Width, KnowledgeWildfire.Height) / 2;
        float visible = Ease((t - .12f) / .32f) * (1 - Ease((t - 15.36f) / .55f));
        if (visible <= .001f) return;
        c.DrawSetTransform(origin, _wildAngle);
        if (_wildSpread > .05f)
        {
            var ext = (half + Vector2.One * 14) * _wildSpread;
            c.DrawRect(new Rect2(-ext, ext * 2), A(Gold, .63f * _wildSpread), false, 1.65f, true);
            foreach (int side in new[] { -1, 1 })
            foreach (int top in new[] { -1, 1 })
            {
                var corner = ext * new Vector2(side, top);
                var a = side * Right;
                var b = top * Down;
                for (int i = 0; i < 2; i++)
                {
                    var p = corner - (a + b) * (7 * i);
                    float len = (27 - 5 * i) * _wildSpread;
                    c.DrawPolyline([p - a * len, p, p - b * len], A(Gold, visible), i == 0 ? 3 : 4, true);
                }
                Star(c, corner, 6, A(Ivory, visible));
            }
        }
        c.DrawSetTransform(Vector2.Zero);
        for (int i = 0; i < KnowledgeWildfire.Waves; i++)
        {
            float u = t - KnowledgeWildfire.Beat(i);
            var anchor = _sockets[i];
            var socket = KnowledgeWildfire.Socket(i);
            float side = Math.Sign(socket.X);
            var axis = (side * Right).Rotated(_wildAngle);
            var tangent = Down.Rotated(_wildAngle);
            var tip = anchor + axis * 8;
            float warn = Ease((u + .52f) / .41f) * (1 - Ease(u / .13f));
            float heat = 1 - Ease(u / .29f);
            float glow = (1 - Ease((u - .04f) / .75f)) * Ease((u + .12f) / .2f);
            if (heat > .01f)
            {
                Light(c, tip, 44 + 41 * warn, A(Ember, (.43f + .38f * warn) * heat * visible));
                c.DrawCircle(tip, 12, A(Soot, visible * heat));
                c.DrawCircle(tip, 7.5f, A(Cinder, visible * heat));
                c.DrawCircle(tip, 4.2f, A(Gold, visible * heat));
                for (int j = 0; j < 17; j++)
                {
                    int n = i * 19 + j;
                    float f = Mathf.PosMod(Grain(n * 7) + t * (.95f + Grain(n + 11) * .56f), 1);
                    var p = tip + axis * (4 + 19 * f * Grain(n + 39)) - Down * f * 43;
                    Star(c, p, 1 + Grain(n * 33) * 3, A(j % 3 == 0 ? Cinder : Ember, heat * visible * (1 - f)));
                }
            }
            if (warn > .01f)
            {
                float a = Ease((u + .54f) / .54f);
                var approach = tip + axis * ((1 - a) * 134) + tangent * (32 * Mathf.Sin(a * Mathf.Pi));
                Light(c, approach, 47, A(LeafLight, warn));
                Line(c, approach, approach + axis * 22, A(LeafLight, warn), 3);
                Star(c, approach, 10, A(WhiteHeat, warn));
                c.DrawArc(tip, 16 + 34 * (1 - a), 0, Mathf.Tau, 38, A(LeafLight, warn), 2.4f, true);
            }
            if (u >= 0)
            {
                float rebuilt = Ease(u / .16f) * visible;
                Line(c, tip - tangent * 12, tip + tangent * 12, A(LeafLight, rebuilt), 5);
                Light(c, tip, 109, A(LeafLight, glow * .85f));
                Star(c, tip, 35 * glow, A(WhiteHeat, glow));
                if (u < 1.27f) CastType(c, i, u, tip, axis, tangent, half, origin);
                if (u < 1.21f && _recoveredHp[i] > 0)
                {
                    float f = Ease(u / .11f) * (1 - Ease((u - .70f) / .49f));
                    var at = tip + new Vector2(side * 107, -56 - Ease(u / 1.15f) * 49);
                    Light(c, at, 62, A(PageBlack, .9f * f));
                    Text(c, at, _mendingLabels[i], 36, A(LeafLight, f), 91, true);
                }
            }
        }
        // A final cold ember slips through the lower right fingers. It is
        // drawn in room space after the last live tick, never added to physics.
        if (t is >= 14.63f and < 15.77f)
        {
            float u = (t - 14.63f) / 1.14f;
            float bounce = u < .38f ? 65 * (u / .38f) * (u / .38f)
                : 65 - 48 * Math.Abs(MathF.Sin((u - .38f) * 9.9f)) * (1 - u);
            var p = _held + new Vector2(70 + 135 * u, 227 + bounce + 20 * u);
            float alpha = 1 - Ease((u - .74f) / .26f);
            Light(c, p, 35, A(Ember, .7f * alpha));
            c.DrawSetTransform(p, -.24f + u * 3);
            c.DrawTextureRectRegion(_sorts, new Rect2(-17, -17, 34, 34), _burnt[3], A(Colors.White, alpha));
            c.DrawSetTransform(Vector2.Zero);
        }
        float scatter = Sat((t - KnowledgeWildfire.Stop) / .73f);
        if (scatter > 0 && scatter < 1)
        {
            c.DrawSetTransform(origin, _wildAngle);
            for (int i = 0; i < 68; i++)
            {
                var pos = new Vector2((Grain(i * 79) - .5f) * 161, 244 - (1 - Mathf.Pow(1 - scatter, 3)) * Grain(i * 33) * 155);
                c.DrawCircle(pos, 1.9f * (1 - scatter), A(i % 4 == 0 ? Ember : Ivory, .64f * (1 - scatter)));
            }
            c.DrawSetTransform(Vector2.Zero);
        }
    }

    private void CastType(Node2D c, int hand, float elapsed, Vector2 p, Vector2 axis, Vector2 tangent, Vector2 half, Vector2 center)
    {
        for (int j = 0; j < 70; j++)
        {
            int id = j + hand * 71;
            float seed = Grain(id + 44);
            float u = (elapsed - .075f * Grain(id + 171)) / (.45f + Grain(id + 107) * .72f);
            if (u <= 0 || u >= 1) continue;
            float a = (Grain(id + 761) - .5f) * 3.91f + .27f * MathF.Sin(u * Mathf.Pi);
            var dir = axis * Mathf.Cos(a) + tangent * Mathf.Sin(a);
            var q = p + dir * ((32 + 132 * seed) * (1 - Mathf.Pow(1 - u, 3))) + Down * (86 * u * u - 53 * u);
            var local = (q - center).Rotated(-_wildAngle).Abs();
            if (local.X < half.X + 15 && local.Y < half.Y + 15) continue;
            float alpha = MathF.Pow(1 - u, 1.44f);
            if (j % 3 == 0)
            {
                Line(c, q, q + dir * (17 * (1 - u)), A(j % 2 == 0 ? ColdType : Gold, alpha), 1.7f);
                Star(c, q, 1 + seed * 4, A(Ember, alpha));
            }
            else
            {
                float r = (12 + seed * 19) * (1 - .42f * u);
                c.DrawSetTransform(q, a + u * 5);
                c.DrawTextureRectRegion(_sorts!, new Rect2(-r / 2, -r / 2, r, r), _cold[id % _cold.Length],
                    A(j % 4 == 0 ? WhiteHeat : ColdType, alpha));
                c.DrawSetTransform(Vector2.Zero);
            }
        }
    }
}

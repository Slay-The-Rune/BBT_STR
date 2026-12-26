using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private static readonly Color Brass = new("be7d39"), PearlWhite = new("fffce4"), Aquamarine = new("7af5da");
    private Texture2D? _imprintHeart;
    private readonly Vector2[] _lastPearl = new Vector2[8];

    private void DrawPrelude(Node2D c, KnowledgeVespers song)
    {
        for (int i = 0; i < song.Imprints; i++) DrawVerse(c, song, i);

        int previous = -1;
        foreach (var b in song.Beads)
        {
            if (previous != b.Group)
            {
                Array.Fill(_lastPearl, new Vector2(-5000, -5000));
                previous = b.Group;
            }
            var p = Mid + b.Center;
            var old = _lastPearl[b.Strand];
            float alpha = b.Light;
            bool circle = b.Group >= KnowledgeVespers.WheelBase;
            if (old.DistanceSquaredTo(p) < 34 * 34)
                Line(c, old, p, A(Gold, .44f * alpha), 1.4f);
            _lastPearl[b.Strand] = p;
            if (b.Wake != Vector2.Zero)
                Line(c, p - b.Wake, p, A(Gold, .35f * alpha), 2.4f);
            if (alpha <= .005f) continue;
            bool far = !b.Active && (Mathf.Abs(b.Center.X) > 176 || Mathf.Abs(b.Center.Y) > 176);
            var aura = far ? PearlHue(b.Group) : Gold;
            float radius = b.Radius * (.64f + .36f * alpha);
            if (b.Lip || !circle || far)
                Light(c, p, b.Lip ? 26 : 18, A(aura, (b.Lip ? .48f : .31f) * alpha));
            c.DrawCircle(p, radius + .9f, A(Brass, .97f * alpha), true, -1, true);
            c.DrawCircle(p, radius - .4f, A(far ? Gold : PearlWhite, alpha), true, -1, true);
            if (b.Lip)
            {
                c.DrawArc(p, radius + 3.8f, 0, Mathf.Tau, 22, A(far ? aura : Gold, alpha), 1.8f, true);
                Star(c, p, 13, A(PearlWhite, alpha));
                if (!circle)
                {
                    var gate = KnowledgeVespers.Choir[b.Group].From;
                    var toward = (gate is KnowledgeVespers.Gate.Top or KnowledgeVespers.Gate.Bottom ? Right : Down) *
                        ((b.Strand & 1) == 1 ? -1 : 1);
                    var tip = p + toward * 16;
                    var elbow = p + toward * 10;
                    for (int j = -1; j <= 1; j += 2)
                    {
                        var wing = elbow + toward.Orthogonal() * (j * 7);
                        Line(c, wing, tip, A(Ink, alpha), 5.2f);
                        Line(c, wing, tip, A(Aquamarine, alpha), 2.85f);
                    }
                }
            }
            else if (!circle && far) Star(c, p, 9.7f, A(Ivory, alpha));
        }
        foreach (var wisp in song.Tails)
        {
            float t = wisp.Progress;
            var dest = (wisp.Palm < 0 ? _brain : _palms[wisp.Palm]) - Corner;
            var from = Mid + wisp.From;
            var arc = Down * (wisp.Palm < 0 ? 57 : Mathf.Sign(wisp.From.Y) * 112);
            var first = from.Lerp(dest, .38f) + arc;
            var last = from.Lerp(dest, .72f) + arc * .32f;
            var tip = from.BezierInterpolate(first, last, dest, t);
            var streak = from.BezierInterpolate(first, last, dest, Sat(t - .086f));
            var color = A(Gold, (1 - t) * .79f);
            bool outside = wisp.Palm < 0 || !new Rect2(Vector2.Zero, Size).HasPoint(tip);
            Line(c, streak, tip, outside ? color : A(color, .57f), outside ? 1.6f : 1.1f);
            if (outside)
            {
                Light(c, tip, 17, color);
                Star(c, tip, 6 * (1 - t), A(Ivory, 1 - t));
            }
        }
        for (int i = 0; i < KnowledgeVespers.Irises.Length; i++)
        {
            float age = song.Time - KnowledgeVespers.Irises[i].At;
            if (age < 0 || age > 1.3f) continue;
            float r = KnowledgeVespers.Radius(age);
            if (r <= 0)
            {
                float glow = 1 - Ease((age - 1.15f) / .15f);
                Light(c, Mid, 38, A(Brass, glow));
                Star(c, Mid, 17 * glow, A(Ivory, glow));
                continue;
            }
            float strength = Ease(age / .15f) * Ease((r - 36) / 32);
            if (strength < .006f) continue;
            float theta = KnowledgeVespers.Heading(i, age);
            var dir = Dir(theta);
            float aperture = KnowledgeVespers.Irises[i].Aperture;
            float sweep = Mathf.Lerp(.32f, .49f, Sat(age));
            for (int side = -1; side <= 1; side += 2)
            {
                var outwards = side * dir;
                var center = Mid + outwards * r;
                var normal = outwards.Orthogonal() * Mathf.Min(16, r * .19f);
                var point = center + outwards * 15;
                float marker = strength * (.14f + .86f * Ease((center.DistanceTo(_memoryHeart) - 18) / 42));
                Light(c, point, 29, A(Jade, .49f * marker));
                for (int wing = -1; wing <= 1; wing += 2)
                {
                    var tail = center - normal * wing;
                    Line(c, tail, point, A(Ink, marker), 6.7f);
                    Line(c, tail, point, A(Aquamarine, marker), 3.65f);
                    // The mint afterimage runs behind each lip, outside the
                    // lethal radius. The central gold-free lane stays open.
                    float edge = theta + wing * aperture;
                    var last = Mid + side * Dir(edge) * (r + 10);
                    for (int j = 1; j <= 8; j++)
                    {
                        float f = j / 8f;
                        var next = Mid + side * Dir(edge - sweep * f) * (r + 10 + 16 * f);
                        Line(c, last, next, A(Aquamarine, .86f * strength * (1.07f - f)), 3.8f - 2 * f);
                        last = next;
                    }
                }
            }
        }
    }

    private Color PearlHue(int group)
    {
        int echo = group >= KnowledgeVespers.WheelBase
            ? (group == KnowledgeVespers.WheelBase + 2 ? 3 : 2) : KnowledgeVespers.Choir[group].Echo;
        return echo < 0 ? Gold : _echoes[echo].Light.Lerp(Ivory, .22f);
    }

    private void DrawVerse(Node2D c, KnowledgeVespers pattern, int id)
    {
        var verse = KnowledgeVespers.Verses[id];
        float age = pattern.Time - verse.At;
        if (age < 0 || age >= .9f) return;
        var stamp = pattern.Stamp(id);
        var axis = verse.Horizontal ? Right : Down;
        var center = Mid + (verse.Horizontal ? Down * stamp.Y : Right * stamp.X);
        var mark = Mid + stamp;
        float offset = (center - Mid).LengthSquared();
        float length = Mathf.Sqrt(KnowledgeVespers.Halo * KnowledgeVespers.Halo - offset);
        float focus = Sat(age / KnowledgeVespers.LockTime);
        float fade = 1 - Ease((age - .74f) / .16f);
        if (age < KnowledgeVespers.LockTime)
        {
            float rush = Sat((age - .42f) / .18f);
            var alert = Gold.Lerp(PearlWhite, .53f * rush);
            c.DrawDashedLine(center - axis * length, center + axis * length,
                A(alert, .80f + .20f * focus), 3.1f + .9f * focus, 10);
            if (rush > 0)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    var from = center + side * axis * length;
                    var runner = from.Lerp(mark, rush * rush);
                    var tail = from.Lerp(mark, Sat(rush * rush - .12f));
                    Line(c, runner, tail, A(Gold, .85f), 3.4f);
                    Light(c, runner, 41, A(Gold, .71f));
                    Star(c, runner, 14 + 5 * rush, PearlWhite);
                }
            }
            float r = 32 - 17 * focus;
            c.DrawArc(mark, r, 0, Mathf.Tau, 36, A(Gold, .92f), 2.6f, true);
            for (int j = 0; j < 4; j++)
                Star(c, mark + Dir(j * Mathf.Pi * .5f + Mathf.Pi * focus) * r, 5.7f, Ivory);
            if (_imprintHeart != null)
                c.DrawTextureRect(_imprintHeart, new Rect2(mark - Vector2.One * 12, Vector2.One * 24), false, A(Colors.White, .68f));
        }
        for (int side = -1; side <= 1; side += 2)
        {
            var tip = center + axis * (side * length);
            var draw = axis * (side * (length - 168) * focus);
            if (age < KnowledgeVespers.LockTime)
            {
                var edge = center + axis * (side * 161);
                var back = edge + axis * (side * 11);
                c.DrawColoredPolygon([back + axis.Orthogonal() * 6, edge, back - axis.Orthogonal() * 6], Ivory);
            }
            Line(c, tip, tip - draw, A(Gold, fade), 3.5f);
            Star(c, tip, 17 + 10 * focus, A(Ivory, fade));
            Light(c, tip, 37 + 32 * focus, A(Gold, fade * .85f));
        }
        if (KnowledgeVespers.Firing(age))
        {
            var a = center - axis * length;
            var b = center + axis * length;
            Line(c, a, b, A(Brass, .34f), 26);
            Line(c, a, b, Gold, KnowledgeVespers.RayHalfWidth * 2);
            Line(c, a, b, PearlWhite, 9);
            for (int j = -7; j <= 7; j++) Star(c, center + axis * (j * 23), 11, Ivory);
        }
        else if (age > .74f)
        {
            for (int j = -7; j <= 7; j++)
                Star(c, center + axis * (j * 23) + Dir(j * 7) * (1 - fade) * 19, 5 * fade, A(Gold, fade));
        }
    }
}

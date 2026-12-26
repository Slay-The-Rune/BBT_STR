using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private static readonly Color Brass = new("be7d39"), PearlWhite = new("fffce4"), Aquamarine = new("7af5da");
    private readonly Vector2[] _lastPearl = new Vector2[8];

    private void DrawPrelude(Node2D c, KnowledgeVespers song)
    {
        for (int i = 0; i < KnowledgeVespers.Guides.Length; i++) DrawGuide(c, song.Time, i);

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
            float r = KnowledgeVespers.Radius(i, age);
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
            float aperture = KnowledgeVespers.Irises[i].Aperture;
            float sweep = Mathf.Lerp(.32f, .12f, Ease((age - .38f) / .32f));
            for (int side = -1; side <= 1; side += 2)
            {
                float marker = strength * (side > 0 ? .9f : .31f);
                for (int wing = -1; wing <= 1; wing += 2)
                {
                    // The mint afterimage runs behind each lip, outside the
                    // lethal radius. The central gold-free lane stays open.
                    float edge = theta + wing * aperture;
                    var last = Mid + side * Dir(edge) * (r + 10);
                    for (int j = 1; j <= 8; j++)
                    {
                        float f = j / 8f;
                        var next = Mid + side * Dir(edge - sweep * f) * (r + 10 + 16 * f);
                        Line(c, last, next, A(Aquamarine, .86f * marker * (1.07f - f)), 3.8f - 2 * f);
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
}

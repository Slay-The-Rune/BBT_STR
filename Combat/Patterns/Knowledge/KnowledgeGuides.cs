using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private static readonly Color OpenGate = new("5cffcd"), ClosingGate = new("ff7b37");

    private void DrawGuide(Node2D c, float time, int index)
    {
        var gate = KnowledgeVespers.Guides[index];
        float age = time - gate.Show;
        float after = time - gate.Release;
        bool go = index + 1 < KnowledgeVespers.Guides.Length;
        var next = go ? KnowledgeVespers.Guides[index + 1] : gate;
        float vanish = gate.Beam ? gate.Fire + .29f : gate.Release + .37f;
        if (age < 0 || time >= (go ? Mathf.Max(next.Crossing - .18f, vanish) : vanish)) return;
        var mark = Mid + gate.Center;
        float on = Ease(age / KnowledgeVespers.FadeIn);
        float close = Ease(after / .23f);
        float ready = Ease((time - KnowledgeVespers.OpenAt(index)) / KnowledgeVespers.FillTime);
        float radius = KnowledgeVespers.GuideRadius * (1 - close);
        if (gate.Beam && time < vanish) DrawSeal(c, gate, time, mark, radius, on, ready);

        var direction = go ? (next.Center - gate.Center).Normalized() : Vector2.Up;
        if (radius > 2)
        {
            float pulse = 1 - Ease(Mathf.Abs(time - gate.Crossing) / .135f);
            if (gate.Paired)
                pulse = Mathf.Max(pulse, 1 - Ease(Mathf.Abs(time - gate.Crossing - KnowledgeVespers.Stagger) / .105f));
            var tint = OpenGate.Lerp(Ivory, pulse * .83f).Lerp(Gold, close);
            float alpha = on * (1 - close) * ready;
            float start = direction.Angle();
            float cut = go ? close * 1.94f : 0;
            float begin = start + cut, end = start + Mathf.Tau - cut;
            Light(c, mark, 62, A(Jade, (.27f + pulse * .29f) * alpha));
            c.DrawArc(mark, radius, begin, end, 56, A(Ink, .91f * alpha), 7.6f, true);
            c.DrawArc(mark, radius, begin, end, 56, A(tint, alpha), 3.9f + 1.6f * pulse, true);
            // The outer arcs contract toward the gap as the beads approach.
            float focus = Ease((time - gate.Show) / (gate.Crossing - gate.Show));
            if (after < 0)
            {
                float outer = radius + 4 + 8 * (1 - focus);
                for (int j = 0; j < 4; j++)
                {
                    float angle = j * Mathf.Pi * .5f;
                    c.DrawArc(mark, outer, angle - .30f, angle + .30f, 9, A(tint, (.42f + .43f * ready) * on), 2f, true);
                }
            }
        }
        if (!go || after <= 0 || time >= next.Crossing - .18f) return;
        float distance = (Mid + next.Center).DistanceTo(_memoryHeart);
        float strength = Ease(after / .055f) * Ease((distance - 21) / 17) *
                         Ease((next.Crossing - .18f - time) / .16f);
        if (strength < .01f) return;
        var across = direction.Orthogonal() * 8;
        for (int j = 0; j < 2; j++)
        {
            var tip = mark.Lerp(Mid + next.Center, j == 0 ? .35f : .55f);
            var heel = tip - direction * 8;
            Line(c, heel + across, tip, A(Ink, strength), 7.8f);
            Line(c, heel - across, tip, A(Ink, strength), 7.8f);
            Line(c, heel + across, tip, A(OpenGate, strength), 4.2f);
            Line(c, heel - across, tip, A(OpenGate, strength), 4.2f);
        }
    }

    private void DrawSeal(Node2D c, KnowledgeVespers.Guide gate, float time, Vector2 mark, float radius, float on, float ready)
    {
        float remaining = gate.Fire - time;
        var axis = gate.Horizontal ? Right : Down;
        var center = Mid + (gate.Horizontal ? Down * gate.Center.Y : Right * gate.Center.X);
        var length = Mathf.Sqrt(KnowledgeVespers.Halo * KnowledgeVespers.Halo - (center - Mid).LengthSquared());
        float collapse = Ease((time - gate.Release) / .065f);
        float rush = Sat((time - gate.Release) / (gate.Fire - gate.Release));
        float fade = 1 - Ease((-remaining - KnowledgeVespers.RayLife) / .15f);
        var tone = OpenGate.Lerp(ClosingGate, collapse);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            var edge = center + sign * axis * Mid.X;
            var tip = center + sign * axis * length;
            if (remaining > 0)
            {
                var stop = mark + sign * axis * (radius + 4 * (1 - collapse));
                var alert = tone.Lerp(PearlWhite, .53f * rush);
                c.DrawDashedLine(edge, stop, A(alert, (.37f + .34f * ready + .29f * collapse) * on),
                    2.65f + 1.65f * rush, 10 - 5 * rush, true, true);
                if (collapse > 0)
                {
                    var runner = edge.Lerp(mark, rush * rush);
                    var tail = edge.Lerp(mark, Sat(rush * rush - .13f));
                    Line(c, runner, tail, A(ClosingGate, .94f), 5);
                    Light(c, runner, 41, A(ClosingGate, .85f));
                    Star(c, runner, 12 + 6 * rush, PearlWhite);
                }
            }
            Line(c, tip, edge, A(tone, .78f * on * fade), 2.5f);
            Star(c, edge, 9 + 5 * rush, A(Ivory, on * fade));
            Star(c, tip, 12 + 8 * rush, A(tone, on * fade));
            Light(c, tip, 31 + 21 * rush, A(tone, .75f * on * fade));
        }
        if (gate.Firing(time))
        {
            var a = center - axis * length;
            var b = center + axis * length;
            Line(c, a, b, A(Brass, .34f), 26);
            Line(c, a, b, Gold, KnowledgeVespers.RayHalfWidth * 2);
            Line(c, a, b, PearlWhite, 9);
            for (int j = -7; j <= 7; j++) Star(c, center + axis * (j * 23), 11, Ivory);
        }
        else if (remaining < 0)
        {
            for (int j = -7; j <= 7; j++)
                Star(c, center + axis * (j * 23) + Dir(j * 7) * (1 - fade) * 19, 5 * fade, A(Gold, fade));
        }
    }
}

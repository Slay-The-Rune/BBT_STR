using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private readonly record struct CellMark(int Column, int Row, int Symbol, Vector2 At, float Weight, float Flip);
    private static readonly Lazy<CellMark[]> ScriptureCells = new(() =>
    {
        var letters = new CellMark[28 * 28];
        for (int n = 0; n < letters.Length; n++)
        {
            int i = n % 28, j = n / 28;
            char ch = j % 5 == 1 ? Signs[(i + 7 * j) % Signs.Length] : Passage[(i + 19 * j) % Passage.Length];
            letters[n] = new(i, j, Alphabet.IndexOf(ch), new Vector2((i - 13.5f) * 12, (j - 13.5f) * 12),
                Grain(n + 9823), Grain(9 * j + 5) * .97f);
        }
        return letters;
    });
    private static void DrawImpression(Node2D c, int g)
    {
        var col = WashPaint[g];
        var rim = new Vector2[128];
        var bleed = new Vector2[128];
        var origin = Block(g).GetCenter();
        const float scale = .738f;
        c.DrawSetTransform(origin, 0, Vector2.One * scale);
        for (int n = 0; n < 128; n++)
        {
            float a = Mathf.Tau * n / 128;
            float radius = 55 + 11 * MathF.Cos(3 * a + g) + 13 * MathF.Sin(5*a) + 8 * MathF.Cos(9*a) +
                20 * Grain(458 * g + 17 * n);
            rim[n] = Dir(a) * radius;
            bleed[n] = Dir(a) * (radius + 17 + 13 * MathF.Sin(9*a));
        }
        c.DrawColoredPolygon(bleed, A(col, .29f));
        c.DrawColoredPolygon(rim, A(col, .79f));
        for (int j = 0; j < 135; j++)
        {
            float d = 47 + 149 * MathF.Pow(Grain(g * 147 + j + 41), .75f);
            float a = Grain(j * 31 + g * 81) * Mathf.Tau;
            float r = 1.05f + 9 * MathF.Pow(Grain(j + 331 * g + 146), 4);
            var axis = Dir(a);
            var spot = axis * new Vector2(d, d * .89f) + Right * 29;
            if (j < 28)
            {
                var stem = axis * 31;
                var side = axis.Orthogonal() * (4.2f + r * .78f);
                c.DrawColoredPolygon([stem - side, spot, stem + side], A(j % 7 != 0 ? col : PageBlack, .84f));
            }
            if (j % 2 == 0 && d < 124) c.DrawCircle(spot, r * 1.8f, A(PageBlack, .57f));
            if (j < 46)
                for (int m = 0; m < 3; m++)
                {
                    var q = spot + Dir(a + Grain(j * 15 + m) * .7f - .35f) * (5 + Grain(54 * m + j) * 34);
                    c.DrawCircle(q, .9f + Grain(j * 31 + m) * 2.35f, A(col, .94f));
                }
            c.DrawSetTransform(origin + spot * scale, a, new Vector2(j < 32 ? 1.9f : 1.03f, .82f) * scale);
            c.DrawCircle(Vector2.Zero, r, A(j % 9 == 0 ? Parchment : col, Grain(j * 14 + g * 508) * .48f + .5f));
            c.DrawSetTransform(origin, 0, Vector2.One * scale);
        }
        c.DrawSetTransform(origin, 0, new Vector2(.75f,.77f) * scale);
        c.DrawColoredPolygon(bleed,A(PageBlack,.69f));
        c.DrawSetTransform(origin, 0, new Vector2(.4875f,.562f) * scale);
        c.DrawColoredPolygon(rim,A(col,.34f));
    }

    private void Spill(Node2D c, int g, float age, Vector2 at, float alpha)
    {
        if (_plates == null || age <= 0 || age > 3.9f || alpha < .003f) return;
        float burst = 1 - MathF.Pow(1 - Sat(age / .36f), 4);
        float wet = Ease(age / 1.76f);
        float size = burst * (1 + wet * .52f);
        if (size < .002f) return;
        float turn = g < 6 && _prayer != null ? (at - _prayer.Pens[g].Home).Angle() : -.78f;
        c.DrawSetTransform(at, turn, new Vector2(1.17f,.86f) * size);
        float fade = 1 - Ease((age - 1.11f) / 2.79f);
        c.DrawTextureRectRegion(_plates, new Rect2(-260,-260,520,520), Block(g), A(Colors.White, fade * alpha));
        c.DrawSetTransform(Vector2.Zero);
    }

    private readonly Vector2[] _wetStroke = new Vector2[19];
    private void Wash(Node2D c, KnowledgeSutra sutra, int g, float age, Vector2 at, float black)
    {
        var ink = WashPaint[g];
        if (age < 0)
        {
            float u = Ease((age + .46f) / .46f);
            Light(c, at, 31 + 57 * (1-u), A(ink, .86f * u));
            for (int j = 0; j < 12; j++)
            {
                var q = at + Dir(j * Mathf.Tau / 12 + u * .36f) * (19 + 101 * (1-u));
                Line(c, q, q.Lerp(at, .17f), A(ink, .9f * u), 2.3f);
            }
            return;
        }
        Spill(c, g, age, at, black * (g == 6 ? .87f : 1));
        float surge = Ease(age / .072f) * (1-Ease((age - .26f)/.72f));
        if (surge > .001f)
        {
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.Tau / 9 + g + age * .43f;
                c.DrawArc(at, 4 + age * 348, a, a + .46f, 10, A(ink, surge * .58f), 2.2f, true);
            }
        }
        if (age > 3.15f) return;
        // Wet, then drying. This line is sampled from the projectile itself.
        foreach (var mark in sutra.Letters)
        {
            if (mark.Round != g || mark.Nib || !mark.Pulled) continue;
            float to = mark.Erased > 0 ? mark.Erased : Math.Min(sutra.Time, mark.Last);
            float strength = black * (1-Ease((age - .8f)/2.31f)) * (1-Ease((sutra.Time - to)/.44f));
            if (strength < .01f || age < .01f) continue;
            for (int i = 0; i < _wetStroke.Length; i++)
                _wetStroke[i] = KnowledgeSutra.Ripple(mark, Mathf.Lerp(mark.Impact, to, i / 18f));
            c.DrawPolyline(_wetStroke, A(ink, .47f * strength), 7.5f, true);
            c.DrawPolyline(_wetStroke, A(EchoPaint[mark.Hue], .72f * strength), 1.65f, true);
            var end = _wetStroke[^1];
            if (age < .92f) c.DrawCircle(end, 2.5f, A(Parchment, .68f * strength));
        }
    }

    private void DrawLeaf()
    {
        if (_disposed || _prayer is not { } page || _paperField == null || _plates == null) return;
        var c = _paperField;
        float t = page.Time;
        var p = _memoryHeart - Mid;
        float age = t - Inhale;
        if (age < 0) return;
        float script = t - KnowledgeSutra.First;
        int last = Math.Min(KnowledgeSutra.Rounds - 1, (int)MathF.Floor(script / 2));
        int first = Math.Max(0, last - 2);
        float black = 1 - Ease((t - KnowledgeSutra.Hold + .53f) / .77f);
        for (int g = first; g <= last; g++)
            Wash(c, page, g, t - KnowledgeSutra.StartOf(g) - KnowledgeSutra.Strike, page.Spot(g), black);
        if (t < KnowledgeSutra.Burst) WritePage(c, page, p, first, last);
        else Wash(c, page, KnowledgeSutra.Rounds, t - KnowledgeSutra.Burst, page.BurstPoint,
            1 - Ease((t - KnowledgeSutra.Clear + .29f) / .60f));
        if (age < 1.10f)
        {
            var a = Sat(age / .9f);
            float flash = Ease(age / .085f) * (1 - Ease((age - .14f) / .64f));
            Light(c, Vector2.Zero, 198 * Ease(age / .24f), A(PageMint, flash));
            Star(c, Vector2.Zero, 53 * flash, A(PagePearl, .94f * flash));
            for (int i = 0; i < 6; i++)
            {
                float wake = Sat((a - i * .082f) * 1.7f);
                if (wake <= 0 || wake >= 1) continue;
                float r = 5 + 264 * Ease(wake);
                var color = A(i % 2 == 0 ? PageGold : PageMint, (1 - wake) * .86f);
                c.DrawArc(Vector2.Zero, r, 0, Mathf.Tau, 87, color, 1.4f + 2.8f * (1 - wake), true);
            }
        }
    }

    private void WritePage(Node2D c, KnowledgeSutra page, Vector2 p, int first, int last)
    {
        float s = Math.Max(0, page.Time - KnowledgeSutra.First);
        float age = page.Time - Inhale;
        float die = Ease((page.Time - KnowledgeSutra.Hold + .46f) / 1.16f);
        float shiver = Ease((s - 1.13f) / 5.7f) * (1-die);
        float dream = Ease((s-4.1f)/1.5f) * (1-Ease((s-10.9f)/1.8f));
        float pupil = PupilAt(s);
        float become = Ease((s - 9.83f)/1.8f);
        float scorch = 1 - Ease((page.Time - KnowledgeSutra.Hold - .23f) / .47f);
        var sink = page.Time < KnowledgeSutra.Hold ? page.Pens[^1].Position : page.BurstPoint;
        float slip = 4.5f + 1.5f * MathF.Sin(s * 4.8f);
        var cells = ScriptureCells.Value;
        for (int n = 0; n < cells.Length; n++)
        {
            ref readonly var mark = ref cells[n];
            var q = mark.At;
            float reveal = age < 1.2f ? Ease((age - q.Length() * .0024f - .04f * mark.Weight) / .39f) : 1;
            if (reveal <= .001f) continue;
            float weight = 0, stain = 0;
            for (int g = first; g <= last; g++)
            {
                float h = s - 2*g - .50f;
                if (h > 3.5f) continue;
                var v = mark.At - page.Spot(g);
                float d = Math.Max(1, v.Length());
                if (h < 0)
                {
                    q -= v * (Math.Max(0, 1 + h / .46f) * (1-Sat(d/116)) * 15 / d);
                    continue;
                }
                float f = d - h * 348;
                float force = MathF.Exp(-f*f/1300) * (1-Ease(h/.96f));
                float mottle = (1-Ease(h/3.5f)) * (1-Ease((d-26-18*mark.Weight)/138));
                float twist = MathF.Sin(h*4 + g) * mottle * 19;
                q += (v * (force*29-13*mottle) - v.Orthogonal() * twist) / d;
                weight = Math.Max(weight,force);
                stain = Math.Max(stain,mottle);
            }
            float spiral = dream * (.34f + .23f * MathF.Sin(s * 3.1f)) * (1-Ease((q.Length()-52)/174));
            q = q.Rotated(spiral);
            q.X += shiver * (13*MathF.Sin(.043f*q.Y+s*2.7f+mark.Row*.19f)+5*MathF.Cos(mark.Column*1.2f-s));
            q.Y += shiver * 11 * MathF.Cos(.052f * q.X - s * 3.1f);
            if (pupil > 0)
                q.Y += MathF.Sign(q.Y) * pupil * MathF.Sqrt(Math.Max(0, 1-q.X*q.X/(148*148))) * 58 * (1-Ease(MathF.Abs(q.Y)/150));
            var delta = q - p;
            float distance = Math.Max(1, delta.Length());
            float clear = 1-Ease((distance-21)/42);
            q += delta * (17 * clear / distance);
            if (die > 0)
            {
                float pull = Ease((die - .16f * mark.Weight) / .84f);
                q = sink + (q - sink).Rotated(2.8f * pull * pull) * (1 - pull * pull * pull);
            }
            if (Math.Abs(q.X)>181 || Math.Abs(q.Y)>181) continue;
            float alpha = (.27f+.25f*mark.Weight+.052f*weight-.16f*stain)*(1-.9f*clear)*(1-.46f*pupil)*scorch*reveal;
            int label = become > mark.Flip ? You : pupil > .7f && mark.Weight < .32f ? Eye : mark.Symbol;
            var col = stain>.44f ? n%3 == 0 ? PageGold : PagePearl : weight>.35f ? PagePearl :
                mark.Weight < .095f ? EchoPaint[0] : mark.Row % 3 == 0 ? Turquoise : Parchment;
            float size = 12.5f + 3*weight + 2*stain + dream*1.85f*(.32f+mark.Weight)*MathF.Sin(mark.Column*.46f+s);
            if (shiver > .01f && (mark.Weight > .62f || stain > .54f))
                Print(c, label, q.X+shiver*slip,q.Y-1,size,Bleed,alpha*.43f*shiver);
            Print(c,label,q.X,q.Y,size,col,alpha);
        }
    }
}

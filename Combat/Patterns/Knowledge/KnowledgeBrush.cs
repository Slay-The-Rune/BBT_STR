using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private void DrawPrelude(Node2D c, KnowledgeSutra page)
    {
        if (_plates == null || page.Time < Inhale) return;
        foreach (var mark in page.Letters)
        {
            if (mark.Nib || !mark.Pulled || page.Time > mark.Last + .27f) continue;
            if (mark.Erased >= 0)
            {
                Erasure(c, mark, (page.Time-mark.Erased)/.36f);
                continue;
            }
            if (!mark.Spent) ScatterSign(c,page,mark);
        }
        foreach (var nib in page.Pens)
            if (nib.Pulled && page.Time < nib.Last+.23f) BrushTip(c,page,nib);
        if (page.Time >= KnowledgeSutra.Hold) BreakBrush(c, page);
        // Keep the afterimage beneath the actual local hitbox.
        if (Soul == null || page.Time > KnowledgeSutra.Clear) return;
        var heart = _echoes[0].Whole;
        for (int j=7;j>0;j--)
        {
            var q=Mid+page.Trace(page.Time-j*.019f);
            var extent=heart.GetSize()*((30-j*1.35f)/heart.GetHeight());
            c.DrawTextureRect(heart,new Rect2(q-extent/2,extent),false,A(Colors.White,.125f*(1-j/8f)));
        }
        Light(c,_memoryHeart,37,A(Berry,.26f));
    }

    private void Erasure(Node2D c, KnowledgeSutra.Letter mark, float u)
    {
        if (u >= 1) return;
        var at=Mid+mark.Position;
        float fade=1-u;
        Light(c,at,51,A(PageMint,.87f*fade));
        Star(c,at,18*fade,A(PagePearl,.96f*fade));
        var stroke=Dir(-.67f)*(22+10*u);
        Line(c,at-stroke,at+stroke,A(PageMint,fade),3.8f*fade);
        for (int i=0;i<9;i++)
        {
            var dir=Dir(Grain(mark.Id+i*16)*Mathf.Tau);
            var q=at+dir*(1-fade*fade*fade)*(29+21*Grain(i));
            Line(c,q,q+dir*9*fade,A(i%3==0?PageGold:PageMint,fade),2.1f);
        }
    }

    private void ScatterSign(Node2D c, KnowledgeSutra page, KnowledgeSutra.Letter mark)
    {
        float s=page.Time;
        float alpha=1-Ease((s-mark.Last)/.24f);
        if (alpha<=.005f) return;
        var q = Mid + mark.Position;
        float age=s-mark.Born;
        float turn=Mathf.LerpAngle(KnowledgeSutra.SeatAngle(mark.Id,mark.Born)+Mathf.Pi/2,
            .27f*MathF.Sin(s*4+mark.Id),Ease(age/.44f));
        if (mark.Ignited)
        {
            var prev=mark.Position;
            for (int j=1;j<=10;j++)
            {
                var old=KnowledgeSutra.Ripple(mark,Math.Max(mark.Launch,s-.028f*j));
                if (old.DistanceSquaredTo(prev)<.005f) break;
                var shade=(11-j)*alpha;
                Line(c, Mid+old, Mid+prev, A(EchoPaint[mark.Hue],.067f*shade),5-j*.36f);
                if (j<=5) Line(c,Mid+old,Mid+prev,A(PageGold,.054f*shade),1.5f);
                prev=old;
            }
            var tangent=KnowledgeSutra.Ripple(mark,s+.005f)-KnowledgeSutra.Ripple(mark,s-.005f);
            turn=tangent.Angle()+Mathf.Pi/2;
            if (mark.Active)
            {
                c.DrawCircle(q,15.2f,A(PageBlack,.95f));
                Light(c,q,26,A(PageBrass,.54f));
                Symbol(c,mark.Symbol,q,turn,28,PageBlack);
                Symbol(c,mark.Symbol,q+new Vector2(.5f,1.2f),turn,23.4f,PageBrass);
                Symbol(c,mark.Symbol,q,turn,22.4f,PagePearl);
                return;
            }
            Symbol(c,mark.Symbol,q,turn,20,A(PageMint,.44f*alpha));
            return;
        }
        if (mark.Arming >= 0)
        {
            float heat=Ease((s-mark.Arming)/.205f);
            var from=q;
            for (int j=1;j<=6;j++)
            {
                var to=Mid+KnowledgeSutra.Ripple(mark,Math.Max(mark.Launch,s)+j*.045f);
                Line(c,from,to,A(PageBrass,(.25f+.65f*heat)*(1-j*.11f)),2.2f);
                from=to;
            }
            Light(c,q,29,A(PageBrass,.39f*heat));
            c.DrawCircle(q,14,A(PageBlack,.90f));
            Symbol(c,mark.Symbol,q,turn,22,PageMint.Lerp(PageBrass,heat));
            for (int j=0;j<3;j++)
            {
                float a=j*Mathf.Tau/3+s*.67f;
                c.DrawArc(q,17-3*heat,a,a+.59f+.73f*heat,10,A(heat>.28f?PageBrass:PageMint,.51f+.38f*heat),1.8f,true);
            }
            return;
        }
        var tail=Mid+page.Point(mark,Math.Max(mark.Born,s-.048f));
        float visibility=.48f+.46f*Ease((q.DistanceTo(_memoryHeart)-20)/32);
        Line(c,tail,q,A(WashPaint[mark.Hue],.79f*alpha),7.2f);
        Line(c,tail,q,A(EchoPaint[mark.Hue],.69f*alpha),2.2f);
        Symbol(c,mark.Symbol,q,turn,25,A(PageBlack,visibility));
        Symbol(c,mark.Symbol,q,turn,22,A(s>=mark.Impact?PageMint:PageGold,visibility));
    }

    private void BreakBrush(Node2D c, KnowledgeSutra page)
    {
        float t = page.Time;
        float age = t - KnowledgeSutra.Burst;
        if (age >= .64f) return;
        var p = Mid + page.BurstPoint;
        float arrival = Ease((t - KnowledgeSutra.Hold) / .16f);
        if (age < 0)
        {
            // The stroke no longer follows the player. Individual colour traces
            // converge on the exact point from which the sixteen marks will leave.
            float u = Sat((t - KnowledgeSutra.Hold) / (KnowledgeSutra.Burst - KnowledgeSutra.Hold));
            float heat = u * u;
            float radius = 23 + 107 * (1 - Ease(u));
            Light(c, p, 83 + 57 * u, A(WashPaint[6], .4f + .56f * u));
            for (int i = 0; i < KnowledgeSutra.BurstCount; i++)
            {
                float angle = i * Mathf.Tau / KnowledgeSutra.BurstCount + 2.4f * heat;
                var dir = Dir(angle);
                var a = p + dir * radius;
                var color = A(i % 2 == 0 ? PageGold : EchoPaint[i % 6], arrival * (.49f + .45f * u));
                c.DrawArc(p, radius, angle, angle + .26f, 6, color, 1.6f + heat * 1.9f, true);
                var start = p + Dir(angle - .31f) * (radius + 18 + 34 * Grain(i));
                Line(c, start, a, color, 1.3f + heat);
                Star(c, a, 2.6f + heat * 4, color);
            }
            float beat = .5f + .5f * MathF.Cos(u * 15 + heat * 14);
            float size = (36 + 9 * arrival + 6 * beat) * (1 - .41f * heat);
            c.DrawCircle(p, 18 + 6 * arrival, A(PageBlack, .91f));
            var pen = page.Pens[^1];
            float direction = (page.BurstPoint - page.Pen(pen, pen.Last - .045f)).Angle() + Mathf.Pi * .72f;
            Symbol(c, pen.Symbol, p, direction, size, PageBrass);
            Symbol(c, pen.Symbol, p, direction, size - 5, PageGold.Lerp(PagePearl, heat));
            Star(c, p, 19 * heat, A(PagePearl, heat));
            return;
        }
        float flash = 1 - Ease(age / .29f);
        Light(c, p, 205, A(PageGold, .94f * flash));
        Star(c, p, 65 * flash, A(PagePearl, flash));
        float surge = Ease(age / .58f);
        for (int i = 0; i < KnowledgeSutra.BurstCount; i++)
        {
            var mark = page.Letters[KnowledgeSutra.Seats + i];
            var end = Mid + mark.Position;
            var ray = (end - p).Normalized();
            float k = (1 - surge) * (.44f + Grain(i) * .52f);
            Line(c, p + ray * 7, end + ray * 52 * surge, A(EchoPaint[mark.Hue], k), 2 + 5 * flash);
            Star(c, end + ray * 59 * surge, 5 * (1 - surge), A(PageGold, k));
        }
    }

    private void BrushTip(Node2D c, KnowledgeSutra page, KnowledgeSutra.Letter nib)
    {
        float s=page.Time;
        if (nib.Round == KnowledgeSutra.Rounds - 1 && s >= KnowledgeSutra.Hold) return;
        float fade=(1-Ease((s-nib.Last)/.18f))*(nib.Spent?.16f:1);
        if (fade<=.001f) return;
        var p=Mid+nib.Position;
        float direction=(nib.Position-page.Pen(nib,s-.045f)).Angle();
        float end=Math.Min(s+KnowledgeSutra.Lag,nib.Last);
        if (s < end)
        {
            var prev=p;
            for (int j=1;j<=38;j++)
            {
                var q=Mid+page.Pen(nib,Mathf.Lerp(s,end,j/38f));
                if (q.DistanceSquaredTo(prev)>.01f)
                {
                    Line(c,prev,q,A(PageBrass,fade*.9f*(1-j/52f)),2.8f);
                    if (j%5==1) Star(c,q,3.7f,A(PageGold,fade*.91f));
                }
                prev=q;
            }
        }
        var tail=p;
        for (int j=1;j<=22;j++)
        {
            var q=Mid+page.Pen(nib,Math.Max(nib.Start,s-j*.01f));
            if (tail.DistanceSquaredTo(q)<.001f) continue;
            Line(c,q,tail,A(PageBrass,fade*.56f*(1-j/23f)),11-j*.4f);
            Line(c,q,tail,A(PageGold,fade*(1-j/23f)),3.8f-j*.15f);
            tail=q;
        }
        float turn=direction+Mathf.Pi*.72f;
        const int glyph = 0;
        c.DrawCircle(p,18,A(PageBlack,.89f*fade));
        Light(c,p,39,A(PageBrass,.78f*fade));
        Symbol(c,glyph,p,turn,40,A(PageBlack,fade));
        Symbol(c,glyph,p,turn,34,A(PageBrass,fade));
        Symbol(c,glyph,p,turn,30,A(nib.Active?PagePearl:PageGold,fade));
        Star(c,p+Dir(direction)*13,8,A(PagePearl,fade));
    }
}

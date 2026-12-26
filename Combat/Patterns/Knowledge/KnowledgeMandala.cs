using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private static readonly Lazy<Vector2[]> Petal = new(() =>
    {
        var path = new Vector2[29];
        for (int j = 0; j <= 14; j++)
        {
            float t = j / 14f;
            Vector2 root = new(163,0), tip = new(248,0);
            path[j] = root.BezierInterpolate(new(199,-6),new(222,-42),tip,t);
            path[28-j] = root.BezierInterpolate(new(199,6),new(220,42),tip,t);
        }
        return path;
    });

    private static readonly Lazy<Vector2[][]> Arches = new(() =>
    {
        var three = new Vector2[3][];
        for (int k = 0; k < 3; k++)
        {
            float w = k == 0 ? 38 : k == 1 ? 44 : 48;
            var pts = three[k] = new Vector2[28];
            pts[0] = new(-w,63);
            pts[26] = new(w,63);
            pts[27] = pts[0];
            for (int j = 0; j <= 12; j++)
            {
                float t = j / 12f;
                float x = w * (1-t*t);
                float y = Mathf.Lerp(Mathf.Lerp(-12,-51,t),Mathf.Lerp(-51,-69,t),t);
                pts[j+1] = new(-x,y);
                pts[25-j] = new(x,y);
            }
        }
        return three;
    });

    private static float WindowTurn(int g, float s) => Ease((s-2*g-1.535f)/.42f);
    private static float WindowBlink(int g, float s) => Ease((s-6.02f-g*.14f)/.28f) * (1-Ease((s-12.65f)/.49f));

    // Godot retains the local vector commands of these children. Only their
    // transforms and opacity change, even when the parent sky is redrawn.
    private readonly record struct Spark(Node2D Item, float Angle, float Distance);
    private Spark[] _sparkField = [];
    private Node2D? _ornaments, _petals, _ticks, _signs;
    private float _wheelTime, _wheelAlpha;
    private readonly Node2D[] _bands = new Node2D[Borders.Length], _windows = new Node2D[6];
    private readonly record struct Presentation(Vector2 At, float Swing, float Release, float Alpha);
    private readonly Presentation[] _presentations = new Presentation[6];

    private Presentation Carry(int g, float age)
    {
        int side = g < 3 ? -1 : 1;
        float start = .26f + .18f * (g % 3) + (side < 0 ? 0 : .065f);
        float s = age - start;
        if (s < 0) return default;
        var rest = KnowledgeSutra.Windows[g];
        if (s >= 1.95f) return new Presentation(rest, 0, 1, 1);
        float u = Sat(s / 1.05f);
        float swing = MathF.Sin(u * Mathf.Pi);
        float lift = MathF.Sin(Mathf.Pi * u) * 55;
        float plank = Ease(u);
        float settle = 1 - Ease((s - 1.04f) / .31f);
        float bounce = u < 1 ? 0 : MathF.Sin((s - 1.05f) * 21) * settle;
        // Leave a palm's breadth between the tiers until each wrist lets go.
        rest.Y += (g % 3 - 1) * 39 * (1 - Ease((s - 1.37f) / .56f));
        var from = new Vector2(side * (Screen.X * .5f + 134), rest.Y + 97);
        var at = from.Lerp(rest, plank) + new Vector2(-side * 12 * swing, -lift + 12 * bounce);
        return new Presentation(at, swing, Ease((s - 1.28f) / .62f), Ease(s / .20f));
    }

    private static void Grow(Node2D item, float amount)
    {
        item.Visible = amount > .002f;
        if (!item.Visible) return;
        item.Scale = Vector2.One * (amount + .084f * MathF.Sin(amount * Mathf.Pi));
        item.Modulate = A(Colors.White, Sat(amount * 2.8f));
    }

    private void PrepareOrnaments()
    {
        var sky = _sky!;
        _ornaments = new Node2D { Name = "Filigree", Visible = false };
        sky.AddChild(_ornaments);
        _sparkField = new Spark[226];
        for (int i = 0; i < _sparkField.Length; i++)
        {
            var dot = new Node2D();
            var size = 1 + 2.7f * Grain(i + 865);
            dot.Draw += () => Star(dot, Vector2.Zero, size, PageGold);
            _ornaments.AddChild(dot);
            _sparkField[i] = new(dot, Mathf.Tau * Grain(i + 31), 195 + Grain(i + 1) * 337);
        }

        _petals = new Node2D { Name = "Petals" };
        _petals.Draw += () => DrawPetals(_petals);
        _ornaments.AddChild(_petals);
        for (int i = 0; i < _bands.Length; i++)
        {
            float r = Borders[i];
            var band = _bands[i] = new Node2D { Name = "Orbit" + i };
            band.Draw += () => band.DrawArc(Vector2.Zero, r, 0, Mathf.Tau, 168,
                A(r < 250 ? PageMint : PageGold, .65f), r == 249 ? 2.3f : 1.35f, true);
            _ornaments.AddChild(band);
        }
        for (int i = 0; i < _windows.Length; i++)
        {
            var hue = EchoPaint[i];
            var window = _windows[i] = new Node2D { Name = "Offering" + i };
            window.Draw += () => DrawWindow(window, hue);
            _ornaments.AddChild(window);
        }
        _ticks = new Node2D { Name = "Notches" };
        _ticks.Draw += () => DrawTicks(_ticks);
        _ornaments.AddChild(_ticks);

        _signs = new Node2D { Name = "FlyingSigns" };
        _signs.Draw += () => DrawSigns(_signs);
        sky.AddChild(_signs);
    }

    private void DrawOrnaments()
    {
        if (_ornaments == null) return;
        _signs!.QueueRedraw();
        _ornaments.Visible = _prayer != null && _world > Inhale && _world < SealAt;
        if (!_ornaments.Visible) return;
        float t = _wheelTime = _world;
        float age = t - Inhale;
        _wheelAlpha = (1 - .92f * Ease((t - KnowledgeSutra.Hold + .88f) / 1.23f))
            * (1 - Ease((t - KnowledgeSutra.Burst) / .55f));
        _ornaments.Position = Center;
        _ornaments.Modulate = A(Colors.White, _wheelAlpha);
        if (_wheelAlpha <= .001f)
        {
            _ornaments.Hide();
            return;
        }
        for (int i = 0; i < _bands.Length; i++)
            Grow(_bands[i], Ease((age - .055f - i * .113f) / .41f));
        for (int i = 0; i < _windows.Length; i++)
        {
            var carry = _presentations[i] = Carry(i, age);
            _windows[i].Position = carry.At;
            _windows[i].Modulate = A(Colors.White, carry.Alpha);
        }
        float scatter = Ease((age - .37f) / .70f);
        for (int i = 0; i < _sparkField.Length; i++)
        {
            ref readonly var spark = ref _sparkField[i];
            var alpha = scatter * (.14f + .10f * MathF.Sin(t + i));
            spark.Item.Position = Dir(spark.Angle + t * .012f) * (spark.Distance * scatter);
            spark.Item.SelfModulate = A(Colors.White, alpha * _wheelAlpha < .003f ? 0 : alpha);
        }
        Grow(_petals!, Ease((age - .21f) / .55f));
        _petals!.Rotation = -.098f * t - .27f * (1 - Ease((age - .21f) / .55f));
        Grow(_ticks!, Ease((age - .58f) / .42f));
        _ticks!.Rotation = KnowledgeSutra.SeatAngle(0, t) - KnowledgeSutra.SeatAngle(0, 0);
    }

    private static void DrawPetals(Node2D c)
    {
        for (int i = 0; i < 32; i++)
        {
            c.DrawSetTransform(Vector2.Zero, i * Mathf.Tau / 32);
            c.DrawPolyline(Petal.Value, A(PageMint, .58f), 1.6f, true);
            c.DrawPolyline(PetalGem, A(PageGold, .46f), 1.2f, true);
            Star(c, new Vector2(223, 0), i % 4 == 0 ? 7 : 4, A(PageGold, .8f));
        }
    }

    private static void DrawWindow(Node2D c, Color color)
    {
        c.DrawColoredPolygon(Arches.Value[0], A(PageBlack, .88f));
        for (int j = 0; j < 3; j++)
            c.DrawPolyline(Arches.Value[j], A(j == 1 ? PageGold : color, j == 1 ? .58f : .34f), 1.6f, true);
        c.DrawArc(Vector2.Zero, 31, 0, Mathf.Tau, 42, A(color, .53f), 1.4f, true);
        Star(c, Down * 43, 5, A(PageGold, .74f));
    }

    private static void DrawTicks(Node2D c)
    {
        for (int i = 0; i < KnowledgeSutra.Seats; i++)
        {
            var notch = Dir(KnowledgeSutra.SeatAngle(i, 0) + .057f);
            Line(c, notch * 288, notch * 293, A(PageGold, .46f), 1.2f);
        }
    }

    private void Mandala(Node2D c)
    {
        if (_plates == null || _world <= Inhale || _world >= SealAt) return;
        float t = _wheelTime, sw = _wheelAlpha;
        float age = t - Inhale;
        float on = Ease(age / .46f);
        float fever = Ease((age - .70f) / 4) * (1 - Ease((t - KnowledgeSutra.Hold + 1.32f) / 1.7f));
        var origin = Center;
        // The original cosmos and its broken windows remain behind the page.
        // Leave the central 832 x 608 of the scene to the living inscription.
        c.DrawRect(new Rect2(Vector2.Zero,Screen), A(PageBlack, on * (.26f+.30f*fever+.18f*Ease((t - KnowledgeSutra.Hold + 1.32f) / 1.7f))));
        float disk = Ease(age / .78f);
        if (disk > .002f) c.DrawCircle(origin, 306 * disk, A(PageBlack, .89f * sw));
        Light(c, origin, 380 * disk, A(PageBrass, .11f * sw));
        if (fever > .01f)
        {
            for (int j = 0; j < 5; j++)
            {
                var place = origin + Dir(j*2.39f+t*.14f) * 308;
                Light(c,place,191,A(WashPaint[j%2==0?4:Math.Min(6,(int)(t*.5f))],fever*.27f));
            }
            for (int j = 0; j < 8; j++)
            {
                float a=j*Mathf.Tau/8+.15f*t, r=255+40*MathF.Sin(3*a+t);
                for (int i = 0; i < 20; i++)
                {
                    float th=a+i*.031f;
                    var pt = origin + Dir(th)*(r+i*7+27*MathF.Sin(t*2.1f+j*.41f));
                    c.DrawSetTransform(pt,th+Mathf.Pi/2);
                    Print(c,Alphabet.IndexOf(Passage[(j*23+i)%Passage.Length]),0,0,15,
                        i%3==0 ? EchoPaint[j%6] : Parchment,.22f*fever);
                }
            }
        }
        c.DrawSetTransform(Vector2.Zero);
        if (age < 3)
        {
            // The same anchor drives the window, the soul and the Spine hand from the battle rig.
            for (int g = 0; g < _windows.Length; g++) BearWindow(c, origin, g, _presentations[g]);
        }
    }

    private void BearWindow(Node2D c, Vector2 origin, int g, Presentation pose)
    {
        if (pose.Alpha <= .003f || pose.Release >= 1) return;
        int side = g < 3 ? -1 : 1;
        float r = pose.Release;
        float alpha = pose.Alpha * (1 - Ease((r - .25f) / .75f));
        var edge = origin + pose.At + Down * 63;
        // In the cached hand's local coordinates the flat part of the palm
        // lies just behind the fingertips. Rotate about that contact, not the wrist.
        float turn = side * (.043f + .066f * pose.Swing - .26f * r);
        _plane = new Transform2D(turn, new Vector2(-side, 1), 0, Vector2.Zero);
        _plane.Origin = edge - _plane.BasisXform(new Vector2(90, -23)) + new Vector2(side * r * 183, r * 64);
        GhostHand(c, Vector2.Zero, 0, .93f, alpha, false, true);
        _plane = Transform2D.Identity;
        c.DrawSetTransform(Vector2.Zero);
        Light(c, edge, 92, A(EchoPaint[g], .22f * alpha));
        Line(c, edge - Right * 39 + Down * 3, edge + Right * 37 + Down * 3, A(PageBlack, .48f * alpha), 3);
        Line(c, edge - Right * 46, edge + Right * 46, A(PageGold, alpha * .79f), 2.4f);
    }

    private void DrawSigns(Node2D c)
    {
        if (_disposed || _vision is Vision.Ash or Vision.Exit) return;
        if (_prayer is { } page && _world > Inhale && _world < SealAt)
            RingLetters(c, page, Center, _wheelTime, _wheelAlpha);
        if (_vision != Vision.Entry) PalmLight(c);
    }

    private void RingLetters(Node2D c, KnowledgeSutra page, Vector2 origin, float t, float sw)
    {
        float ageIn = t - Inhale;
        for (int i = 0; i < KnowledgeSutra.Seats; i++)
        {
            var letter=page.Letters[i];
            float a=KnowledgeSutra.SeatAngle(i,t);
            float dt=letter.Born-t;
            float show = Ease((ageIn - .60f - .25f * Math.Min(i, KnowledgeSutra.Seats - i) / 27f) / .20f);
            if (show <= .001f) continue;
            var p = origin + Dir(a) * (KnowledgeSutra.Radius - 41 * (1 - show));
            if (!letter.Pulled)
            {
                float awaken=Ease((.38f-dt)/.38f);
                bool next=awaken>.18f;
                if (awaken>0 || next) Light(c,p,36,A(PageBrass,.52f+.28f*awaken));
                Symbol(c,letter.Symbol,p,a+Mathf.Pi*.5f,(22 + 2*awaken) * show,
                    A(next?PagePearl:PageGold,show*sw*(.91f+.09f*awaken)));
            }
            else
            {
                Star(c,p,3,A(PageBrass,.46f*sw));
                if (dt>-.30f) Light(c,p,24,A(PageBrass,.56f*(1+dt/.3f)));
            }
            if (i%5==0) Star(c,origin+Dir(a)*299,5,A(PageGold,.81f*sw*show));
        }
        for (int i=0;i<6;i++) Arch(c,origin,i,t-KnowledgeSutra.First,sw);
        for (int g=0;g<KnowledgeSutra.Rounds;g++)
        {
            float age=t-KnowledgeSutra.StartOf(g);
            if (age<.08f || age>2.65f) continue;
            var hit=origin+page.Spot(g);
            var from=origin+page.Pens[g].Home;
            float strength=Ease((age-.08f)/.42f);
            var tip=from.Lerp(hit,strength);
            float fade=1-Ease((age-.43f)/.28f);
            if (fade>0)
                for (int k=0;k<8;k++)
                {
                    var q=tip+(hit-from).Normalized().Orthogonal()*Grain(g*7+k)*21;
                    Line(c,from.Lerp(q,Sat((strength-.35f)*1.5f)),q,A(WashPaint[g],.21f*fade*strength),2+k*1.6f);
                }
            Spill(c,g,age-.50f,hit,.55f*(1-Ease((age-.50f)/1.62f)));
        }
    }

    private static readonly float[] Borders = [197,240,249,254,291,295];
    private static readonly Vector2[] PetalGem = [new(188,0),new(219,8),new(242,0),new(219,-8),new(188,0)];
    private static readonly int[] InkOrder = [0,4,1,5,2,3];

    private void Arch(Node2D c, Vector2 origin, int g, float t, float sw)
    {
        var pose = _presentations[g];
        sw *= pose.Alpha;
        if (sw < .003f) return;
        var center = origin + pose.At;
        var color = EchoPaint[g];
        float fire=Ease((t-2*g-1.09f)/.51f), turn=WindowTurn(g,t), blink=WindowBlink(g,t)*turn;
        if (pose.Release > 0) Line(c,center,origin+KnowledgeSutra.Windows[g].Normalized()*297,A(color,sw*pose.Release*(.19f+fire*.17f)),1.4f);
        Light(c,center,56,A(color,sw*(.31f+.48f*fire-.43f*turn)));
        float size=29-17*turn;
        if (turn>0)
        {
            Symbol(c,10,center,Mathf.Pi,52,A(PageGold,sw*turn*.96f*(1-blink)));
            for (int j=0;j<14;j++)
            {
                var pos=center+Dir(j*2.39f)*(25+Grain(g*31+j)*30)*turn;
                Star(c,pos,4,A(color,sw*(1-turn)));
            }
        }
        var mark=center+new Vector2(18.2f,2.6f)*turn;
        var soul=_echoes[InkOrder[g]];
        var scale=soul.Whole.GetSize()*(size/soul.Whole.GetHeight());
        c.DrawSetTransform(mark,InkOrder[g] is 1 or 3?Mathf.Pi/2:0);
        c.DrawTextureRect(soul.Whole,new Rect2(-scale/2,scale),false,A(soul.Tint,sw*(1-blink)));
        c.DrawSetTransform(Vector2.Zero);
    }
}

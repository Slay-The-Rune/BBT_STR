using Godot;

namespace BBT_STR.Combat;

internal sealed partial class CyanView
{
    // Nine-row numerals and seven-row lettering. Merge runs once, so the slant,
    // heavy key line and animated colour bands stay crisp at arbitrary resolutions.
    private static readonly string[][] Numerals =
    [
        [".#####.","##...##","##...##","##...##","##...##","##...##","##...##","##...##",".#####."],
        ["..###..",".####..","#####..","...##..","...##..","...##..","...##..",".######",".######"],
        [".#####.","#######",".....##",".....##",".#####.","##.....","##.....","#######","#######"],
        ["######.","#######",".....##",".....##","..####.",".....##",".....##","#######","######."],
        ["...###.","..####.",".##.##.","##..##.","##..##.","#######","#######","....##.","....##."],
        ["#######","#######","##.....","######.","#######",".....##",".....##","#######","######."],
        [".#####.","######.","##.....","######.","#######","##...##","##...##","#######",".#####."],
        ["#######","#######",".....##","....##.","...##..","...##..","..##...","..##...",".##...."],
        [".#####.","#######","##...##","##...##",".#####.","##...##","##...##","#######",".#####."],
        [".#####.","#######","##...##","##...##","#######",".######",".....##",".######",".#####."],
    ];
    private static readonly string[][] Letters =
    [
        [".####","##...","##...","##...","##...","##...",".####"],
        ["##.##","##.##","##.##","#####","##.##","##.##","##.##"],
        [".###.","##.##","##.##","#####","##.##","##.##","##.##"],
        ["###",".#.",".#.",".#.",".#.",".#.","###"],
        ["##..#","###.#","###.#","#####","#.###","#.###","#..##"],
    ];

    private readonly record struct Stroke(Rect2 Bar, float Row);
    private static readonly Stroke[][] Digits = Numerals.Select(Runs).ToArray();
    private static readonly Stroke[][] Label = Letters.Select(Runs).ToArray();
    private static Stroke[] Runs(string[] rows)
    {
        var result = new List<Stroke>();
        for (var row = 0; row < rows.Length; row++)
        {
            for (var i = 0; i < rows[row].Length;)
            {
                if (rows[row][i] != '#') { i++; continue; }
                var start = i;
                while (i < rows[row].Length && rows[row][i] == '#') i++;
                result.Add(new(new(start + (rows.Length-1-row)*0.21f, row, i-start, 1.03f),
                    row/(float)(rows.Length-1)));
            }
        }
        return result.ToArray();
    }

    private static Color Spectrum(float value, float alpha) =>
        Color.FromHsv(Mathf.PosMod(value,1),0.81f,1,alpha);

    private void DrawCount(CyanCounter counter,int slot = 0)
    {
        var n = counter.Value;
        if (n == 0) return;
        var t = counter.SinceHit;
        var flash = counter.SinceRainbow;
        var rainbow = counter.Rainbow;
        var impact = Mathf.Pow(Mathf.Max(0,1 - t/0.095f),2);
        var nova = Mathf.Max(0,1 - flash/0.32f);
        var fade = counter.IsPreview ? 1 : Mathf.SmoothStep(0,0.22f,0.76f-t);
        var hue = _age * 0.72f;
        var accent = rainbow ? Spectrum(hue,1) : n >= 8 ? new Color("ffbd44") : Ice;
        var intensity = 0.86f + n * 0.014f;
        var scale = (_practice ? 0.54f : 1f) * (slot==0 ? 1f : 0.70f);
        var center = new Vector2(_size.X/2 + slot * (_practice ? 90 : 143), _practice ? -47 : -84 - 4 * impact);
        if (_field.Reading) center.X -= 268;
        var beat = (0.20f * impact + 0.21f * nova) * (counter.IsPreview ? 0.72f : 1);
        var zoom = scale * (intensity + beat);
        var wide = n >= 10;
        var pivot = new Vector2(49,0);
        _art.DrawSetTransform(center, -0.055f, Vector2.One * zoom);
        DrawIgnition(counter,pivot, t, hue, accent, fade, impact, nova);

        // A small slanted nameplate carries the word. The larger digits sit proud
        // of it, with a hard shadow and a contrasting bevel like an arcade score.
        _art.DrawColoredPolygon([new(-124,20),new(-96,-14),new(47,-14),new(26,20)],new Color(Night,0.94f*fade));
        _art.DrawColoredPolygon([new(-140,24),new(-96,16),new(35,16),new(17,21)],new Color(accent,fade));
        _art.DrawLine(new(-106,-18),new(20,-18),new Color(accent,0.64f*fade),2);
        for (var layer=0;layer<3;layer++)
        {
            float x = -101;
            for (var i=0;i<Label.Length;i++)
            {
                DrawGlyph(counter,Label[i], new(x,-12),3.6f,layer,false,fade,impact,hue);
                x += (Letters[i][0].Length + 1.25f) * 3.6f;
            }
        }
        var cross = new Vector2(14,0);
        for (var slope = -1; slope <= 1; slope += 2)
        {
            var d = new Vector2(5,5*slope);
            _art.DrawLine(cross-d,cross+d,new Color(accent,fade),3.4f);
        }
        var digitZoom = 6.4f + 0.92f * impact + 0.68f * nova;
        for (var layer=0;layer<3;layer++)
        {
            for (var k=0;k<(wide ? 2 : 1);k++)
            {
                var digit = wide && k==0 ? n/10 : n%10;
                var at = new Vector2(25 + k*8.35f*digitZoom,-4.5f*digitZoom);
                DrawGlyph(counter,Digits[digit],at,digitZoom,layer,true,fade,impact,hue+k*0.21f);
            }
        }
        if (rainbow)
        {
            Star(new Vector2(125,-26),8 + 6*Mathf.Sin(_age*18),fade);
            Star(new Vector2(-103,19),6 + 3*Mathf.Cos(_age*21),fade);
        }
        // One white-hot horizontal bloom on crossing twelve. Keep it in the header.
        if (nova > 0.01f)
        {
            var strength = Mathf.Pow(nova,4)*fade;
            Glow(pivot,77,new Color(Colors.White,strength));
            _art.DrawColoredPolygon([new(-168,0),pivot+new Vector2(0,-10*nova),new(192,0),
                pivot+new Vector2(0,9*nova)],new Color(Colors.White,strength*0.67f));
        }
        _art.DrawSetTransform(Vector2.Zero);
    }

    private void DrawGlyph(CyanCounter counter,Stroke[] runs, Vector2 pos, float px, int layer, bool number,
        float alpha, float impact, float hue)
    {
        foreach (var stroke in runs)
        {
            var box = new Rect2(pos + stroke.Bar.Position*px,stroke.Bar.Size*px);
            var y = stroke.Row;
            var ink = counter.Rainbow ? Spectrum(hue + y*0.67f,1) :
                number && counter.Value>=8 ? new Color("ff9c23") : number ? Ice : Snow;
            if (layer==0)
            {
                box.Position += new Vector2(-1,px*0.43f);
                _art.DrawRect(box.Grow(px*0.62f),new Color(new Color("030a14"),alpha));
            }
            else if (layer==1)
                _art.DrawRect(box.Grow(px*0.26f),new Color(ink.Darkened(0.65f),alpha));
            else
            {
                if (!number && !counter.Rainbow) ink = Snow;
                if (y<0.47f) ink = ink.Lerp(Colors.White,0.62f-y);
                else if (y>0.9f) ink = ink.Lightened(0.35f);
                _art.DrawRect(box,new Color(ink.Lightened(impact*0.48f),alpha));
            }
        }
    }

    private void DrawIgnition(CyanCounter counter,Vector2 center,float t,float hue,Color accent,float fade,float impact,float nova)
    {
        var rainbow = counter.Rainbow;
        var power = Mathf.Max(0,1-t/0.30f);
        var hot = Mathf.Max(nova,power);
        var origin = center + Vector2.Right * (counter.Value >= 10 ? 18 : 0);
        Glow(origin,68 + 15*hot,new Color(accent,fade*(0.28f+0.40f*hot)));
        // Jagged, upward-leaning tongues behind the glyphs. The curls stay
        // anchored as the hue moves, leaving the foreground digits legible.
        for (var i=0; i<15; i++)
        {
            float u = i/14f;
            var a = new Vector2(Mathf.Lerp(-92,counter.Value >= 10 ? 106 : 70,u),u<0.5f ? 0 : -8);
            var phase = _age*13 + i*2.44f;
            var length = (13 + i*23%17 + 5*Mathf.Sin(phase)) *
                (0.56f + hot + 0.18f*impact + 0.24f*nova) + (rainbow ? 16 : 0);
            var v = new Vector2((u-0.32f)*1.55f+0.24f,-1).Normalized();
            var ink = rainbow ? Spectrum(hue + u,1) : accent;
            // The crest detaches from the base as the pulse rises.
            var curl = new Vector2(4.5f*Mathf.Sin(phase),0);
            var bend = a + v*length*0.56f + curl;
            var tip = a + v*length - curl;
            var flame = new Color(ink,fade*(0.29f+hot*0.60f));
            _art.DrawColoredPolygon([a+Vector2.Left*14,bend+Vector2.Left*6,bend+Vector2.Right*6,a+Vector2.Right*12],flame);
            _art.DrawColoredPolygon([bend+Vector2.Left*6,tip,bend+Vector2.Right*6],flame);
            _art.DrawColoredPolygon([a+Vector2.Left*9,bend+v*4,a+Vector2.Right*7],
                new Color(ink.Lightened(0.72f),fade*(0.35f+hot*0.46f)));
            var ember = Mathf.PosMod(_age*3.2f+i*0.47f,1);
            var spark = tip + v * (5+18*ember);
            _art.DrawLine(spark,spark+v*6,new Color(ink,fade*(1-ember)*hot),2.5f,true);
        }
        if (hot<=0) return;
        for (var i=0;i<22;i++)
        {
            var dir=Vector2.FromAngle(i*Mathf.Tau/22 + counter.Value*0.63f);
            var burst = new Vector2(dir.X * 1.55f,dir.Y * (dir.Y<0 ? 1 : 0.36f));
            var reach = (0.62f + (i*19%29)*0.013f)*(42+60*(1-hot)+25*nova);
            var color = rainbow ? Spectrum(hue + i/22f,fade*hot) : new Color(accent,fade*hot);
            var p = origin+burst*reach;
            _art.DrawLine(p,p+burst*(3+hot*16),color,i%3==0?3.3f:1.8f,true);
        }
        var radius = 26 + 32*(1-hot);
        for (var k=0;k<8;k++)
        {
            var from = k*Mathf.Tau/8 + t*3;
            var ink = rainbow ? Spectrum(hue+k*0.125f,1) : accent;
            _art.DrawArc(origin,radius,from,from+0.64f,12,new Color(ink,fade*hot),1+hot*3,true);
        }
        if (nova>0)
        {
            // Let the twelve-hit shockwave finish expanding while later hits
            // are already bouncing, independent of the per-hit clock.
            for (var i=0;i<24;i++)
            {
                var a = Mathf.Tau*i/24;
                var ray = Vector2.FromAngle(a);
                ray.Y *= 0.36f;
                var point = center + ray * (34 + 129 * (1-nova*nova));
                var normal = ray.Orthogonal().Normalized()*3*nova;
                _art.DrawColoredPolygon([point-normal,point+normal,point+ray*48*nova],
                    Spectrum(hue+i/24f,fade*nova));
            }
        }
    }
}

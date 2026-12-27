using Godot;

namespace BBT_STR.Combat;

internal sealed partial class CyanPocketWatch
{
    // The open centre is a smoked, transparent well. The rim has a stepped
    // bezel, two rows of lathe cuts, a minute rail and an enamel chapter ring.
    private static void DrawCase(Node2D c)
    {
        DrawCrown(c);
        Disc(c,249,new Color(Shadow,0.58f));
        Ring(c,199,102,Ink);
        Ring(c,248,4,Steel);
        Ring(c,246,2,Ivory);
        Ring(c,242,5,Bronze);
        Ring(c,239,2,Pale);
        Ring(c,229,2,Gold);
        Ring(c,226,2,Steel);
        Ring(c,214,22,Shadow);
        Ring(c,202,2,Gold);
        Ring(c,175,46,Blue);
        Ring(c,173,37,new Color("0e1e2c"));
        Ring(c,152,5,Shadow);
        Ring(c,150,3,Pale);
        Ring(c,147,2,Bronze);
        Ring(c,145,2,Ink);
        for (var i=0; i<160; i++)
        {
            var a = Mathf.Tau*i/160;
            var v = Ray(a);
            var n = v.Orthogonal();
            c.DrawLine(v*240-n, v*245+n, Ink,2,true);
            c.DrawLine(v*240, v*245+n*2, i%4 == 0 ? Ivory : Pale,1,true);
        }

        // Interrupted fan engraving behind the open work.
        for (var i=0; i<96; i++)
        {
            var a = Mathf.Tau*i/96;
            var v = Ray(a);
            var r = 114 + 17*Mathf.Cos(a*12);
            c.DrawLine(v*r,v*145,new Color(Steel,0.38f),1,true);
        }
        for (var i=0; i<12; i++)
        {
            var a = Mathf.Tau*(i+0.5f)/12;
            var v = Ray(a);
            var n = v.Orthogonal();
            for (var j=0; j<3; j++)
            {
                var half = 3+j*2;
                var crest = v*(162+j*7);
                c.DrawPolyline([crest-n*half,crest+v*half,crest+n*half],
                    new Color(Steel,0.63f),1,true);
            }
            var p = v*152;
            c.DrawCircle(p,4.8f,Ink);
            c.DrawCircle(p,3.3f,Steel);
            c.DrawArc(p,3,2.8f,5.8f,10,Ivory,1.1f,true);
            c.DrawLine(p-n*2,p+n*2,Ink,1.5f);
        }
    }

    private static void DrawCrown(Node2D c)
    {
        // A chased bow with a narrow silver shackle passing through the chain.
        c.DrawSetTransform(new(0,-299),0);
        Ring(c,30,13,Shadow);
        Ring(c,30,9,Steel);
        Ring(c,32,2,Pale);
        Ring(c,27,1.5f,Gold);
        c.DrawArc(Vector2.Zero,30,2.85f,4.31f,24,Ivory,2.4f,true);
        c.DrawArc(Vector2.Zero,30,0,1.15f,20,Pale,2.2f,true);
        c.DrawSetTransform(new(0,-320),0);
        Ring(c,13,8,Ink);
        Ring(c,13,5,Steel);
        Ring(c,15,1.7f,Pale);
        c.DrawSetTransform(Vector2.Zero,0);
        for (var i=-1;i<=1;i+=2)
        {
            c.DrawSetTransform(new(i*47,-242),0.23f*i);
            c.DrawColoredPolygon([new(-16,4),new(-10,-15),new(0,-21),new(10,-15),new(16,4)],Steel);
            c.DrawPolyline([new(-15,3),new(-9,-14),new(0,-20),new(10,-14)],Pale,2,true);
            c.DrawCircle(new(0,-10),5,Ink);
            c.DrawCircle(new(0,-10),3,Gold);
        }
        c.DrawSetTransform(Vector2.Zero,0);
        c.DrawRect(new(-20,-273,40,28),Steel);
        c.DrawRect(new(-12,-273,12,28),Pale);
        c.DrawRect(new(-31,-295,62,32),Ink);
        for (var j=-8;j<=8;j++)
        {
            var x = j * 3.8f;
            var h = 15 - j*j*0.049f;
            var l = Mathf.Exp(-Mathf.Pow((j+3)*0.26f,2));
            c.DrawRect(new(x-1.8f,-279-h,3.6f,h*2),Bronze.Lerp(Pale,l));
            c.DrawRect(new(x+0.4f,-279-h,1.5f,h*2),Ink);
        }
        foreach (var y in new[]{-297,-264,-255})
        {
            var w = y == -255 ? 24 : 30;
            c.DrawRect(new(-w,y,2*w,6),Ink);
            c.DrawRect(new(-w,y,2*w,2.2f),Pale);
            c.DrawRect(new(-w,y+3,2*w,1.3f),Bronze);
        }
    }

    private static void DrawFace(Node2D c)
    {
        Ring(c,199,1.5f,Pale);
        Ring(c,188,1,Steel);
        Ring(c,155,1,Steel);
        Ring(c,234,1.8f,Steel);
        for (var i=0; i<60; i++)
        {
            var v = Ray(i*Mathf.Tau/60);
            var major = i%5 == 0;
            if (i>2 && i<58)
            {
                c.DrawLine(v*(major?187:192),v*198,major ? Pale : Steel,major ? 3:1.6f,true);
                if (major)
                {
                    var n = v.Orthogonal();
                    c.DrawColoredPolygon([v*185,v*192-n*3,v*198,v*192+n*3],Ivory);
                }
            }
            if (i%15==0)
            {
                c.DrawCircle(v*234,5.5f,Shadow);
                c.DrawCircle(v*234,4,Gold);
                c.DrawCircle(v*234,2.6f,Ivory);
            }
        }

        // Gothic strokes, asymmetric thick and thin diagonal cuts, bifurcated serifs.
        string[] numerals = ["XII","I","II","III","IV","V","VI","VII","VIII","IX","X","XI"];
        for (var i=0; i<numerals.Length; i++)
        {
            var label = numerals[i];
            var a = i*Mathf.Tau/12;
            var wide = i%3 == 0;
            c.DrawSetTransform(Ray(a)*(i==0 ? 169 : 171),a,Vector2.One*(wide ? 1.06f : 0.96f));
            var total = 0;
            foreach (var ch in label) total += ch=='I' ? 11 : 21;
            float left = -total*0.5f;
            foreach (var ch in label)
            {
                var width = ch=='I'?11:21;
                var x = left+width*0.5f;
                if (ch=='I')
                {
                    Quill(c,x,x,4.6f);
                }
                else
                {
                    Quill(c,x-6.5f,ch=='V'?x:x+6.5f,4.4f);
                    Quill(c,x+6.5f,ch=='V'?x:x-6.5f,2.1f);
                }
                left += width;
            }
            if (i%3==1)
            {
                // The four ordinal runes share a diamond and a different cut.
                var p = new Vector2(0,-0.5f);
                c.DrawPolyline([p+new Vector2(15,0),new(20,-7),new(25,0),new(20,7),new(15,0)],Gold,1.4f,true);
                c.DrawLine(new(20,-3),new(20+(i==1?0:i==4?4:i==7?-4:0),i==10?7:3),Pale,1.4f,true);
            }
        }
        c.DrawSetTransform(Vector2.Zero,0);
    }

    private static void Quill(Node2D c,float x0,float x1,float w)
    {
        c.DrawLine(new(x0+1,-10),new(x1+1,11),Shadow,w+1.9f,true);
        c.DrawLine(new(x0,-10),new(x1,11),Ivory,w,true);
        c.DrawLine(new(x0-w/2,-10),new(x1-w/2,11),Pale,1,true);
        foreach (var s in new[]{-1,1})
        {
            float x = s<0?x0:x1;
            c.DrawColoredPolygon([new(x-5,10*s),new(x-1,13*s),new(x+5,12*s),
                new(x+1,9*s),new(x,6*s)],Ivory);
        }
    }

    private static void DrawHands(Node2D c)
    {
        // Pierced, blued hands. Keep the brighter blade legible over the train.
        foreach (var (angle,r) in new[] {(-1.055f,92f),(0.91f,134f)})
        {
            c.DrawSetTransform(Vector2.Zero,angle);
            c.DrawLine(new(0,12),new(0,-r+17),Shadow,11,true);
            c.DrawLine(new(0,12),new(0,-r+17),Steel,7,true);
            c.DrawLine(new(-2,0),new(-2,-r+17),Pale,2,true);
            c.DrawColoredPolygon([new(0,-r),new(-10,29-r),new(0,38-r),new(10,29-r)],Shadow);
            c.DrawPolyline([new(0,-r),new(-10,29-r),new(0,38-r),new(10,29-r),new(0,-r)],Pale,2.5f,true);
            c.DrawCircle(new(0,26-r),3.2f,Gold);
        }
        c.DrawSetTransform(Vector2.Zero,0);
    }

    private static void DrawBlade(Node2D c)
    {
        // Tempered blade with an offset cutting edge and a hooked quillon.
        c.DrawLine(new(0,53),new(0,-58),Shadow,15,true);
        c.DrawLine(new(0,53),new(0,-51),Steel,9,true);
        for (var i=0;i<4;i++) c.DrawLine(new(-5,27+i*7),new(5,23+i*7),Gold,3,true);
        c.DrawCircle(new(0,54),8,Ink);
        c.DrawCircle(new(0,54),6,Gold);
        c.DrawCircle(new(0,54),3,Mint);
        c.DrawColoredPolygon([new(-9,-30),new(-7,-156),new(2,-185),new(11,-139),new(10,-30)],Shadow);
        c.DrawColoredPolygon([new(-6,-32),new(-5,-154),new(2,-180),new(0,-36)],Steel);
        c.DrawColoredPolygon([new(0,-36),new(2,-180),new(9,-139),new(8,-34)],Mint);
        c.DrawPolyline([new(0,-36),new(2,-180),new(9,-139),new(8,-34)],Ivory,1.8f,true);
        c.DrawLine(new(-3,-56),new(-2,-137),Mint,1.6f,true);
        c.DrawColoredPolygon([new(-24,-39),new(-6,-36),new(11,-37),new(24,-45),
            new(19,-32),new(0,-28),new(-21,-32)],Gold);
        c.DrawPolyline([new(-24,-39),new(0,-34),new(12,-35),new(24,-45)],Ivory,2,true);
    }

    private static void DrawHeart(Node2D c)
    {
        Disc(c,27,Shadow);
        Ring(c,24,3,Steel);
        Ring(c,21,2,Gold);
        c.DrawArc(Vector2.Zero,24,3.1f,5.5f,21,Ivory,2.5f,true);
        Disc(c,19,Ink);
        // A faceted cyan heart cut into the pivot, with two polished shoulders.
        c.DrawColoredPolygon([new(0,15),new(-15,0),new(-15,-8),new(-10,-13),new(-5,-13),new(0,-8),
            new(5,-13),new(10,-13),new(15,-8),new(15,0)],Mint);
        c.DrawColoredPolygon([new(0,15),new(-15,0),new(0,-4),new(15,0)],new Color("18b1ca"));
        c.DrawColoredPolygon([new(0,15),new(0,-4),new(15,0)],new Color("09768f"));
        c.DrawPolyline([new(-12,-6),new(-8,-10),new(-5,-10)],Ivory,2.6f,true);
    }
}

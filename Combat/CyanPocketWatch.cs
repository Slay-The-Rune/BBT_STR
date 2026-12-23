using Godot;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace BBT_STR.Combat;

/// <summary>One retained drawing per part. Only the hinge and the moving parts
/// change transforms. This layer never participates in field simulation.</summary>
internal sealed class CyanPocketWatch
{
    private static readonly Color Ink = new("07111d"), Blue = new("102d40"), Steel = new("325766"),
        Bronze = new("895933"), Gold = new("dbab5d"), Pale = new("ffe3a0"),
        Ivory = new("fff2ce"), Mint = new("71ebeb"), Shadow = new("030d17");
    private readonly Node2D _hinge = new() { Name = "CyanPendulum" };
    private readonly Node2D _case = new() { Name = "PocketWatch" };
    private readonly List<(Node2D Part, float Speed)> _rotors = [];
    private readonly Control _scene;
    private readonly Node2D _seconds;
    private readonly Node2D _chain;
    private CyanPendulum _motion = null!;
    private Vector2 _size;

    internal static CyanPocketWatch? Create()
    {
        // Keep the small practice viewport for the bullets, but let its clock
        // swing across the editor canvas, below the controls and the preview.
        if (SoulSimulation.Practice is { PracticeView: var view })
        {
            if (view.GetParent() is not Control canvas) return null;
            var watch = new CyanPocketWatch(canvas,view.GetIndex());
            watch._hinge.Material = new ShaderMaterial { Shader = new Shader { Code = """
                shader_type canvas_item;
                void fragment() {
                    float value = dot(COLOR.rgb,vec3(0.299,0.587,0.114));
                    COLOR.rgb = value * vec3(0.58,0.67,0.72);
                }
                """ } };
            return watch;
        }
        var room = NCombatRoom.Instance;
        if (room?.SceneContainer is not { } scene ||
            room.GetNodeOrNull<Control>("%AllyContainer") is not { } front || front.GetParent()!=scene)
            return null;
        return new CyanPocketWatch(scene,front.GetIndex());
    }

    private CyanPocketWatch(Control scene, int index)
    {
        _scene = scene;
        scene.AddChild(_hinge);
        scene.MoveChild(_hinge,index);
        _chain = Part(_hinge, "FobChain", DrawChain);
        _case.UseParentMaterial = true;
        _hinge.AddChild(_case);
        Part(_case, "Guilloche", DrawCase);
        Gear(new(-57,62), 51, 16, 0.68f);
        Gear(new(23,83), 32, 10, -1.088f);
        Gear(new(72,39), 35, 11, 0.99f);
        Part(_case, "ChapterRing", DrawFace);
        Part(_case, "Hands", DrawHands);
        _seconds = Part(_case, "Sweep", DrawSecondHand);
        Part(_case, "Crystal", DrawCrystal);
    }

    private static Node2D Part(Node2D parent, string name, Action<Node2D> draw)
    {
        var part = new Node2D { Name = name, UseParentMaterial = true };
        parent.AddChild(part);
        part.Draw += () => draw(part);
        return part;
    }

    internal void Dispose()
    {
        if (!GodotObject.IsInstanceValid(_hinge)) return;
        _hinge.Hide();
        _hinge.QueueFree();
    }

    internal void Tick(float elapsed, bool blocked)
    {
        if (!GodotObject.IsInstanceValid(_hinge)) return;
        if (blocked) { _hinge.Hide(); return; }
        var size = _scene.GetViewportRect().Size;
        if (size.X<1 || size.Y<1) return;
        if (_size != size)
        {
            _size = size;
            _motion = CyanPendulum.Fit(size);
            _case.Position = Vector2.Down * _motion.Length;
            _case.Scale = Vector2.One * (_motion.Radius / 250);
            _chain.QueueRedraw();
        }
        var t = elapsed - DanmakuTimeStopFx.IntroSeconds;
        var fade = Mathf.SmoothStep(-0.054f,0.06f,t) *
            Mathf.SmoothStep(0,0.17f,DanmakuTimeStopController.DefaultDurationSeconds - t);
        _hinge.Modulate = new Color(1,1,1,fade * 0.95f);
        _hinge.Visible = fade > 0.002f;
        // Compensate the combat camera rather than inheriting an encounter's zoom.
        _hinge.Transform = _scene.GetGlobalTransformWithCanvas().AffineInverse()
            * new Transform2D(_motion.Angle(t),_motion.Pivot);
        _seconds.Rotation = Mathf.Tau * (t/DanmakuTimeStopController.DefaultDurationSeconds - 0.5f);
        foreach (var (gear,speed) in _rotors) gear.Rotation = t * speed;
    }

    private static Vector2 Ray(float a) => new(Mathf.Sin(a), -Mathf.Cos(a));
    private static void Ring(Node2D c, float radius, float width, Color color) =>
        c.DrawArc(Vector2.Zero,radius,0,Mathf.Tau,144,color,width,true);
    private static void Disc(Node2D c, float radius, Color color) =>
        c.DrawCircle(Vector2.Zero,radius,color,true,-1,true);

    private void DrawChain(Node2D c)
    {
        var scale = _motion.Radius / 250;
        for (var i = 0; ; i++)
        {
            var y = _motion.Length - (325 + 27 * i) * scale;
            if (y < 0 || i > 160) break;
            var z = (i & 1) == 0 ? 1f : 0.61f;
            c.DrawSetTransform(new(0,y),0,new Vector2(0.6f*z,1)*scale);
            c.DrawArc(Vector2.Zero,21,0,Mathf.Tau,20,Shadow,13,true);
            c.DrawArc(Vector2.Zero,21,0,Mathf.Tau,20,Gold,7,true);
            c.DrawArc(Vector2.Zero,22,2.3f,4.95f,12,Ivory,3,true);
        }
        c.DrawSetTransform(Vector2.Zero);
    }

    private static void DrawCase(Node2D c)
    {
        // Bow, knurled crown and the two shoulders of the case.
        var eye = new Vector2(0,-303);
        foreach (var (r,w,col) in new[] {(30,21,Ink),(30,14,Bronze),(31,9,Gold),(35,3,Ivory),(25,2,Pale)})
            c.DrawArc(eye,r,0,Mathf.Tau,56,col,w,true);
        c.DrawRect(new(-14,-294,28,65),Bronze);
        c.DrawRect(new(-30,-284,60,28),Ink);
        for (var j = -5; j <= 5; j++)
        {
            var d = 26 - Mathf.Abs(j);
            c.DrawRect(new(j*5-2,-270-d/2f,4,d), j<0 ? Gold : Bronze);
            c.DrawRect(new(j*5-2,-270-d/2f,1.6f,d),Pale);
        }
        c.DrawRect(new(-21,-259,42,14),Gold);
        c.DrawRect(new(-34,-251,68,13),Pale);
        for (var s = -1; s <= 1; s += 2)
        {
            c.DrawSetTransform(new(s*59,-237), s*0.27f);
            c.DrawRect(new(-17,-14,34,22),Bronze);
            c.DrawRect(new(-18,-14,36,6),Pale);
        }
        c.DrawSetTransform(Vector2.Zero);
        c.DrawCircle(new(0,10),254,Shadow);
        Disc(c,251,Ink);
        Ring(c,237,23,Bronze);
        Ring(c,243,8,Gold);
        Ring(c,247,2,Pale);
        Ring(c,228,3,Pale);
        c.DrawArc(Vector2.Zero,241,3.12f,4.96f,64,Ivory,6,true);
        c.DrawArc(Vector2.Zero,242,0.24f,1.32f,40,Pale,4,true);
        for (var i = 0; i < 120; i++)
        {
            var v = Ray(i * Mathf.Tau/120);
            c.DrawLine(v*231,v*237+v.Orthogonal()*2,i%5==0 ? Ivory : Gold,2,true);
        }
        Disc(c,225,Ink);
        Ring(c,218,8,Steel);
        Ring(c,218,2,Mint);
        Disc(c,212,Blue);
        Ring(c,151,5,Bronze);
        Ring(c,149,1.5f,Pale);
        Disc(c,145,Shadow);
        for (var i = 0; i < 48; i++)
        {
            var v = Ray(i * Mathf.Tau/48);
            c.DrawLine(v*70,v*143,Blue,1,true);
        }
    }

    private void Gear(Vector2 position, int r, int teeth, float speed)
    {
        var gear = Part(_case,"Wheel",c =>
        {
            var brass = new Color("987347");
            Ring(c,r-6,9,brass);
            Ring(c,r-10,2,Gold);
            for (var i=0; i<teeth; i++)
            {
                var v = Ray(i*Mathf.Tau/teeth);
                c.DrawLine(v*(r-3),v*(r+4),brass,8);
            }
            for (var i=0; i<6; i++)
                c.DrawLine(Vector2.Zero,Ray(i*Mathf.Tau/6)*(r-6),brass,5,true);
            Disc(c,r*0.27f,Gold);
            Disc(c,r*0.15f,Ink);
        });
        gear.Position = position;
        _rotors.Add((gear,speed));
    }

    private static void DrawFace(Node2D c)
    {
        for (var i = 0; i < 60; i++)
        {
            var v = Ray(i * Mathf.Tau/60);
            var major = i % 5 == 0;
            c.DrawLine(v*(major ? 194 : 201),v*208,major ? Pale : Steel,major ? 4 : 2,true);
            if (major) c.DrawCircle(v*219,4,IceGem);
        }
        string[] numerals = ["XII","I","II","III","IV","V","VI","VII","VIII","IX","X","XI"];
        for (var i = 0; i < 12; i++)
        {
            var a = i * Mathf.Tau / 12;
            var label = numerals[i];
            c.DrawSetTransform(Ray(a)*174,a);
            for (var j=0; j<label.Length; j++)
            {
                var x = (j-(label.Length-1)*0.5f)*16;
                var ch = label[j];
                var half = ch=='I' ? 0 : 6.5f;
                c.DrawLine(new(x-half,-13),new(x+(ch=='X'?half:0),13),Ivory,4,true);
                if (ch!='I') c.DrawLine(new(x+half,-13),new(x-(ch=='X'?half:0),13),Pale,2.8f,true);
                c.DrawLine(new(x-half-3,-13),new(x+half+3,-13),Ivory,2);
                c.DrawLine(new(x-half-3,13),new(x+half+3,13),Pale,2);
            }
        }
        c.DrawSetTransform(Vector2.Zero);
        // Inlaid star below the twelve.
        c.DrawColoredPolygon([new(0,-134),new(6,-119),new(19,-114),new(6,-109),
            new(0,-94),new(-6,-109),new(-19,-114),new(-6,-119)],Gold);
        c.DrawCircle(new(0,-114),5,Mint);
    }
    private static readonly Color IceGem = new("b6ffff");

    private static void DrawHands(Node2D c)
    {
        foreach (var (angle,length) in new[] {(-1.04f,105f),(1.04f,142f)})
        {
            c.DrawSetTransform(Vector2.Zero,angle);
            c.DrawLine(new(0,24),new(0,-length+17),Bronze,11);
            c.DrawLine(new(0,24),new(0,-length+17),Pale,6);
            c.DrawColoredPolygon([new(0,-length),new(-12,34-length),new(0,28-length),new(12,34-length)],Ivory);
            c.DrawCircle(new(0,42-length),10,Gold);
            c.DrawCircle(new(0,42-length),6,Blue);
        }
        c.DrawSetTransform(Vector2.Zero);
    }

    private static void DrawSecondHand(Node2D c)
    {
        c.DrawLine(new(0,50),new(0,-146),Mint,3,true);
        c.DrawCircle(new(0,44),9,Mint);
        c.DrawCircle(new(0,44),5,Ink);
        c.DrawColoredPolygon([new(0,-150),new(6,-130),new(-6,-130)],IceGem);
    }

    private static void DrawCrystal(Node2D c)
    {
        Disc(c,16,Ink);
        Ring(c,13,5,Gold);
        Disc(c,8,Mint);
        c.DrawCircle(new(-2,-2),4,IceGem);
        c.DrawArc(Vector2.Zero,210,3.33f,4.38f,46,new Color(0.77f,0.98f,1,0.33f),5,true);
        c.DrawArc(Vector2.Zero,224,0.28f,1.10f,40,new Color(0.77f,0.98f,1,0.38f),2,true);
        c.DrawColoredPolygon([new(-198,-55),new(-162,-128),new(-118,-173),new(-45,-205),
            new(54,-202),new(-175,-1)],new Color(0.62f,0.95f,1,0.072f));
    }
}

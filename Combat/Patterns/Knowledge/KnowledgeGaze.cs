using Godot;

namespace BBT_STR.Combat.Patterns;

internal sealed partial class KnowledgeStage
{
    private Control? _leafClip;
    private Node2D? _paperField;
    private readonly Sprite2D?[] _eyes = new Sprite2D[16];

    private static float PupilAt(float t) =>
        Ease((t - 6.75f)/1.28f) * (1-Ease((t-11.42f)/.92f));

    private void OpenLeaf()
    {
        if (DisplayServer.GetName() == "headless") return;
        Engrave();
        PrepareOrnaments();
        _ = ScriptureCells.Value;
        _leafClip = new Control
        {
            Name = "PalmLeaf", Size = Size, ClipContents = true, Visible = false,
            ZAsRelative = false, ZIndex = 51, MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear
        };
        _arena.Interior.AddChild(_leafClip);
        _paperField = new Node2D { Name = "Scripture", Position = Mid };
        _leafClip.AddChild(_paperField);
        _paperField.Draw += DrawLeaf;
        var glass = new Shader { Code = EyeShader };
        for (int i = 0; i < _eyes.Length; i++)
        {
            var material = new ShaderMaterial { Shader = glass };
            float width = i == 0 ? 145 : i < 10 ? 15 + 11 * Grain(i-1) : 35;
            material.SetShaderParameter("width", width);
            material.SetShaderParameter("scarlet", i == 0 || i >= 10 || i % 2 == 1);
            var eye = _eyes[i] = new Sprite2D
            {
                Name = "Gaze" + i, Texture = _plates, Material = material, Visible = false,
                Scale = new Vector2(2.10f,1.14f) * width / _plates!.GetSize(),
                TextureFilter = CanvasItem.TextureFilterEnum.Linear
            };
            (i < 10 ? _paperField : _sky!).AddChild(eye);
        }
        _front.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
    }

    private void Gazes(float t, Vector2 heart)
    {
        if (_leafClip == null) return;
        _leafClip.Visible = !_covered && t >= Inhale;
        if (t < Inhale) return;
        t -= KnowledgeSutra.First;
        _paperField!.QueueRedraw();
        float shift = Ease((t-9.83f)/1.8f) * (1-Ease((t-12.40f)/1.82f));
        for (int k = 0; k < _eyes.Length; k++)
        {
            var eye = _eyes[k]!;
            int i = k - 1;
            float amount = k == 0 ? PupilAt(t)*.74f : k < 10 ? shift*.86f :
                WindowBlink(k - 10,t) * WindowTurn(k-10,t) * .92f;
            eye.Visible = amount > .015f;
            if (!eye.Visible) continue;
            var at = k == 0 ? Vector2.Zero : k < 10
                ? Dir(i * Mathf.Tau / 9 + .18f * MathF.Sin(t * 2)) * (120 + i % 3 * 16)
                : KnowledgeSutra.Windows[k-10];
            float blink = k == 0 ? 1 - .94f * MathF.Pow(Math.Max(0, MathF.Cos((t-8.52f)*3.81f)),32) :
                k < 10 ? .90f-.77f*MathF.Pow(Math.Max(0,MathF.Cos(i+t*4)),10) :
                1-.94f*MathF.Pow(Math.Max(0,MathF.Cos(3*t+(k-10)*.87f)),16);
            var gaze = (heart-at).Normalized();
            eye.Position = k < 10 ? at : Center + at;
            ((ShaderMaterial)eye.Material).SetShaderParameter("look", new Vector4(gaze.X,gaze.Y,blink,amount));
        }
    }

    // Work in eye space so the iris, veins, glint and the missing stroke
    // are all occluded by exactly the same moving pair of lids.
    private const string EyeShader = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform vec4 look;
        uniform float width;
        uniform bool scarlet;
        float random_line(float n) {
            return fract(sin(n*197.131+17.8)*1527.39);
        }
        void fragment() {
            vec2 p = (UV-.5)*vec2(2.10,1.14);
            float h = look.z*.51;
            float a = max(.002,.65*fwidth(p.x));
            float y = abs(p.y)-h*max(0.,1.-pow(abs(p.x),2.02));
            float edge = max(abs(p.x)-1.,y);
            vec3 black = vec3(.022,.019,.052);
            vec3 paper = vec3(.91,.823,.673);
            vec3 gold = vec3(.96,.76,.27);
            vec3 red = vec3(.94,.054,.15);
            vec3 border = scarlet ? red : paper;
            vec3 base = black;
            if (width>55.) {
                vec2 vv = vec2(1.-abs(p.x),p.y);
                float ang = atan(vv.y,vv.x+.00001)*39.;
                float u = random_line(floor(ang));
                float thread = (1.-smoothstep(0.,.17,abs(fract(ang)-.5))) * smoothstep(.32,.68,abs(p.x));
                base += vec3(.52,.06,.22)*thread*(.15+.82*u);
            }
            vec2 v = p-look.xy*vec2(.25,h*.28);
            float r = length(v);
            float theta = atan(v.y,v.x+.00001);
            vec3 iris = scarlet ? vec3(.53,.012,.072) : vec3(.018,.47,.42);
            float sector = (theta/6.2831853+.5)*(width>55.?64.:18.);
            float n = random_line(floor(sector)+89.);
            float lines = (1.-smoothstep(.0,.11,abs(fract(sector)-.5))) * (1.-smoothstep(.25+.14*n,.27+.14*n,r));
            iris=mix(iris,mix(border,gold,step(.74,n)),lines*.58);
            iris=mix(iris,black,1.-smoothstep(.235-a,.235+a,r));
            iris=mix(iris,gold,(1.-smoothstep(.0,max(.009,1.3/width),abs(r-.405)))*.85);
            if(width>55.) {
                vec2 q=mat2(vec2(.9902,-.1395),vec2(.1395,.9902))*v/.408;
                if(max(abs(q.x),abs(q.y))<.5) {
                    vec2 uv=(vec2(1344.,144.)+q*128.)/vec2(1536.,1024.);
                    iris=mix(iris,gold,texture(TEXTURE,uv).a*.83);
                }
            }
            iris=mix(iris,vec3(1.,.98,.83),1.-smoothstep(.048-a,.048+a,length(v+vec2(.085,.102))));
            base=mix(base,iris,1.-smoothstep(.412-a,.412+a,r));
            float line=max(.0095,.65/width);
            base=mix(base,border,smoothstep(-line-a,-line+a,edge)*.87);
            COLOR=vec4(base,look.w*(1.-smoothstep(line-a,line+a,edge)));
        }
        """;
}

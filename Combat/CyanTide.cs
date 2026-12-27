using Godot;

namespace BBT_STR.Combat;

/// <summary>A two-second skin over the existing border. Its inner contour never
/// moves. Impact positions send pressure fronts outwards through the rim.</summary>
internal sealed class CyanTide
{
    internal const float Duration = 2f;
    private const float Margin = 56;
    private readonly Vector4[] _fronts = new Vector4[16];
    private readonly ColorRect _rim;
    private readonly ShaderMaterial _water;
    private static readonly Lazy<Shader> Water = new(() => new Shader { Code = Source });
    private int _next;
    private bool _dirty;

    internal CyanTide(DanmakuBulletField field,float width)
    {
        _water = new ShaderMaterial { Shader = Water.Value };
        _water.SetShaderParameter("width_px",width);
        _rim = new ColorRect
        {
            Name = "CyanThawRim", Material = _water, Visible = false,
            ZAsRelative = false, ZIndex = 190,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        field.Node.AddChild(_rim);
    }

    internal void Hit(Vector2 point,float when)
    {
        _fronts[_next++ % _fronts.Length] = new Vector4(point.X,point.Y,when,1);
        _dirty = true;
    }

    internal void Tick(Rect2 bounds,float age)
    {
        if (age >= Duration || !bounds.HasArea())
        {
            _rim.Hide();
            return;
        }
        var expanded = bounds.Grow(Margin);
        if (_rim.Size != expanded.Size)
        {
            _rim.Size = expanded.Size;
            _water.SetShaderParameter("field_size",bounds.Size);
            _water.SetShaderParameter("margin",Margin);
        }
        _rim.Position = expanded.Position;
        if (_dirty)
        {
            _water.SetShaderParameter("fronts",_fronts);
            _dirty = false;
        }
        _water.SetShaderParameter("clock",age);
        _water.SetShaderParameter("tint",Opacity(age));
        _rim.Show();
    }

    internal static float Opacity(float age) =>
        Mathf.SmoothStep(0,0.28f,age) * Mathf.SmoothStep(0,0.58f,Duration-age);

    internal void Dispose()
    {
        if (!GodotObject.IsInstanceValid(_rim)) return;
        _rim.Hide();
        _rim.QueueFree();
    }

    private const string Source = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform vec2 field_size;
        uniform float margin;
        uniform float width_px;
        uniform float clock;
        uniform float tint;
        uniform vec4 fronts[16];

        void fragment() {
            vec2 p = UV*(field_size+2.0*margin)-vec2(margin);
            vec2 outside = max(-p,p-field_size);
            float d = max(outside.x,outside.y);
            if (d<0.0) discard;
            vec2 edge = clamp(p,vec2(0),field_size);
            float impulse = 0.0;
            for (int i=0; i<16; i++) {
                vec4 f = fronts[i];
                float dist = length(f.xy-edge);
                float t = clock-f.z-dist/1420.0;
                if (f.w>0.0 && t>=0.0 && t<0.88) {
                    // A fast pressure hit and a smaller returning crest.
                    float push = sin(17.5*t)*exp(-5.4*t);
                    impulse += push * exp(-dist*0.0105);
                }
            }
            float kick = 1.0-exp(-max(0.0,impulse)*1.7);
            float x = edge.x+edge.y;
            float drift = sin(0.054*x-8.0*clock) + 0.55*sin(0.089*x+6.0*clock);
            float width = width_px + tint*(1.9+drift+33.0*kick);
            float y = d/width;
            if (y>1.0+9.0/width) discard;
            // Advect two differently scaled currents across the four sides.
            float a = sin(0.046*x-5.8*clock + drift*0.67);
            float b = sin(0.075*x+7.0*clock-0.8*a);
            float crest = 0.51+0.17*a+0.08*b;
            float curl = 0.68+0.12*b-0.09*a;
            float line = exp(-24.0*abs(y-crest)) + 0.8*exp(-27.0*abs(y-curl));
            float caustic = pow(max(0.0,1.0-abs(a+b)),5.0);
            vec3 col = mix(vec3(0.0,0.39,0.55),vec3(0.10,0.94,1.0),
                0.28+0.46*smoothstep(crest-0.08,crest+0.04,y)+0.23*caustic);
            col += vec3(0.32,0.70,0.67)*line;
            col += vec3(0.36,0.25,0.15)*kick;
            float foam = 1.0-smoothstep(0.8,2.1,abs(width-d-1.0));
            col = mix(col,vec3(0.87,1.0,1.0),max(foam,1.0-smoothstep(0.3,1.8,d)));
            float cover = 1.0-smoothstep(width-0.5,width+0.5,d);
            float halo = exp(-0.4*max(0.0,d-width));
            // The pocket watch discharges at the left midpoint. Split the
            // incoming light along both halves of the frame as time resumes.
            float along = abs(edge.y-field_size.y*0.5) + edge.x;
            if (edge.x >= field_size.x-0.01)
                along = field_size.x + field_size.y - abs(edge.y-field_size.y*0.5);
            float wave = along - clock * (field_size.x+field_size.y)/0.25;
            float intake = exp(-abs(wave)/62.0) * (1.0-smoothstep(0.12,0.26,clock));
            vec3 water = mix(vec3(0.12,0.88,1.0),col,cover);
            water = mix(water,vec3(0.53,1.0,1.0),intake*0.66);
            COLOR = vec4(water, max(tint*max(cover,halo*(0.2+0.5*kick)), intake*cover));
        }
        """;
}

using Godot;

namespace BBT_STR.Combat;

internal sealed partial class CyanPocketWatch
{
    private static readonly Lazy<Shader> Crystal = new(() => new Shader { Code = CrystalCode });

    // The oblique face, fluted case wall and overlying curved crystal are
    // evaluated together. No separate screen-texture passes are needed.
    private const string CrystalCode = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform vec2 slope;
        uniform float focal;
        uniform float roll;
        uniform float reveal;
        uniform float power;
        uniform vec4 quarters;
        uniform float strike;
        uniform float release_phase;
        uniform float thaw_silver = 0.0;
        uniform bool practice;
        uniform vec4 figures[8];
        uniform int figure_count;
        varying float opacity;
        const vec2 art_size = vec2(620.0,680.0);
        const vec2 origin = vec2(310.0,378.0);

        void vertex() {
            opacity = COLOR.a;
        }

        vec2 unproject(vec2 point, float cosine) {
            float v = dot(point,slope) / cosine;
            return (point + slope * (v / (1.0 + cosine))) / (1.0 + v / focal);
        }

        float shine(float d, float width) {
            float z = d / width;
            return 1.0 / (1.0 + z*z);
        }

        void fragment() {
            vec2 q = UV * art_size - origin;
            float c = sqrt(1.0 - dot(slope, slope));
            vec2 p = unproject(q,c);
            float r = length(p);
            vec2 radial = p / max(0.001,r);
            float angle = atan(radial.x, -radial.y + 0.00001);
            vec2 lamp = vec2(cos(roll+2.27), -sin(roll+2.27));
            float facing = dot(radial,lamp);
            float bevel = shine(facing-0.90,0.075) + 0.68*shine(facing+0.93,0.055);
            float sweep = dot(p,vec2(0.79,-0.61)) + slope.x*359.0 + 18.0;
            float window = shine(sweep,49.0);
            vec4 final_color;
            if (r > 249.8 && !(p.y < -224.0 && abs(p.x)<68.0)) {
                // Back rim is recessed. Projecting the thickness makes the
                // visible lip switch sides at the bottom of each swing.
                float rear = length(unproject(q*(1.0+46.0*c/focal) - 46.0*slope,c));
                if (rear>250.0 || reveal<0.001) discard;
                float wall = (r-249.8) / max(0.5,r-rear);
                float flute = 0.5+0.5*cos(angle*176.0);
                float silver = 0.16 + 0.23*flute + 0.29*bevel + 0.18*window;
                silver *= 0.62 + 0.38*sin(PI*wall);
                silver += 0.33*shine(wall-0.82,0.07) + 0.2*shine(wall-0.15,0.1);
                final_color = vec4(silver * vec3(0.83,0.93,1.0),reveal);
            } else {
                // The edges of the crystal refract more strongly than the centre.
                float lens = 1.0-smoothstep(187.0,199.0,r);
                float curvature = (r/199.0)*(r/199.0);
                vec2 uv = (origin + p - lens*(slope*6.0 + radial*curvature*2.1)) / art_size;
                vec4 face = texture(TEXTURE,uv);
                float a = face.a;
                vec3 rgb = face.rgb / max(a,0.01);
                float refract = lens * power * (0.29+0.71*window);
                vec2 shift = (radial*curvature + slope) * refract * 1.7 / art_size;
                rgb.r = mix(rgb.r, texture(TEXTURE,uv+shift).r,0.60*refract);
                rgb.b = mix(rgb.b, texture(TEXTURE,uv-shift).b,0.60*refract);
                float metal = smoothstep(195.0,202.0,r);
                float raised = smoothstep(0.12,0.65,max(rgb.r,rgb.g));
                float key = 0.86 + facing*0.13 + (0.65*bevel + window*0.33 - 0.16) * metal;
                rgb *= key;
                rgb += vec3(0.68,0.82,0.88)*raised*(bevel*0.16 + window*0.14)*reveal;
                // Burnished silver, bevel cuts and patina in the recesses.
                float lip = 0.75*shine(r-245.5,1.25)+0.34*shine(r-238.8,1.4)
                    + 0.4*shine(r-228.8,1.1)+0.24*shine(r-149.0,1.4);
                rgb += vec3(0.77,0.88,0.94) * lip*(0.22+0.78*bevel)*reveal;
                float hatch = 0.5+0.5*sin(1.22*p.x+1.37*p.y+sin(0.31*r));
                rgb *= 1.0 - 0.092*hatch*(1.0-raised);
                float glass = (window*0.132 + 0.15*shine(sweep-39.0,4.0)
                    + 0.055*shine(sweep+27.0,8.0)) * lens * reveal;
                vec3 prism = vec3(shine(sweep-44.0,3.0),shine(sweep-39.0,4.0),shine(sweep-34.0,3.0));
                rgb += glass*vec3(0.74,0.88,1.0)+prism*lens*power*0.115;
                rgb += vec3(0.52,0.77,0.83)*shine(r-196.5,1.55)*reveal*(0.05+0.22*bevel);

                // The blade travels counterclockwise from XII, consuming one
                // quarter at each reversal. The inlaid studs stay in the gaps.
                float sector = mod(-angle+TAU,TAU) * (4.0/TAU);
                float light = sector<1.0 ? quarters.x : sector<2.0 ? quarters.y :
                    sector<3.0 ? quarters.z : quarters.w;
                float gap = smoothstep(0.014,0.026,min(fract(sector),1.0-fract(sector)));
                float arc = light * gap * power * (1.0-smoothstep(2.2,3.4,abs(r-234.0)));
                vec3 cyan = vec3(0.14,0.91,0.96);
                rgb += cyan * shine(r-234.0,6.3) * gap * light * power * 0.24;
                rgb = mix(rgb,cyan,arc*0.91);
                float gem = shine(r,17.0) + 0.56*shine(length(p-vec2(0,-214)),7.0);
                rgb += cyan*gem*power*(0.17+0.37*strike+0.23*release_phase);
                float crest = shine(r-(234.0-119.0*strike),4.5)*strike*0.32;
                rgb += cyan*crest;
                final_color = vec4(clamp(rgb,vec3(0),vec3(1)),a);
            }

            // Reduce contrast only directly behind an actor. The action layer
            // stays above the watch, including the counter and the TP display.
            vec2 px = SCREEN_UV / SCREEN_PIXEL_SIZE;
            float shadow = 0.0;
            for (int i=0;i<8;i++) {
                if (i>=figure_count) break;
                vec4 h = figures[i];
                float radius = length((px-h.xy)*h.zw);
                shadow = max(shadow,1.0-smoothstep(0.65,1.55,radius));
            }
            final_color.rgb *= 1.0 - 0.53*shadow;
            if (practice || thaw_silver > 0.0) {
                vec3 col = final_color.rgb;
                float accent = smoothstep(0.13,0.38,min(col.g,col.b)-col.r);
                vec3 cool = vec3(0.79,0.87,0.92)*dot(col, vec3(0.299,0.587,0.114));
                vec3 silver = mix(cool,col,0.10+0.8*accent);
                final_color.rgb = practice ? silver : mix(col,silver,thaw_silver);
            }
            COLOR = vec4(final_color.rgb,final_color.a*opacity);
        }
        """;
}

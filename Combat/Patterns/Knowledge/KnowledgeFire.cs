namespace BBT_STR.Combat.Patterns;

internal static class KnowledgeFire
{
    // Sample the current room in polar coordinates around the live gel socket.
    // The stationary creature is composited separately above this screen pass.
    internal const string Pull = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D scene_tex : hint_screen_texture, repeat_disable, filter_linear;
        uniform vec2 eye;
        uniform float ratio;
        uniform float time;

        float rand(float x) {
            return fract(sin(x * 25.37 + 1.9) * 9673.41);
        }

        vec3 sample_room(vec2 p) {
            vec2 to_edge = min(p,vec2(1.)-p);
            float mask = smoothstep(0.,.055,min(to_edge.x,to_edge.y));
            return texture(scene_tex,p).rgb * mask;
        }

        void fragment() {
            vec2 shape=vec2(ratio,1.);
            vec2 p=(UV-eye)*shape;
            float r=max(.0001,length(p));
            float a=atan(p.y,p.x);
            float q=smoothstep(.0,.95,time);
            float at=smoothstep(.051,.097,r+smoothstep(.78,1.,time)*.13);
            float twist=q*(1.03+3.1*exp(-2.65*r));
            float spiral=a+twist;
            float phase=sin(spiral*3.+.21)*2.5+sin(spiral*9.-.18)*.38;
            float wind=(spiral+phase*.08)*37.0;
            float s=rand(floor(wind));
            float k=pow(max(0.,1.-abs(fract(wind)-.5)*2.),8.);
            float flock=.3+.6*sin(spiral*5.-r*3.+q)*sin(spiral*2.+.5);
            float stretch=q*q*at*(.76+flock*.65+.28*s);
            float ray=spiral-twist*(1.-at)+stretch*.09*sin(r*9.+s*3.);
            float dst=r+stretch*(.25+r*1.17)+smoothstep(.7,1.,time)*at*.63;
            vec2 dir=vec2(cos(ray),sin(ray))/shape;
            vec2 src=eye+dir*dst;
            vec3 light=sample_room(src)*.56;
            light+=sample_room(src+dir*.045*stretch)*.25;
            light+=sample_room(src-dir*.09*stretch)*.19;
            vec3 base=texture(scene_tex,SCREEN_UV).rgb;
            vec3 col=mix(base,light,smoothstep(.01,.25,time));
            vec3 mint=mix(vec3(.08,.58,.47),vec3(.6,1.,.72),s);
            float trail=exp(-2.1*r)*at*q*(.22+1.3*s);
            col+=trail*(.68*light+mint*.47)*(k*2.6+.28*pow(.5+.5*cos(wind*20.),6.));
            col+=vec3(.33,1.,.61)*exp(-abs(r-.063)*83.)*q*.72;
            COLOR=vec4(col*(1.-smoothstep(.82,1.,time)),1.);
        }
        """;

    // Each frame stores signed distance to its actual silhouette in alpha:
    // 0.5 on the boundary, ten byte values per texel, positive inside.
    private const string Edge = """
        shader_type canvas_item;
        render_mode unshaded;

        float distance_to_hand(float a) {
            return (a - .5) * 25.5;
        }
        """;

    internal const string Contour = Edge + """

        uniform float power;
        void fragment() {
            float d = distance_to_hand(COLOR.a);
            float aa = clamp(fwidth(d) * .52, .33, 1.6);
            float band = abs(d + .55);
            float line = 1. - smoothstep(1.16 - aa, 1.16 + aa, band);
            float lip = 1. - smoothstep(2.4 - aa, 2.4 + aa, band);
            float bloom = exp(-band * .31) * (1. - smoothstep(8., 12., band));
            vec3 tint = mix(vec3(.22, .97, .94), vec3(.79, 1., 1.), power);
            vec3 halo = mix(vec3(.0, .88, .91), vec3(.01, .11, .13), lip);
            float alpha = max(.58 * lip, (.62 + .29 * power) * bloom);
            COLOR = vec4(mix(halo, tint, line), mix(alpha, 1., line));
        }
        """;

    internal const string Palm = Edge + """

        uniform vec2 heart;
        uniform float rise;
        uniform float burn;
        varying vec2 local;

        void vertex() {
            local = VERTEX;
        }

        float noise2(vec2 p) {
            return fract(sin(dot(floor(p),vec2(34.7,81.2)))*3494.71);
        }

        float smoke(vec2 p) {
            vec2 w=fract(p);
            w=w*w*(3.-2.*w);
            return mix(mix(noise2(p),noise2(p+vec2(1.,0.)),w.x),
                       mix(noise2(p+vec2(0.,1.)),noise2(p+1.),w.x),w.y);
        }

        // Keep the larger palm in the same value range as the six painted
        // hands. Snap only the paint to the atlas, never the distance field
        // shared with the cyan lock. All 20 frames have the same grid origin.
        vec3 stone(vec3 paint, vec3 base, float d) {
            float l = dot(mix(base,paint,.85*smoothstep(.35,4.,d)),vec3(.30,.58,.12));
            // Compress the glossy fingernails into a few broad shadow planes.
            float value = .103 + l * (.82 - .28*l) - .032*smoothstep(.45,.84,l);
            float tone = mix(value, floor(value * 27. + .5) / 27., .68);
            return vec3(.984,.966,1.02)*tone;
        }

        void fragment() {
            vec2 p = local;
            float d = distance_to_hand(COLOR.a);
            float aa = clamp(fwidth(d) * .52, .33, 1.6);
            float alpha = smoothstep(-aa, aa, d) * smoothstep(.08, .74, rise);
            vec2 block = floor(UV / TEXTURE_PIXEL_SIZE * .25);
            vec2 q = (block * 4. + 2.) * TEXTURE_PIXEL_SIZE;
            vec2 step_px = TEXTURE_PIXEL_SIZE * 1.6;
            vec3 paint = .25 * (texture(TEXTURE,q+step_px).rgb + texture(TEXTURE,q-step_px).rgb
                         + texture(TEXTURE,q+vec2(step_px.x,-step_px.y)).rgb
                         + texture(TEXTURE,q+vec2(-step_px.x,step_px.y)).rgb);
            vec3 pixel = stone(paint, COLOR.rgb, d);
            float soul = exp(-length(p - heart) * .030);
            pixel += vec3(.31, .035, .053) * soul * smoothstep(.72, 1., rise);
            if (burn > .001 && alpha > 0.) {
                float rough=noise2(p/3.)*.06+smoke(p/9.)*.12+smoke(p/27.)*.19;
                float front=(193.-p.y)/489.+rough-burn*1.35;
                float rim=1.-smoothstep(.07,.205,front);
                float heat=1.-smoothstep(.012,.108,front);
                vec3 gold=mix(vec3(.78,.08,.015),vec3(1.,.66,.16),heat);
                vec3 charred=mix(pixel,vec3(.12,.065,.08),rim);
                pixel=mix(charred,gold,smoothstep(.12,.91,rim)*(.55+.57*noise2(p/4.)));
                pixel+=vec3(.69,.57,.32)*exp(-abs(front)*130.);
                alpha*=smoothstep(-.006,.012,front);
            }
            COLOR = vec4(pixel, alpha);
        }
        """;
}

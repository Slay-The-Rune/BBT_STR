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

    // Spine owns its mesh materials and refreshes them during drawing. Read
    // the live silhouettes against the black sky before the native flame pass.
    internal const string Palm = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D hand_screen : hint_screen_texture, repeat_disable, filter_linear;
        uniform vec2 center;
        uniform vec2 size;
        uniform float spread;
        uniform float clasp;

        float silhouette(vec2 uv) {
            vec3 c=texture(hand_screen,uv).rgb;
            float peak=max(max(c.r,c.g),c.b);
            float dark=min(min(c.r,c.g),c.b);
            return smoothstep(.024,.12,dark)*(1.-smoothstep(.085,.18,peak-dark));
        }

        void fragment() {
            vec2 p=(UV-center)*size;
            float m=silhouette(SCREEN_UV);
            vec3 base=texture(hand_screen,SCREEN_UV).rgb;
            float local=1.-smoothstep(220.,342.,length(p*vec2(1.,.79)));
            float back=1.-smoothstep(-230.,100.,p.y);
            float shadow=exp(-length((p-vec2(4.,-7.))*vec2(.86,1.08))*.0175);
            float finger=(1.-smoothstep(2.,108.,-p.y))*clasp;
            float rim=1.-silhouette(SCREEN_UV-vec2(3.2,4.2)/size);
            float depth=clamp(.65+.57*back+.17*sin(p.x*.026)-.21*finger,.36,1.36);
            vec3 shade=base*vec3(.98,.96,1.03)*depth;
            shade+=vec3(.36,.43,.42)*rim*(.28+back*.67);
            shade=mix(shade,shade*vec3(.55,.38,.48),shadow*clasp);
            shade+=vec3(.065,.092,.102)*clasp;
            shade+=vec3(.32,.048,.05)*exp(-length(p+vec2(0.,15.))*.032);
            COLOR=vec4(shade,m*local*spread);
        }
        """;

    internal const string Burn = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D room_tex : hint_screen_texture, repeat_disable, filter_nearest;
        uniform vec2 center;
        uniform vec2 size;
        uniform float burn;

        float noise2(vec2 p) {
            return fract(sin(dot(floor(p),vec2(34.7,81.2)))*3494.71);
        }

        float smoke(vec2 p) {
            vec2 w=fract(p);
            w=w*w*(3.-2.*w);
            return mix(mix(noise2(p),noise2(p+vec2(1.,0.)),w.x),
                       mix(noise2(p+vec2(0.,1.)),noise2(p+1.),w.x),w.y);
        }

        void fragment() {
            vec2 p=(UV-center)*size;
            vec3 pixel=texture(room_tex,SCREEN_UV).rgb;
            float hi=max(max(pixel.r,pixel.g),pixel.b);
            float lo=min(min(pixel.r,pixel.g),pixel.b);
            bool hand=abs(p.x)<310. && abs(p.y)<370.
                && hi>.018 && hi-lo<.18;
            if(!hand || burn<.001) {
                COLOR=vec4(0.);
            } else {
                float rough=noise2(p/3.)*.06+smoke(p/9.)*.12+smoke(p/27.)*.19;
                float front=(136.-p.y)/529.+rough-burn*1.35;
                float rim=1.-smoothstep(.07,.205,front);
                float heat=1.-smoothstep(.012,.108,front);
                vec3 gold=mix(vec3(.78,.08,.015),vec3(1.,.66,.16),heat);
                vec3 charred=mix(pixel,vec3(.12,.065,.08),rim);
                vec3 edge=mix(charred,gold,smoothstep(.12,.91,rim)*(.55+.57*noise2(p/4.)));
                edge+=vec3(.69,.57,.32)*exp(-abs(front)*130.);
                COLOR=vec4(edge*smoothstep(-.006,.012,front),1.);
            }
        }
        """;
}

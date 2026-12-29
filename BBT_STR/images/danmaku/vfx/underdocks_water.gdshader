shader_type canvas_item;
render_mode unshaded;

uniform vec2 extent;
uniform float level;
uniform float phase;
uniform vec2 impact = vec2(-10.0, 0.0);

float hash(vec2 p) {
    vec3 v = fract(p.xyx * vec3(0.1031, 0.11369, 0.13787));
    v += dot(v, v.yzx + 19.19);
    return fract((v.x + v.y) * v.z);
}

float glints(vec2 p, float t) {
    p.x += 6.0 * sin(0.05*p.y + t);
    p.y += 24.0*t;
    vec2 id = floor(p/42.0);
    float seed = hash(id);
    vec2 q = mod(p,42.0) - 8.0 - 26.0*vec2(seed,hash(id.yx + 8.0));
    float r = mix(0.6,3.1,pow(seed,5.0));
    float edge = 1.0 - smoothstep(0.08,1.0,abs(length(q)-r));
    return edge * (0.4 + 0.35*sin(t+seed*35.0) + 0.25*step(q.y,0.0));
}

void fragment() {
    vec2 p = floor(UV * extent);
    float t = phase;
    float since = t - impact.x;
    float behind = clamp(since - p.x/410.0, 0.0, 2.0);
    float swell = 2.1*sin(.044*p.x-2.4*t) + 1.3*sin(.083*p.x+3.1*t)
        - 10.0*sin(15.0*behind)*exp(-4.0*behind-.002*p.x);
    float depth = p.y - clamp(level+swell,level*.4,level*1.55);
    float z = clamp(depth/max(1.0,extent.y-level), 0.0, 1.0);
    float sun = p.x + .34*p.y + 5.0*sin(p.y*.055-t);
    float shaft = pow(.5+.5*sin(.06*sun+t+.8*sin(.12*sun-t)),5.0);
    float veil = (.5+.5*sin(.081*p.x+1.3*sin(.06*p.y+t)-1.2*t))
               * (.5+.5*sin(.129*p.y+.035*p.x+1.4*t));
    float ripple = length(vec2(p.x,p.y-impact.y)) - 410.0*since;
    float shock = (1.0-smoothstep(0.0,6.0,abs(ripple))) * exp(-3.0*since);
    float light = (.13*shaft+.11*veil)*(1.0-z) + .24*exp(-.09*max(depth,0.0)) + .22*shock;
    float crest = 1.0-smoothstep(.5,2.0,abs(depth));
    float foam = .55*crest + .16*step(.73,veil)*(1.0-smoothstep(0.0,8.0,depth));
    float flecks = .24*glints(p,t) + .10*glints(1.6*p+16.0,t*.75);
    vec3 water = mix(vec3(.08,.64,.68),vec3(.065,.25,.49),sqrt(z));
    vec3 hue = mix(water,vec3(.67,1.0,.95),clamp(light+foam+flecks,0.0,1.0));
    float alpha = .25 + light + foam + flecks;
    COLOR = vec4(hue, COLOR.a * smoothstep(-2.0,0.0,depth)*min(.88,alpha));
}

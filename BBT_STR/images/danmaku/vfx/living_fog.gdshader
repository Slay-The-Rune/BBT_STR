shader_type canvas_item;
render_mode unshaded;

uniform vec2 extent;
uniform vec2 heart;
uniform float time_s;
uniform float light_radius;
uniform float wall_depth;
uniform float fill;
uniform vec4 vent; // edge point and inward normal
uniform float swell;
uniform vec4 breach_a; // impact point, radius and age
uniform vec4 breach_b;

float hash(vec2 p) {
    vec3 n = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    n += dot(n, n.yzx + 33.33);
    return fract((n.x + n.y) * n.z);
}

float mist(vec2 v) {
    vec2 i = floor(v);
    vec2 f = fract(v);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1., 0.)), f.x),
               mix(hash(i + vec2(0., 1.)), hash(i + vec2(1.)), f.x), f.y);
}

float hole(vec2 p, vec4 blast, float n) {
    float t = blast.w;
    float r = blast.z * (1.0 - pow(max(0., 1. - 6. * t), 3.)) * (1.0 - smoothstep(1.25, 2.95, t));
    float d = length(p - blast.xy + vec2(0., 4. * t)) + n * 23.;
    return smoothstep(0., 8., r) * (1. - smoothstep(r - 4., r + 4., d));
}

void fragment() {
    vec2 p = floor(UV * extent) + .5;
    float t = time_s;
    vec2 q = p * 1.94 + vec2(7. * sin(p.y * .041 + t), 18. * t);
    float billow = mist(q / 61. + vec2(t * .22, 0.));
    float curl = mist(q / 27. + vec2(-t * .33, billow * 1.6));
    float grit = mist(q / 10. - vec2(0., t * .6));
    float n = .56 * billow + .29 * curl + .15 * grit - .5;

    // Cloud front propagates diagonally from the actual corner of the arena.
    float front = length(extent - p) + n * 48. - mix(-30., length(extent) + 42., fill);
    float cover = 1. - smoothstep(-22., 22., front);
    vec2 edge = min(p, extent - p);
    float distance_to_wall = min(edge.x, edge.y);
    vec2 v = p - vent.xy;
    float span = dot(v, vec2(-vent.w, vent.z));
    float bulge = (1. - smoothstep(0., 56., abs(span))) * (1. - smoothstep(48., 77., dot(v, vent.zw)));
    float lip = distance_to_wall - wall_depth - n * 25. - swell * bulge * 22.;
    float wall = 1. - smoothstep(-1., 2., lip);
    float torn = max(hole(p, breach_a, n), hole(p, breach_b, n));

    // A new vent grows back through an earlier breach on the same side.
    torn *= 1. - smoothstep(.08, .68, swell * bulge);

    vec2 h = p - heart;
    float d = length(h);
    float lens = d + 3. * n + .75 * sin(4. * t);
    float lit = 1. - smoothstep(.49 * light_radius, light_radius + 1., lens);
    float ring = 1. - smoothstep(0., 3., abs(lens - light_radius * .96));
    float core = 1. - smoothstep(0., light_radius, d);
    float angle = atan(h.y, h.x + .001);
    float rays = .5 + .5 * sin(9. * angle + .45 * t + sin(5. * angle));
    vec3 clear = vec3(.022, .025, .060);
    vec3 gas = vec3(.064, .052, .110) + vec3(.125, .095, .177) * n;
    gas += vec3(.070, .045, .087) * smoothstep(.46, .78, curl + .23 * billow);
    vec3 light = vec3(.088, .255, .37) * sqrt(core) * (.8 + .32 * rays);
    light += vec3(.15, .41, .47) * pow(core, 5.);
    light += vec3(.17, .46, .53) * ring * (.4 + curl * .6);
    vec3 air = mix(gas, clear, lit);
    air += vec3(.115, .085, .15) * (1. - smoothstep(1., 7., abs(lip)));
    // Thick smoke occludes even the brightest part of the SOUL's light.
    vec3 fog = mix(air + light, vec3(.004, .003, .010), wall);
    fog += vec3(.34, .15, .37) * swell * bulge * (1. - smoothstep(.5, 4., abs(lip)));
    vec3 clearing = clear + light + vec3(.084, .115, .16) * (.77 + .64 * n);
    fog = mix(fog, clearing, torn);
    fog += vec3(.3, .24, .38) * torn * (1. - torn) * 2.8;
    vec3 result = mix(clear + light, fog, cover);
    result += vec3(.094, .066, .16) * (1. - smoothstep(0., 18., abs(front)));
    COLOR = vec4(result, 1.) * COLOR;
}

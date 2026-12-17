shader_type canvas_item;
render_mode unshaded, blend_add;

// One clock for the whole illustration. A page change does not restart the currents.
uniform float step_time;
uniform float freeze_progress : hint_range(0.0, 1.0) = 0.0;
uniform bool portrait = false;
uniform bool lettering = false;
varying vec4 tint;

void vertex() {
    tint = COLOR;
}

float current(vec2 p) {
    float fold = sin(p.x * 0.082 + sin(p.y * 0.097)) * 3.4
               + sin(p.y * 0.096 - p.x * 0.154) * 1.6;
    float band = 0.52 + 0.20 * sin(0.18 * (p.y + fold * 2.0))
               + 0.16 * sin(0.59 * (p.y + fold) + p.x * 0.068)
               + 0.08 * cos(1.54 * (p.y - fold * 0.43))
               + 0.10 * sin(p.x * 0.055 + p.y * 0.08);
    return floor(clamp(band, 0.0, 1.0) * 11.0) / 11.0;
}

vec3 blue(float f) {
    vec3 col = mix(vec3(0.024, 0.052, 0.39), vec3(0.035, 0.32, 0.98), smoothstep(0.08, 0.59, f));
    col = mix(col, vec3(0.21, 0.83, 1.0), smoothstep(0.52, 0.83, f));
    return mix(col, vec3(0.86, 0.99, 1.0), smoothstep(0.79, 1.0, f));
}

// Crystal edges and the time at which each cell freezes are anchored to the original
// seal's texels. Each shard keeps those UVs, so no ice slides across a broken edge.
vec2 cell_seed(vec2 k) {
    vec3 v = fract(k.xyx * vec3(0.1031, 0.1030, 0.0973));
    v += dot(v, v.yzx + 33.33);
    return fract((v.xx + v.yz) * v.zy);
}

vec3 freeze_glass(vec2 p, vec3 water, float strength) {
    vec2 q = p / 6.0;
    vec2 tile = floor(q);
    vec2 local = fract(q);
    float nearest = 8.0;
    float next = 8.0;
    vec2 grain = vec2(0.0);
    for (int j = -1; j <= 1; j++) {
        for (int i = -1; i <= 1; i++) {
            vec2 neighbor = vec2(float(i), float(j));
            vec2 noise = cell_seed(tile + neighbor);
            vec2 d = neighbor + 0.12 + 0.76 * noise - local;
            float dist = dot(d, d);
            if (dist < nearest) {
                next = nearest;
                nearest = dist;
                grain = noise;
            } else {
                next = min(next, dist);
            }
        }
    }
    // A wandering front travels from the eye to the tips of the wings and the last step.
    vec2 from_eye = p - vec2(172.0, 116.0);
    float rim = length(from_eye * vec2(0.96, 1.0))
        + 5.0 * sin(from_eye.y * 0.13 + sin(from_eye.x * 0.07))
        + 6.0 * cos(from_eye.x * 0.11 - from_eye.y * 0.074)
        + 14.0 * (grain.x - 0.5);
    float front = strength * 240.0 - 20.0 - rim;
    float core = step(0.15, next - nearest);
    vec3 ice = mix(vec3(0.10, 0.76, 0.85), vec3(0.61, 0.97, 0.99), core);
    ice += vec3(0.08, 0.04, 0.02) * (grain.y - 0.5);
    float shine = 1.0 - smoothstep(0.0, 8.0, abs(front));
    return mix(water, ice, smoothstep(-2.0, 3.0, front)) + shine * vec3(0.46, 0.7, 0.7);
}

void fragment() {
    vec4 src = texture(TEXTURE, UV);
    float t = floor(step_time * 0.5);
    vec2 p = floor(UV / TEXTURE_PIXEL_SIZE);
    if (lettering) {
        // Use Godot's glyph coverage, keeping the 16px font independent of the wave.
        p = floor(FRAGCOORD.xy * 0.35);
    }
    float stream = current(p - vec2(t, t));
    vec3 col;
    float alpha = src.a * tint.a;
    if (lettering) {
        alpha = COLOR.a;
        col = mix(vec3(0.25, 0.73, 1.0), vec3(0.91, 1.0, 1.0), stream);
    } else if (portrait) {
        float light = dot(src.rgb, vec3(0.25, 0.60, 0.15));
        col = blue(light * 0.76 + stream * 0.36);
    } else {
        float counter = current(p + vec2(t, t) + vec2(7.0, 31.0));
        col = blue(stream * 0.84 + src.r * 0.28 + 0.09);
        if (src.r < 0.28) {
            col = blue(0.21 + 0.60 * counter);
        }
        if (src.g > 0.9) {
            col = mix(col, vec3(0.66, 0.98, 1.0), 0.72);
        }
        if (freeze_progress > 0.0 && src.a > 0.0) {
            if (src.r < 0.28) {
                col = mix(col, vec3(0.09, 0.47, 0.72), freeze_progress);
                alpha *= 1.0 - 0.55 * freeze_progress;
            } else {
                col = freeze_glass(p, col, freeze_progress);
            }
        }
    }
    COLOR = vec4(col * tint.rgb, alpha);
}

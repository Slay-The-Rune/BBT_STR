shader_type canvas_item;
render_mode unshaded, blend_add;

// One clock for the whole illustration. A page change does not restart the currents.
uniform float step_time;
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

void fragment() {
    vec4 src = texture(TEXTURE, UV);
    float t = floor(step_time * 0.5);
    vec2 p = floor(UV / TEXTURE_PIXEL_SIZE);
    if (lettering) {
        // The font atlas stores a distance field. Godot has already resolved glyph coverage in COLOR.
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
        col = blue(light * 0.9 + stream * 0.42);
    } else {
        float counter = current(p + vec2(t, t) + vec2(7.0, 31.0));
        col = blue(stream * 0.84 + src.r * 0.28 + 0.09);
        if (src.r < 0.28) {
            col = blue(0.21 + 0.60 * counter);
        }
        if (src.g > 0.9) {
            col = mix(col, vec3(0.66, 0.98, 1.0), 0.72);
        }
    }
    COLOR = vec4(col * tint.rgb, alpha);
}

shader_type canvas_item;
render_mode unshaded;

#include "res://BBT_STR/spine/punch_construct/weathering.gdshaderinc"

uniform float reach : hint_range(0.0, 1.0) = 0.0;
uniform float roll = -0.18;
uniform float side = 1.0;
uniform bool rear = false;
uniform float warning : hint_range(0.0, 1.0) = 0.0;

mat2 rotation(float angle) {
	float c = cos(angle), s = sin(angle);
	return mat2(vec2(c, s), vec2(-s, c));
}

float bevel(vec3 p, vec3 r, float radius) {
	vec3 q = abs(p) - r + radius;
	return length(max(q, 0.0)) + min(max(q.x, max(q.y, q.z)), 0.0) - radius;
}

float joint(float a, float b, float k) {
	float h = clamp(0.5 + 0.5 * (b - a) / k, 0.0, 1.0);
	return mix(b, a, h) - k * h * (1.0 - h);
}

float plate(vec3 p, vec3 h, float cut) {
	vec3 q = abs(p) - h;
	float a = max(q.x, max(q.y, q.z));
	float b = max(q.x + q.y, max(q.y + q.z, q.z + q.x));
	return -joint(-a, -(b + cut) * 0.70710678, 0.073);
}

// Local +Y points from wrist to knuckles, +Z out of the back of the hand.
// Three separate crests, curled fingertips and a thumb crossing underneath.
float distance_to_hand(vec3 p) {
	vec3 hand = p;
	hand.x *= 1.0 + 0.17 * clamp(-hand.y + 0.12, 0.0, 1.0);
	hand.z += 0.27 * hand.x * hand.x + 0.13 * hand.y * hand.y;
	hand.y += 0.064 * hand.x - 0.11 * hand.z;
	float d = bevel(hand - vec3(-0.023, -0.187, 0.07), vec3(0.797, 0.708, 0.512), 0.298);
	float wrist = bevel(p - vec3(-0.027, -0.699, 0.025), vec3(0.514, 0.371, 0.37), 0.211);
	d = joint(d, wrist, 0.105);
	for (int i = 0; i < 3; i++) {
		float j = float(i) - 1.0;
		float outside = max(j, 0.0);
		vec3 q = p - vec3(0.518 * j, 0.33 - 0.142 * outside - 0.014 * j * j, 0.037 - 0.108 * j * j);
		q.xy = rotation(-0.07 * j) * q.xy;
		q.yz = rotation(0.092 + 0.102 * outside) * q.yz;
		q.x *= 1.0 - 0.23 * q.z;
		q.y += 0.69 * q.z * q.z + 0.39 * q.x * q.x;
		q.x += j * 0.049 * q.z;
		q.z += 0.104 * q.y * q.y - 0.043 * q.x * j;
		vec3 half_size = vec3(0.294 - 0.011 * outside, 0.461 - 0.039 * outside, 0.516 - 0.034 * outside);
		float crest = mix(plate(q, half_size, 0.099), bevel(q, half_size, 0.174), 0.65);
		float curl = bevel(q - vec3(0.011, -0.106, -0.302), vec3(0.233, 0.304, 0.24), 0.161);
		d = joint(d, joint(crest, curl, 0.056), 0.053);
	}
	vec3 t = p - vec3(-0.698, -0.114, -0.219);
	t.yz = rotation(0.85) * t.yz;
	float base = bevel(t, vec3(0.22, 0.456, 0.259), 0.153);
	vec3 tip = p - vec3(-0.278, 0.077, -0.621);
	tip.xy = rotation(-0.33) * tip.xy;
	float thumb = bevel(tip, vec3(0.531, 0.222, 0.166), 0.138);
	return joint(d, joint(base, thumb, 0.103), 0.038);
}

float hash(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.11369, 0.13787));
	p3 += dot(p3, p3.yzx + 19.19);
	return fract((p3.x + p3.y) * p3.z);
}

float noise2(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

vec3 normal(vec3 p) {
	vec2 k = vec2(0.007, -0.007);
	return normalize(k.xyy * distance_to_hand(p + k.xyy)
		+ k.yyx * distance_to_hand(p + k.yyx)
		+ k.yxy * distance_to_hand(p + k.yxy)
		+ k.xxx * distance_to_hand(p + k.xxx));
}

vec3 shade(vec3 p, vec3 view, vec3 light, vec3 up) {
	vec3 n = normal(p);
	vec2 coord = p.xy + p.z * vec2(-0.721, 1.142);
	float cloud = noise2(coord * 4.2) - 0.5;
	float grain = noise2(coord * vec2(32.0, 24.0)) - 0.5;
	float brushed = noise2(coord * vec2(18.0, 5.0) + 0.6 * grain) - 0.5;
	float texture_v = cloud * 0.027 + grain * 0.01 + brushed * 0.015;
	float ao = clamp(distance_to_hand(p + n * 0.155) / 0.155, 0.0, 1.0);
	float cavity = clamp(distance_to_hand(p + n * 0.059) / 0.059, 0.0, 1.0);
	float lit = dot(n, light);
	float wrap = clamp(0.37 + 0.52 * lit + 0.14 * dot(n, up) + texture_v, 0.0, 1.0);
	vec3 gold = mix(vec3(0.428, 0.333, 0.197), vec3(0.679, 0.599, 0.398), smoothstep(0.0, 0.58, wrap));
	gold = mix(gold, vec3(0.872, 0.803, 0.565), smoothstep(0.61, 0.96, wrap));
	float spec = pow(max(0.0, dot(n, normalize(light + view))), 19.0);
	gold += vec3(0.069, 0.062, 0.044) * smoothstep(0.48, 0.86, spec + texture_v * 4.0);
	gold += texture_v * 0.68;
	gold *= 0.56 + 0.28 * ao + 0.16 * cavity;
	gold -= vec3(0.056, 0.066, 0.048) * (1.0 - smoothstep(0.67, 0.91, ao));
	float rim = 1.0 - max(0.0, dot(n, view));
	gold += vec3(0.049, 0.068, 0.085) * rim * rim;
	if (rear) {
		vec2 plate = p.xy * vec2(0.88, 0.96) + vec2(0.14, -0.22)*p.z;
		float edge = smoothstep(0.39,0.72,p.y);
		gold = weather(gold, plate + vec2(side*7.44, 1.02), 0.32 + edge*0.59);
		float gash = min(score(plate,vec2(-0.46,0.39),vec2(-0.13,-0.19)),
						 score(plate,vec2(-0.30,0.29),vec2(-0.03,-0.14)));
		if (side > 0.0) gold = fissure(gold, gash);
	}
	return gold;
}

// Transform rays into hand space, keeping the light in screen space when
// mirroring. Neither guard nor the fully extended hand exposes the palm.
void fragment() {
	vec2 uv = (UV - vec2(0.5)) * 2.95;
	float feather = clamp(length(dFdx(uv)), 0.004, 0.018);
	if (dot(uv, uv) > 1.75) discard;
	uv.y = -uv.y;
	uv.x *= side;
	mat2 twist = rotation(rear ? mix(0.38, -0.22, reach) : mix(0.38, 2.91, reach));
	mat2 lift = rotation(rear ? mix(0.216, 1.04, reach) : -mix(0.216, 1.132, reach));
	mat2 spin = rotation(-roll);
	vec3 x = vec3(spin * vec2(1, 0), 0);
	vec3 y = vec3(spin * vec2(0, 1), 0);
	vec3 z = vec3(0, 0, 1);
	x.yz = lift * x.yz;
	y.yz = lift * y.yz;
	z.yz = lift * z.yz;
	x.zx = twist * x.zx;
	y.zx = twist * y.zx;
	z.zx = twist * z.zx;
	mat3 inv = mat3(x, y, z);
	vec3 origin = inv * vec3(uv, 3.6);
	vec3 ray = inv * normalize(vec3(uv * 0.064, -1.0));
	float dist = 2.16;
	// At a grazing angle the ray can run along a fingertip until the
	// step budget is spent. Keep the closest surface for edge coverage.
	float closest = 1.0;
	vec3 p = vec3(0.0);
	for (int i = 0; i < 48; i++) {
		vec3 q = origin + ray * dist;
		float d = distance_to_hand(q);
		if (d < closest) {
			closest = d;
			p = q;
		}
		if (d < 0.0025 || dist > 5.1) break;
		dist += d * 0.81;
	}
	if (closest > feather) discard;
	vec3 light = inv * normalize(vec3(-0.59 * side, 1.0, 0.48));
	vec3 color = shade(p, -ray, light, y);
	color = mix(color, vec3(1.0, 0.86, 0.51) + 0.33 * color, warning);
	COLOR = vec4(color, 1.0 - smoothstep(0.0025, feather, closest));
}

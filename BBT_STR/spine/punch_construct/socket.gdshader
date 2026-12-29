shader_type canvas_item;
render_mode unshaded;

#include "res://BBT_STR/spine/punch_construct/weathering.gdshaderinc"

// Local XY is the back of the shell. The glass, its bezel and both shoulder
// horns turn in depth with the chassis. The heart lives behind the bezel.
uniform sampler2D soul : filter_nearest, repeat_disable;
uniform vec3 turn;
uniform float pulse;
uniform float impact;

mat2 spin(float a) {
	float c = cos(a), s = sin(a);
	return mat2(vec2(c, s), vec2(-s, c));
}

vec3 into_body(vec3 v) {
	v.xy = spin(turn.z) * v.xy;
	v.yz = spin(-turn.x) * v.yz;
	v.zx = spin(-turn.y) * v.zx;
	return v;
}

float ring(vec2 p, vec2 center, vec2 size, float bevel) {
	vec2 q = abs(p - center) - size + bevel;
	return length(max(q, 0.0)) + min(0.0, max(q.x, q.y)) - bevel;
}

float hull(vec3 p) {
	vec2 a = vec2(length(p.xy), p.z);
	// The cavity has a flat recessed seat. A rounded cast rim protects it.
	float shell = max(length(p * vec3(0.95, 0.99, 1.34)) - 1.0, min(0.737 - a.x, p.z - 0.527)) * 0.74;
	float rim = ring(a, vec2(0.709, 0.545), vec2(0.111, 0.131), 0.048);
	float lip = ring(a, vec2(0.672, 0.663), vec2(0.046, 0.022), 0.017);
	float equator = ring(a, vec2(1.005, -0.073), vec2(0.049, 0.096), 0.022);
	vec3 q = vec3(abs(p.x), p.yz) - vec3(0.862, 0.78, 0.018);
	q.xy = spin(0.622) * q.xy;
	float horn = max(length(q.xz) + q.y * 0.32 - 0.097, abs(q.y) - 0.283);
	// Snap the port horn and bite a chunk out of the lower starboard rim.
	if (p.x < 0.0) horn = max(horn, q.y + 0.048 + q.x*0.45 - 0.024*sin(q.z*53.0));
	float body = min(min(min(rim, lip), shell), min(horn, equator));
	vec3 pit = p - vec3(0.814,-0.575,0.338);
	float chip = max(abs(pit.x + 0.51*pit.y),abs(pit.y - 0.34*pit.x)*1.3);
	return max(body, min(0.19 - chip, p.z - 0.19));
}

vec3 normal_at(vec3 p) {
	vec2 k = vec2(0.005, -0.005);
	return normalize(k.xyy * hull(p + k.xyy) + k.yyx * hull(p + k.yyx)
		+ k.yxy * hull(p + k.yxy) + k.xxx * hull(p + k.xxx));
}

float grain(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.11369, 0.13787));
	p3 += dot(p3, p3.yzx + 19.19);
	return fract((p3.x + p3.y) * p3.z);
}

vec3 brass(vec3 n, vec3 v, vec3 l, vec3 p) {
	float diffuse = clamp(dot(n, l) * 0.52 + 0.46, 0.0, 1.0);
	vec3 c = mix(vec3(0.41,0.323,0.195), vec3(0.694,0.59,0.384), smoothstep(0.0,0.68,diffuse));
	c = mix(c, vec3(0.862,0.792,0.553), smoothstep(0.65,1.0,diffuse));
	float spec = pow(max(0.0, dot(normalize(l + v), n)), 26.0);
	c += 0.08 * smoothstep(0.18,0.92,spec);
	vec2 brush = p.xy + 0.14 * p.z;
	c += (grain(floor(brush * 11.0)) - 0.5) * 0.024;
	c += (grain(floor(brush * 27.0)) - 0.5) * 0.029;
	c += vec3(0.035,0.076,0.097) * pow(1.0 - max(0.0, dot(v, n)), 2.0);
	return c;
}

void fragment() {
	vec2 uv = (UV - 0.5) * vec2(3.2, -3.2);
	vec3 eye = into_body(vec3(uv, 2.0));
	vec3 ray = into_body(vec3(0.0, 0.0, -1.0));
	float best = 1.0;
	vec3 p = eye;
	float travel = 0.76;
	for (int i = 0; i < 42; ++i) {
		vec3 q = eye + ray * travel;
		float d = hull(q);
		if (d < best) {
			best = d;
			p = q;
		}
		if (d < 0.002 || travel > 3.22) break;
		travel += d * 0.94;
	}
	if (best > 0.012) discard;
	float r = length(p.xy);
	vec3 n = normal_at(p);
	vec3 light = into_body(normalize(vec3(-0.64, 1.0, 0.55)));
	vec3 c = brass(n, -ray, light, p);
	float angle = atan(p.y, p.x);
	if (r < 0.601 && p.z > 0.40 && p.z < 0.54) {
		vec3 red = vec3(1.0,0.04,0.07);
		vec2 coord = vec2(p.x, -p.y) / (0.874 + 0.016 * pulse) + vec2(0.50,0.49);
		// redheart.png already contains a black contour. Preserve it during a hit.
		vec4 sprite = texture(soul, coord);
		float inside = float(max(abs(coord.x - 0.5), abs(coord.y - 0.5)) < 0.5);
		c = vec3(0.079,0.054,0.089) + red * (0.40 + pulse * 0.07) * exp(-5.0 * r * r);
		c += vec3(0.32,0.075,0.048) * smoothstep(0.50,0.57,r);
		c += vec3(0.24,0.09,0.11) * smoothstep(0.14,0.5,p.y) * smoothstep(0.04,0.08,abs(p.x + p.y * 0.55));
		vec3 flash = mix(sprite.rgb, vec3(1.0,0.91,0.74), impact * sprite.r);
		c = mix(c, flash, inside * sprite.a);
	} else if (r < 0.823 && p.z > 0.45) {
		if (r < 0.633) c *= 0.69;
		if (r > 0.715 && r < 0.770) {
			c = vec3(0.38,0.243,0.166);
			if (abs(sin(2.0 * angle)) > 0.62) c = vec3(0.96,0.24,0.13) * (0.83 + 0.12 * pulse);
		}
		c += vec3(0.086,0.008,0.006) * exp(-21.0 * abs(r - 0.732));
	} else if (r < 1.065) {
		float seam = abs(sin(3.0 * angle + 1.5708));
		c *= mix(0.65,1.0,smoothstep(0.023,0.061,seam));
		if (abs(p.z + 0.08) < 0.06) c *= 0.52;
		float stud = length(vec2(r - 0.916, sin(angle * 3.0) * 0.32));
		if (stud < 0.056) c *= 0.30 + 0.74 * smoothstep(0.018,0.033,stud);
		c *= 0.76 + 0.24 * smoothstep(0.806,0.883,r);
	}
	if (r >= 0.601) {
		vec2 uvw = p.xy + p.z*vec2(0.19,-0.14);
		float exposed = smoothstep(0.81,0.97,r) + (1.0-smoothstep(0.0,0.039,abs(r-0.799))) * 0.5;
		c = weather(c, uvw + vec2(3.72,1.01), exposed);
		if (r > 0.83 && p.x > 0.57 && p.y < -0.33 && p.z < 0.23)
			c = mix(vec3(0.07,0.082,0.085), vec3(0.29,0.207,0.144), step(0.0,sin(p.y*64.0)));
		float split = min(score(p.xy,vec2(-0.84,0.49),vec2(-0.67,0.44)),
			score(p.xy,vec2(-0.67,0.44),vec2(-0.68,0.33)));
		split = min(split,score(p.xy,vec2(-0.68,0.33),vec2(-0.532,0.36)));
		split = min(split,score(p.xy,vec2(-0.73,0.46),vec2(-0.68,0.59)));
		split = min(split,score(p.xy,vec2(0.78,-0.46),vec2(0.61,-0.41)));
		c = fissure(c,split);
		c += vec3(0.39,0.093,0.052) * impact;
	}
	COLOR = vec4(c, 1.0 - smoothstep(0.002, 0.012, best));
}

shader_type canvas_item;
render_mode unshaded;

float hash(vec2 p) {
	vec3 v = fract(vec3(p.xyx) * vec3(0.1031, 0.11369, 0.13787));
	v += dot(v, v.yzx + 19.19);
	return fract((v.x + v.y) * v.z);
}

void fragment() {
	vec2 v = UV - vec2(0.5, 0.32);
	float glow = exp(-5.0 * dot(v, v));
	float x = (UV.x + UV.y * 0.34) * 28.0;
	float ray = sin(x) * 0.48 + sin(x * 1.2) * 0.28 + sin(x * 2.17) * 0.21;
	vec3 bg = vec3(0.031, 0.061, 0.093) + vec3(0.052, 0.147, 0.173) * glow;
	bg += vec3(0.025, 0.064, 0.069) * (1.0 - UV.y) * (0.46 + 0.54 * ray);

	vec2 p = UV * vec2(33, 28);
	vec2 cell = floor(p);
	vec2 s = vec2(hash(cell + 0.7), hash(cell + 0.6));
	float mote = 1.0 - smoothstep(0.006, 0.069, length(fract(p) - 0.25 - 0.5 * s));
	bg += vec3(0.4, 0.88, 1.0) * mote * smoothstep(0.76, 1.0, hash(cell)) * 0.23;
	bg += vec3(0.009, 0.027, 0.040) * exp(-13.0 * abs(UV.y - 0.91));
	COLOR = vec4(bg, 1.0);
}

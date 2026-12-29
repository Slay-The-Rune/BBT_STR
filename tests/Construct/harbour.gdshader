shader_type canvas_item;
render_mode unshaded;
uniform float time_sec;
uniform float hurt;
uniform float contact;

float hash(vec2 p) {
	vec3 a = fract(vec3(p.xyx) * vec3(0.1031, 0.11369, 0.13787));
	a += dot(a, a.yzx + 19.19);
	return fract((a.x + a.y) * a.z);
}

float dust(vec2 p, float scale) {
	vec2 q = p * scale;
	q.y += time_sec * 0.18;
	q.x += 0.16 * sin(q.y * 0.31 + time_sec);
	vec2 cell = floor(q);
	vec2 offset = vec2(hash(cell + 0.7), hash(cell + 0.6));
	float d = length(fract(q) - 0.2 - 0.6 * offset);
	return (1.0 - smoothstep(0.001, 0.066, d)) * smoothstep(0.72, 1.0, hash(cell));
}

void fragment() {
	vec2 p = (UV - vec2(0.5, 0.34)) * vec2(1.6, 1.0);
	float t = time_sec;
	float halo = exp(-dot(p,p)*3.62);
	float x = (p.x + p.y * 0.26) * 32.0;
	float ray = sin(x + t * 0.27) * 0.48 + sin(x * 1.2 - t * 0.25) * 0.28 + sin(x * 2.31) * 0.21;
	vec3 bg = vec3(0.027,0.052,0.081) + vec3(0.061,0.159,0.194) * halo;
	bg += vec3(0.014,0.062,0.068) * (1.0 - UV.y) * (0.53 + 0.47*ray);
	vec2 side = vec2(abs(p.x), UV.y);
	float post = smoothstep(0.45,0.46,side.x) * (1.0 - smoothstep(0.481,0.488,side.x));
	float floor_y = side.y - 0.72 - 0.14*side.x;
	bg += vec3(0.039,0.070,0.101)*exp(-9.0*abs(floor_y));
	bg *= 1.0 - 0.55*post*smoothstep(0.29,0.34,side.y)*(1.0-smoothstep(0.02,0.06,floor_y));
	// Brass posts and ropes fall into shadow behind the fighters.
	for (int i = 0; i < 3; i++) {
		float y = 0.372 + 0.108 * float(i) - 0.077*side.x*side.x
			+ max(0.0,side.x - 0.468) * (0.26 + 0.22*float(i));
		bg *= 1.0 - 0.41 * exp(-189.0*abs(side.y-y));
		bg += vec3(0.027,0.033,0.041) * exp(-300.0*abs(side.y-y+0.006));
	}
	bg += vec3(0.37,0.26,0.094) * exp(-80.0*length(vec2(side.x-0.465,side.y-0.306)));
	bg += vec3(0.37,0.86,1.0) * (dust(p, 23.0) * 0.32 + dust(p, 34.0)*0.10);
	bg *= 1.0 - smoothstep(0.36,0.98,UV.y)*0.66;
	bg += vec3(0.26,0.022,0.005)*hurt*smoothstep(0.09,0.69,length(p));
	bg += vec3(0.081,0.064,0.038)*contact*halo;
	COLOR = vec4(bg,1.0);
}

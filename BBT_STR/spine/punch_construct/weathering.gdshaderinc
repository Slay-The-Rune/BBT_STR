// Salt, oxidation and bright exposed metal. Coordinates are tied to the
// cast part or its own UVs so the damage does not slide as the shell turns.
float salt_hash(vec2 p) {
	vec3 v = fract(vec3(p.xyx) * vec3(0.1135, 0.1197, 0.1091));
	v += dot(v, v.yzx + 13.31);
	return fract((v.x + v.y) * v.z);
}

float salt_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = smoothstep(vec2(0.0), vec2(1.0), fract(p));
	return mix(mix(salt_hash(i), salt_hash(i + vec2(1.0,0.0)), f.x),
		mix(salt_hash(i + vec2(0.0,1.0)), salt_hash(i + 1.0), f.x), f.y);
}

float damage_field(vec2 p) {
	return 0.56 * salt_noise(p*3.65 + 0.6) + 0.27 * salt_noise(p*9.1)
		+ 0.17 * salt_noise(p*26.0);
}

float score(vec2 p, vec2 a, vec2 b) {
	vec2 v = b-a;
	float t = clamp(dot(p-a,v) / dot(v,v),0.0,1.0);
	return length(p-a-t*v);
}

vec3 fissure(vec3 base, float distance_to_cut) {
	vec3 edge = mix(base, vec3(0.93, 0.76, 0.47), 0.56*(1.0-smoothstep(0.020,0.036,distance_to_cut)));
	return mix(edge, vec3(0.22,0.151,0.102), 1.0-smoothstep(0.009,0.022,distance_to_cut));
}

vec3 weather(vec3 base, vec2 p, float exposure) {
	float scale = damage_field(p);
	float wear = scale + exposure * 0.127 - 0.008;
	float scratches = salt_noise(vec2(p.x + p.y * 0.5, p.y) * vec2(27.0, 4.6));
	vec3 c = base * (0.91 + 0.11*scratches + 0.11*scale);
	float stain = smoothstep(0.45,0.70,wear);
	c = mix(c, c * vec3(0.66,0.50,0.36), 0.71 * stain);
	float verdigris = smoothstep(0.43,0.73,salt_noise(p*2.35 + 14.32));
	vec3 corrosion = mix(vec3(0.395,0.223,0.123), vec3(0.238,0.364,0.333), verdigris);
	float edge = smoothstep(0.640,0.674,wear) * (1.0-smoothstep(0.669,0.7,wear));
	c += vec3(0.13,0.101,0.048) * edge;
	c = mix(c, corrosion * (0.85 + 0.41*scratches), smoothstep(0.667,0.718,wear));
	c = mix(c, vec3(0.132,0.107,0.089), smoothstep(0.75,0.88,wear));
	return c;
}

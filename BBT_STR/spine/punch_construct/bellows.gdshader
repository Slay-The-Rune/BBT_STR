shader_type canvas_item;
render_mode unshaded;

uniform float ridges;

void fragment() {
	float x = UV.y * 2.0 - 1.0;
	float z = sqrt(max(0.0,1.0-x*x));
	float f = fract(ridges * UV.x + 0.18*z);
	float groove = smoothstep(0.04,0.23,f)*(1.0-smoothstep(0.83,1.0,f));
	float shine = 0.13 * smoothstep(0.48,0.91,f) * groove;
	vec3 rubber = mix(vec3(0.118,0.144,0.167),vec3(0.391,0.435,0.477),z*z*(0.59+0.41*groove));
	rubber += vec3(0.12,0.13,0.14) * max(0., 1.0 - abs(x+0.28)*4.6)*groove;
	rubber *= 0.84 + shine;
	COLOR = vec4(rubber,1.0-smoothstep(0.9,1.0,abs(x)));
}

shader_type canvas_item;
render_mode unshaded;

// A tapered metal cuff spanning the two ends of an articulated arm.
// The bands wrap around its projected cylinder even as the elbow folds.
uniform float lateral;
uniform float turn;
uniform float hit;
uniform bool shoulder = false;

void fragment() {
	vec2 p = vec2(UV.x * 2.0 - 1.0, UV.y);
	float u = p.y;
	float r = 0.82 + 0.113 * sin(3.14159 * (u - 0.07));
	r += 0.044 * sin(6.8*u + lateral) * sign(p.x);
	if (shoulder) r = 0.91 - 0.16 * u;
	float x = p.x / r;
	float z = sqrt(max(0.0, 1.0 - x*x));
	float t = u - 0.092 * (z - 0.62);
	vec2 q = abs(vec2(x, (t-0.5)*2.24)) - vec2(0.70,0.65);
	float d = length(max(q, vec2(0.0))) + min(0.0, max(q.x, q.y)) - 0.282;
	if (d > 0.022) discard;
	vec2 light = vec2(-0.62, -0.82);
	vec2 axis = vec2(cos(turn), sin(turn));
	float diffuse = dot(light,axis) * x * 0.58 + 0.74 * z;
	diffuse += 0.22 * (1.0 - smoothstep(0.09,0.165,t));
	float tex = sin(p.x * 9.2 + t * 5.1) * 0.043 + sin(28.0 * x + t * 17.6) * 0.02;
	tex += sin(47.0 * x + sin(30.0*t) * 0.9) * 0.032;
	vec3 c = mix(vec3(0.42,0.33,0.19),vec3(0.78,0.687,0.449),smoothstep(-0.08,0.99,diffuse+tex));
	c += vec3(0.103,0.10,0.078) * smoothstep(0.80,0.99,diffuse + tex);
	c *= 0.79 + 0.21 * smoothstep(0.0,0.15,-d);
	c *= 0.60 + 0.4 * smoothstep(0.04,0.24,t);
	if (t > 0.75) c *= 0.91;
	if (abs(t - 0.75) < 0.011) c *= 0.68;
	if (abs(t - 0.724) < 0.014) c += 0.07;
	if (!shoulder) {
		if (t < 0.135 || t > 0.872) c *= 0.71;
		if (abs(t - 0.337) < 0.089) c = vec3(0.28,0.086,0.062) * (z+0.5);
		if (abs(t - 0.337) < 0.058) c = mix(vec3(0.51,0.086,0.087),vec3(0.94,0.30,0.187),clamp(diffuse,0.,1.));
		if (abs(t - 0.3) < 0.01) c += 0.19;
	} else if (abs(t-0.19)<0.024) {
		c *= 0.58;
	}
	float bolt = length(vec2(x-lateral*0.33, (t-0.558)*3.0));
	if (bolt < 0.131) c *= 0.55 + 0.51 * smoothstep(0.046,0.103,bolt);
	COLOR = vec4(c + hit*vec3(0.32,0.066,0.03), 1.0-smoothstep(-0.018,0.018,d));
}

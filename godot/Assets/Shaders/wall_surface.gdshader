// Wall faces. The colour comes from the per-instance colour and the finish from the per-instance custom
// data: 0 painted plaster, 1 brick, 2 profiled metal cladding, 3 painted blockwork. Patterns are drawn
// from world position, so courses run unbroken along a wall and round its corners.
shader_type spatial;
render_mode cull_back;

// For a single piece of wall (above a door, below a window) that carries no per-instance data.
uniform int fixed_pattern = -1;
uniform vec3 fixed_colour : source_color = vec3(1.0);

varying vec3 world_pos;
varying vec3 world_normal;
varying float pattern_id;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	pattern_id = INSTANCE_CUSTOM.x;
}

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

// Bricks or blocks of the given size in half-bond. Returns the mortar amount and the cell id.
float courses(vec2 uv, vec2 size, float mortar, out vec2 cell) {
	float row = floor(uv.y / size.y);
	vec2 q = vec2(uv.x + mod(row, 2.0) * size.x * 0.5, uv.y);
	cell = vec2(floor(q.x / size.x), row);
	vec2 d = abs(fract(q / size - 0.5) - 0.5) * size;
	vec2 aa = fwidth(q);
	vec2 l = 1.0 - smoothstep(vec2(mortar * 0.5) - aa, vec2(mortar * 0.5) + aa, d);
	float fade = clamp(1.0 - max(aa.x / size.x, aa.y / size.y) * 3.0, 0.0, 1.0);
	return max(l.x, l.y) * fade;
}

void fragment() {
	vec3 surface = fixed_pattern >= 0 ? fixed_colour : COLOR.rgb;
	int pattern = fixed_pattern >= 0 ? fixed_pattern : int(pattern_id + 0.5);
	vec3 n = abs(world_normal);
	bool top = n.y > 0.7;
	// Distance along the wall and height up it.
	vec2 uv = vec2(n.x > n.z ? world_pos.z : world_pos.x, world_pos.y);
	float px = max(fwidth(uv.x), fwidth(uv.y));
	float fine = clamp(1.0 - px * 14.0, 0.0, 1.0);
	float rough = 0.9;

	if (top) {
		// The cut top of a lowered wall, and copings: plain and a little darker.
		surface *= 0.8;
	} else if (pattern == 1) {
		vec2 cell;
		float m = courses(uv, vec2(0.225, 0.075), 0.01, cell);
		surface *= 0.8 + 0.4 * hash(cell);
		surface *= 1.0 + (hash(floor(uv * 160.0)) - 0.5) * 0.12 * fine;
		surface = mix(surface, vec3(0.72, 0.7, 0.66), m * 0.85);
		rough = 0.95;
	} else if (pattern == 2) {
		// Vertical profiled sheets: a ridge every 0.25 m and a sheet joint every 1 m.
		float ridge = abs(fract(uv.x / 0.25) - 0.5) * 2.0;
		surface *= 0.86 + 0.2 * smoothstep(0.15, 0.6, ridge);
		float seam = 1.0 - smoothstep(0.0, 0.012 + fwidth(uv.x), abs(fract(uv.x - 0.5) - 0.5));
		surface = mix(surface, surface * 0.6, seam * fine);
		rough = 0.45;
		METALLIC = 0.35;
	} else if (pattern == 3) {
		vec2 cell;
		float m = courses(uv, vec2(0.44, 0.215), 0.012, cell);
		surface *= 0.95 + 0.08 * hash(cell);
		surface *= 1.0 + (hash(floor(uv * 120.0)) - 0.5) * 0.08 * fine;
		surface = mix(surface, surface * 0.8, m);
		rough = 0.92;
	} else {
		// Painted plaster: very slightly uneven, with a darker skirting at the foot of the wall.
		surface *= 0.97 + 0.05 * noise(uv * 1.5);
		float skirting = 1.0 - smoothstep(0.1, 0.1 + fwidth(uv.y), uv.y);
		surface = mix(surface, surface * 0.72, skirting * clamp(1.0 - px * 6.0, 0.0, 1.0));
		rough = 0.85;
	}

	ALBEDO = surface;
	ROUGHNESS = rough;
}

// The land around the plot: a street on every side with pavements, and grass beyond. One plane, drawn from
// world position, so it follows the plot when it grows. The same distances are used by
// godot/Scripts/Views/NeighbourhoodView.cs to place houses, trees, lamps and traffic.
shader_type spatial;
render_mode cull_back;

uniform vec2 plot = vec2(48.0, 32.0);
uniform vec3 grass : source_color = vec3(0.29, 0.45, 0.22);

const float VERGE = 0.6;        // pavement between the plot and the road
const float ROAD_END = 7.6;     // far kerb
const float PATH_END = 9.8;     // far edge of the far pavement

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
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

float fbm(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 4; i++) {
		v += a * noise(p);
		p *= 2.03;
		a *= 0.5;
	}
	return v;
}

float line(float d, float width, float aa) {
	return 1.0 - smoothstep(width * 0.5 - aa, width * 0.5 + aa, abs(d));
}

void fragment() {
	vec2 p = world_pos.xz;
	// How far outside the plot this point is on each axis: negative inside its span.
	vec2 out_by = max(-p, p - plot);
	float px = max(fwidth(p.x), fwidth(p.y));
	float fine = clamp(1.0 - px * 14.0, 0.0, 1.0);
	float coarse = clamp(1.0 - px * 2.5, 0.0, 1.0);

	bool road_x = out_by.x > VERGE && out_by.x < ROAD_END;     // a street running along Z
	bool road_z = out_by.y > VERGE && out_by.y < ROAD_END;     // a street running along X
	bool path_x = out_by.x > 0.0 && out_by.x < PATH_END;
	bool path_z = out_by.y > 0.0 && out_by.y < PATH_END;
	vec3 surface;
	float rough = 0.95;

	if (road_x || road_z) {
		float stone = hash(floor(p * 45.0));
		surface = vec3(0.062, 0.064, 0.069);
		surface *= 0.85 + 0.45 * stone * fine + 0.2 * (1.0 - fine);
		surface *= 0.86 + 0.26 * fbm(p * 0.35);
		if (road_x != road_z) {
			float across = road_x ? out_by.x : out_by.y;
			float along = road_x ? p.y : p.x;
			vec2 other = vec2(road_x ? out_by.y : out_by.x);
			float middle = (VERGE + ROAD_END) * 0.5;
			// Worn wheel tracks.
			float lane = abs(across - middle) - 1.75;
			surface *= 1.0 + 0.10 * exp(-pow(abs(lane) - 0.75, 2.0) * 9.0);
			float paint = line(across - middle, 0.12, px) * step(fract(along / 6.0), 0.45);
			// Give-way lines where the streets meet, and double yellow lines beside the plot.
			bool near_junction = other.x > -2.0 && other.x < PATH_END + 1.5;
			if (near_junction) paint = 0.0;
			float give_way = max(line(other.x + 0.2, 0.18, px), line(other.x - PATH_END + 1.5, 0.18, px)) * step(fract(across / 0.9), 0.6);
			paint = max(paint, give_way);
			float yellow = max(line(across - ROAD_END + 0.25, 0.08, px), line(across - ROAD_END + 0.45, 0.08, px));
			if (near_junction) yellow = 0.0;
			float wear = 0.65 + 0.35 * noise(p * 5.0);
			surface = mix(surface, vec3(0.62), paint * wear * coarse);
			surface = mix(surface, vec3(0.55, 0.36, 0.03), yellow * wear * coarse);
		}
		rough = 0.88;
	} else if (path_x || path_z) {
		// Paving slabs with a pale kerb against the road.
		vec2 cell = floor(p / 0.6);
		surface = vec3(0.33, 0.32, 0.30) * (0.88 + 0.2 * hash(cell));
		vec2 g = abs(fract(p / 0.6 - 0.5) - 0.5) * 0.6;
		surface *= 1.0 - 0.4 * (1.0 - smoothstep(0.004, 0.012 + px, min(g.x, g.y))) * coarse;
		surface *= 0.92 + 0.14 * fbm(p * 0.8);
		float to_road = 1000.0;
		if (path_x && !(out_by.y > VERGE && out_by.y < ROAD_END)) to_road = min(abs(out_by.x - VERGE), abs(out_by.x - ROAD_END));
		if (path_z && !(out_by.x > VERGE && out_by.x < ROAD_END)) to_road = min(to_road, min(abs(out_by.y - VERGE), abs(out_by.y - ROAD_END)));
		if (to_road < 0.16) surface = vec3(0.46, 0.45, 0.43) * (0.92 + 0.1 * hash(floor(p / 0.9)));
	} else {
		surface = grass;
		surface *= 0.84 + 0.32 * fbm(p * 0.22);
		surface *= 1.0 + (hash(floor(p * 40.0)) - 0.5) * 0.18 * fine;
		surface = mix(surface, surface * vec3(1.18, 1.06, 0.72), smoothstep(0.52, 0.8, fbm(p * 0.08 + 7.0)) * 0.7);
		rough = 1.0;
	}

	ALBEDO = surface;
	ROUGHNESS = rough;
	SPECULAR = 0.2;
}

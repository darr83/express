// Ground and floor surfaces. One material serves every finish: the colour comes from the per-instance
// colour and the pattern from the per-instance custom data, and everything is drawn from world position
// so neighbouring tiles join without seams. An anti-aliased construction grid can be laid over the top:
// major lines every 1 m (floor tiles and wall segments), minor lines every 0.5 m (equipment snapping).
shader_type spatial;
render_mode cull_back;

uniform vec3 line_color : source_color = vec3(1.0, 1.0, 1.0);
uniform float grid_strength : hint_range(0.0, 1.0) = 0.35;
uniform float minor_strength : hint_range(0.0, 1.0) = 0.12;
uniform float roughness : hint_range(0.0, 1.0) = 0.75;
uniform vec3 base_tint : source_color = vec3(1.0, 1.0, 1.0);
// Pattern used when the mesh carries no per-instance data: 0 vinyl, 1 ceramic tile, 2 wood planks,
// 3 concrete, 4 paving slabs, 5 tarmac, 6 grass.
uniform int fixed_pattern = -1;

varying vec3 world_pos;
varying float pattern_id;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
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

// 1 on a joint between cells of the given size, 0 elsewhere, anti-aliased.
float joint(vec2 p, vec2 cell, float width) {
	vec2 q = p / cell;
	vec2 w = fwidth(q);
	vec2 d = abs(fract(q - 0.5) - 0.5) * cell;
	vec2 aa = w * cell;
	vec2 l = 1.0 - smoothstep(vec2(width * 0.5) - aa, vec2(width * 0.5) + aa, d);
	float fade = clamp(1.0 - max(w.x, w.y) * 2.0, 0.0, 1.0);
	return max(l.x, l.y) * fade;
}

float grid_line(vec2 p, float spacing) {
	vec2 q = p / spacing;
	vec2 w = fwidth(q);
	vec2 g = abs(fract(q - 0.5) - 0.5) / max(w, vec2(0.0001));
	float l = 1.0 - min(min(g.x, g.y), 1.0);
	// Fade the lines out when they become denser than the pixels can show.
	float density = max(w.x, w.y);
	return l * clamp(1.0 - density * 2.5, 0.0, 1.0);
}

void fragment() {
	vec3 surface = COLOR.rgb * base_tint;
	vec2 p = world_pos.xz;
	int pattern = fixed_pattern >= 0 ? fixed_pattern : int(pattern_id + 0.5);
	float rough = roughness;
	float spec = 0.5;
	// Detail fades with distance so nothing shimmers when zoomed right out.
	float px = max(fwidth(p.x), fwidth(p.y));
	float fine = clamp(1.0 - px * 14.0, 0.0, 1.0);
	float coarse = clamp(1.0 - px * 2.5, 0.0, 1.0);

	if (pattern == 0) {
		// Sheet vinyl: a faint fleck and soft sheen.
		float fleck = hash(floor(p * 90.0));
		surface *= 1.0 + (fleck - 0.5) * 0.10 * fine;
		surface *= 0.97 + 0.06 * fbm(p * 0.8);
		// Laid as 0.5 m tiles: hairline joints and the slightest change of shade from tile to tile.
		surface *= 0.975 + 0.04 * hash(floor(p / 0.5)) * coarse;
		surface = mix(surface, surface * 0.86, joint(p, vec2(0.5), 0.006) * fine);
		rough = 0.32;
	} else if (pattern == 1) {
		// Ceramic tiles, 0.5 m, with grout and a slight change of shade from tile to tile.
		vec2 cell = floor(p / 0.5);
		surface *= 0.95 + 0.08 * hash(cell);
		surface *= 0.98 + 0.04 * fbm(p * 6.0) * fine;
		float grout = joint(p, vec2(0.5), 0.012);
		surface = mix(surface, surface * 0.62, grout);
		rough = mix(0.22, 0.8, grout);
	} else if (pattern == 2) {
		// Planks 0.2 m wide and 1.2 m long, each row offset from the last.
		float row = floor(p.y / 0.2);
		vec2 q = vec2(p.x + hash(vec2(row, 3.0)) * 1.2, p.y);
		vec2 cell = vec2(floor(q.x / 1.2), row);
		surface *= 0.86 + 0.26 * hash(cell);
		float grain = fbm(vec2(q.x * 3.0, q.y * 60.0) + hash(cell) * 20.0);
		surface *= 1.0 + (grain - 0.5) * 0.22 * fine;
		float gap = joint(q, vec2(1.2, 0.2), 0.006);
		surface = mix(surface, surface * 0.5, gap);
		rough = 0.45;
	} else if (pattern == 3) {
		// Sealed concrete: clouded, with saw-cut joints every 4 m.
		surface *= 0.88 + 0.22 * fbm(p * 0.7);
		surface *= 1.0 + (hash(floor(p * 60.0)) - 0.5) * 0.08 * fine;
		surface = mix(surface, surface * 0.7, joint(p, vec2(4.0), 0.01));
		rough = 0.6;
	} else if (pattern == 4) {
		// Paving slabs 0.5 m square, laid half-bond.
		float row = floor(p.y / 0.5);
		vec2 q = vec2(p.x + mod(row, 2.0) * 0.25, p.y);
		vec2 cell = vec2(floor(q.x / 0.5), row);
		surface *= 0.88 + 0.2 * hash(cell);
		surface *= 1.0 + (hash(floor(p * 70.0)) - 0.5) * 0.14 * fine;
		surface = mix(surface, surface * 0.55, joint(q, vec2(0.5), 0.014));
		rough = 0.92;
	} else if (pattern == 5) {
		// Tarmac: coarse aggregate.
		float stone = hash(floor(p * 55.0));
		surface *= 0.8 + 0.5 * stone * fine + 0.2 * (1.0 - fine);
		surface *= 0.92 + 0.14 * fbm(p * 0.5);
		rough = 0.95;
	} else if (pattern == 6) {
		// Grass: patches of lighter and darker growth, the faintest mowing lines and a fine blade texture.
		float stripe = smoothstep(0.42, 0.58, abs(fract(p.y / 5.0) - 0.5) * 2.0) * 2.0 - 1.0;
		surface *= 1.0 + stripe * 0.012 * coarse;
		surface *= 0.86 + 0.28 * fbm(p * 0.35);
		surface *= 1.0 + (hash(floor(p * 40.0)) - 0.5) * 0.18 * fine;
		surface = mix(surface, surface * vec3(1.16, 1.06, 0.72), smoothstep(0.55, 0.8, fbm(p * 0.13 + 7.0)) * 0.6);
		rough = 1.0;
		spec = 0.1;
	}

	float major = grid_line(p, 1.0) * grid_strength;
	float minor = grid_line(p, 0.5) * minor_strength;
	float amount = max(major, minor);
	// Dark lines on light floors, light lines on dark ones, so the grid is always readable.
	float luminance = dot(surface, vec3(0.299, 0.587, 0.114));
	vec3 lines = mix(line_color, vec3(0.0), step(0.55, luminance));
	ALBEDO = mix(surface, lines, amount);
	ROUGHNESS = rough;
	SPECULAR = spec;
}

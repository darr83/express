// Ground and floor surface with an anti-aliased construction grid.
// Major lines every 1 m (floor tiles / wall segments), minor lines every 0.5 m (equipment snapping).
// The surface colour comes from the per-instance colour so one material serves every floor finish.
shader_type spatial;
render_mode cull_back;

uniform vec3 line_color : source_color = vec3(1.0, 1.0, 1.0);
uniform float grid_strength : hint_range(0.0, 1.0) = 0.35;
uniform float minor_strength : hint_range(0.0, 1.0) = 0.12;
uniform float roughness : hint_range(0.0, 1.0) = 0.75;
uniform vec3 base_tint : source_color = vec3(1.0, 1.0, 1.0);

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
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
	float major = grid_line(world_pos.xz, 1.0) * grid_strength;
	float minor = grid_line(world_pos.xz, 0.5) * minor_strength;
	float amount = max(major, minor);
	// Dark lines on light floors, light lines on dark ones, so the grid is always readable.
	float luminance = dot(surface, vec3(0.299, 0.587, 0.114));
	vec3 lines = mix(line_color, vec3(0.0), step(0.55, luminance));
	ALBEDO = mix(surface, lines, amount);
	ROUGHNESS = roughness;
}

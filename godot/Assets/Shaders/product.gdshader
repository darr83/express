shader_type spatial;
// Packs on the shelves. Each pack shape (art/Blender/_Scripts/generate_placeholders.py, packs) fills a unit
// cube and marks its faces through V of the UV as part / 8:
//   0 body, 1 label, 2 cap or lid, 3 bare metal, 4 tray, 5 printed (a label panel is drawn on the sides)
// The instance colour is the product's own colour; custom x is how many units one stacked box stands for.

varying vec3 local_pos;
varying vec3 local_normal;
varying vec3 base;
varying float part;
varying float stack;

void vertex() {
	part = floor((1.0 - UV.y) * 8.0);
	local_pos = VERTEX;
	local_normal = NORMAL;
	base = COLOR.rgb;
	stack = max(1.0, INSTANCE_CUSTOM.x);
}

void fragment() {
	vec3 label = mix(base, vec3(1.0), 0.72);
	vec3 accent = base * 0.5;
	vec3 colour = base;
	float rough = 0.55;
	float metal = 0.0;

	if (part < 0.5) {
		rough = 0.35;
	} else if (part < 1.5) {
		colour = label;
		if (fract(local_pos.y * 3.0 + 0.55) < 0.16) colour = accent;
		rough = 0.6;
	} else if (part < 2.5) {
		colour = accent;
		rough = 0.4;
	} else if (part < 3.5) {
		colour = vec3(0.72, 0.74, 0.76);
		metal = 0.9;
		rough = 0.3;
	} else if (part < 4.5) {
		colour = vec3(0.03, 0.03, 0.035);
		rough = 0.45;
	} else {
		float unit = fract((local_pos.y + 0.5) * stack);
		if (abs(local_normal.y) > 0.75) {
			colour = mix(base, vec3(1.0), 0.12);
		} else {
			float across = abs(local_normal.x) > abs(local_normal.z) ? local_pos.z : local_pos.x;
			if (abs(across) < 0.37 && unit > 0.20 && unit < 0.76) {
				colour = label;
				if (unit > 0.27 && unit < 0.37) colour = accent;
			}
			if (stack > 1.5 && unit < 0.035) colour = base * 0.6;
		}
	}

	ALBEDO = colour;
	ROUGHNESS = rough;
	METALLIC = metal;
	SPECULAR = 0.4;
}

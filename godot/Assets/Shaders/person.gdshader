shader_type spatial;
// One shared figure for every customer and member of staff, drawn with a MultiMesh.
//
// The mesh (art/Blender/_Scripts/generate_placeholders.py, person) marks each face through its UV:
//   U = limb / 8   0 body, 1 left leg, 2 right leg, 3 left arm, 4 right arm
//   V = part / 8   0 top, 1 trousers, 2 skin, 3 hair, 4 shoes, 5 sleeves
// Per person the game sends:
//   instance colour rgb   colour of the top (linear)
//   instance colour a     a packed tabard colour, or 1 or less for none
//   custom x, y, z        packed colours of trousers, skin and hair
//   custom w              walk cycle: phase (0..10) + 10 * stride (0..100) + 2000 when carrying a box
// so the walk needs no skeleton and a whole crowd is one draw call.

const float HIP_HEIGHT = 0.86;
const float SHOULDER_HEIGHT = 1.40;

varying vec3 part_colour;
varying float part_roughness;

vec3 unpack(float v) {
	float r = floor(v / 16384.0);
	float g = floor(mod(v, 16384.0) / 128.0);
	float b = mod(v, 128.0);
	vec3 srgb = vec3(r, g, b) / 127.0;
	return pow(srgb, vec3(2.2));
}

void swing(inout vec3 v, inout vec3 n, float pivot, float angle) {
	float c = cos(angle);
	float s = sin(angle);
	float y = v.y - pivot;
	v = vec3(v.x, pivot + y * c - v.z * s, y * s + v.z * c);
	n = vec3(n.x, n.y * c - n.z * s, n.y * s + n.z * c);
}

void vertex() {
	int limb = int(floor(UV.x * 8.0));
	int part = int(floor((1.0 - UV.y) * 8.0));

	float w = INSTANCE_CUSTOM.w;
	bool carrying = w >= 2000.0;
	if (carrying) w -= 2000.0;
	float phase = mod(w, 10.0);
	float stride = floor(w / 10.0) / 100.0;
	float step_swing = sin(phase) * stride;

	if (limb == 1) swing(VERTEX, NORMAL, HIP_HEIGHT, -0.60 * step_swing);
	if (limb == 2) swing(VERTEX, NORMAL, HIP_HEIGHT, 0.60 * step_swing);
	if (limb == 3 || limb == 4) {
		float angle = carrying ? -1.15 : (limb == 3 ? 0.50 : -0.50) * step_swing;
		swing(VERTEX, NORMAL, SHOULDER_HEIGHT, angle);
	}
	// A slight bounce on each step.
	VERTEX.y += abs(cos(phase)) * 0.025 * stride;

	part_roughness = 0.85;
	if (part == 0 || part == 5) {
		part_colour = COLOR.rgb;
		if (part == 0 && COLOR.a > 1.5 && VERTEX.y > 0.98 && VERTEX.y < 1.43) part_colour = unpack(COLOR.a);
	} else if (part == 1) {
		part_colour = unpack(INSTANCE_CUSTOM.x);
	} else if (part == 2) {
		part_colour = unpack(INSTANCE_CUSTOM.y);
		part_roughness = 0.6;
	} else if (part == 3) {
		part_colour = unpack(INSTANCE_CUSTOM.z);
		part_roughness = 0.55;
	} else {
		part_colour = vec3(0.02, 0.02, 0.025);
		part_roughness = 0.5;
	}
}

void fragment() {
	ALBEDO = part_colour;
	ROUGHNESS = part_roughness;
	SPECULAR = 0.35;
}

shader_type spatial;
// One shared figure for every customer and member of staff, drawn with a MultiMesh.
//
// The mesh (art/Blender/_Scripts/world_models.py, person) marks each face through its UV:
//   U = (limb + 16 * group + 0.5) / 256     which joint moves it, and which optional set of parts it is in
//   V = (part + 0.5) / 16                   what it is made of
// Per person the game sends (godot/Scripts/Views/PersonFigure.cs):
//   instance colour rgb   colour of the top (linear)
//   instance colour a     a packed tabard colour, 1 for short sleeves, 0 for long ones
//   custom x, y, z        packed colours of trousers, skin and hair
//   custom w              walk phase (0..127) + 128 * stride (0..15) + 2048 * pose + 8192 * hair style + 65536 * extras
// so the walk needs no skeleton and a whole crowd is one draw call.

const float HIP = 0.88;
const float KNEE = 0.47;
const float SHOULDER = 1.39;
const float ELBOW = 1.10;

varying flat vec3 part_colour;
varying flat float part_roughness;

vec3 unpack(float v) {
	vec3 srgb = vec3(floor(v / 16384.0), floor(mod(v, 16384.0) / 128.0), mod(v, 128.0)) / 127.0;
	return pow(srgb, vec3(2.2));
}

// Turns a point about a sideways axis through (height, depth). Positive swings the lower end backwards.
void swing(inout vec3 v, inout vec3 n, vec2 pivot, float angle) {
	float c = cos(angle);
	float s = sin(angle);
	float y = v.y - pivot.x;
	float z = v.z - pivot.y;
	v = vec3(v.x, pivot.x + y * c - z * s, pivot.y + y * s + z * c);
	n = vec3(n.x, n.y * c - n.z * s, n.y * s + n.z * c);
}

void vertex() {
	int code = int(UV.x * 256.0);
	int limb = code % 16;
	int group = code / 16;
	int part = int((1.0 - UV.y) * 16.0);

	int w = int(INSTANCE_CUSTOM.w + 0.5);
	float phase = float(w & 127) / 128.0 * TAU;
	float stride = float((w >> 7) & 15) / 15.0;
	int pose = (w >> 11) & 3;
	int hair = (w >> 13) & 7;
	int extras = (w >> 16) & 31;
	bool skirt = (extras & 1) != 0;
	bool jacket = (extras & 2) != 0;

	bool shown = group == 0 || (group <= 5 ? group == hair : (extras & (1 << (group - 6))) != 0);
	float turn = sin(phase) * stride;

	// Legs: the knee bends as the foot comes through.
	if (limb == 1 || limb == 5) {
		if (limb == 5) swing(VERTEX, NORMAL, vec2(KNEE, 0.0), (0.06 + 0.85 * max(0.0, cos(phase))) * stride);
		swing(VERTEX, NORMAL, vec2(HIP, 0.0), -0.40 * turn - 0.06 * stride);
	} else if (limb == 2 || limb == 6) {
		if (limb == 6) swing(VERTEX, NORMAL, vec2(KNEE, 0.0), (0.06 + 0.85 * max(0.0, -cos(phase))) * stride);
		swing(VERTEX, NORMAL, vec2(HIP, 0.0), 0.40 * turn - 0.06 * stride);
	} else if (limb == 3 || limb == 4 || limb == 7 || limb == 8) {
		bool left = limb == 3 || limb == 7;
		float shoulder = (left ? 0.34 : -0.34) * turn;
		float elbow = -0.16 - 0.26 * stride;
		if (pose == 1) {
			shoulder = -0.42;
			elbow = -1.12;
		} else if (pose == 2) {
			shoulder = -0.42;
			elbow = -0.80;
		} else if (pose == 3 && !left) {
			shoulder = 0.10 * turn;
			elbow = -0.12;
		}
		if (limb >= 7) swing(VERTEX, NORMAL, vec2(ELBOW, 0.0), elbow);
		swing(VERTEX, NORMAL, vec2(SHOULDER, 0.0), shoulder);
	} else if (limb == 0 && group == 6) {
		// A skirt sways with the step.
		VERTEX.z += -turn * 0.05 * smoothstep(0.95, 0.5, VERTEX.y);
	}

	// The body leans into the walk and rises on each step.
	if (VERTEX.y > HIP) VERTEX.z += (VERTEX.y - HIP) * 0.045 * stride;
	VERTEX.y += (abs(cos(phase)) * 0.022 - 0.012) * stride;
	if (!shown) VERTEX = vec3(0.0, 1.0, 0.0);

	vec3 top = COLOR.rgb;
	vec3 skin = unpack(INSTANCE_CUSTOM.y);
	vec3 hair_colour = unpack(INSTANCE_CUSTOM.z);
	bool tabard = COLOR.a > 1.5;
	part_roughness = 0.88;
	part_colour = top;
	if (part == 0) {
		if (group == 7) part_colour = vec3(0.78, 0.78, 0.76);
		else if (tabard && VERTEX.y > 0.98 && VERTEX.y < 1.43) part_colour = unpack(COLOR.a);
	} else if (part == 1) {
		part_colour = skirt && limb != 0 ? skin : unpack(INSTANCE_CUSTOM.x);
	} else if (part == 2) {
		part_colour = skin;
		part_roughness = 0.55;
	} else if (part == 3) {
		part_colour = hair_colour;
		part_roughness = 0.5;
	} else if (part == 4) {
		part_colour = (extras & 4) != 0 ? vec3(0.62, 0.62, 0.60) : vec3(0.028, 0.024, 0.022);
		part_roughness = 0.45;
	} else if (part == 6) {
		part_colour = COLOR.a > 0.5 && !tabard && !jacket ? skin : top;
	} else if (part == 7) {
		part_colour = vec3(0.012, 0.010, 0.010);
		part_roughness = 0.12;
	} else if (part == 8) {
		part_colour = min(hair_colour * 0.6, skin * 0.45);
	} else if (part == 9) {
		part_colour = unpack(INSTANCE_CUSTOM.x);
	} else if (part == 11) {
		part_colour = top * 0.62;
	} else if (part == 12) {
		part_colour = vec3(0.02);
		part_roughness = 0.2;
	} else if (part == 13) {
		part_colour = skirt ? skin : unpack(INSTANCE_CUSTOM.x);
	} else if (part == 14) {
		part_colour = skin * vec3(0.72, 0.42, 0.40);
	}
}

void fragment() {
	ALBEDO = part_colour;
	ROUGHNESS = part_roughness;
	SPECULAR = 0.35;
	// Skin and cloth pick up a little light at the edges, which lifts people off the floor behind them.
	RIM = 0.25;
	RIM_TINT = 0.6;
}

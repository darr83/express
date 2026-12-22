shader_type spatial;
// Packs on the shelves. Each pack shape (art/Blender/_Scripts/product_packs.py) fills a unit cube and marks its
// faces through the UV: U = (span + 0.5) / 16 is the band of height the label covers, V = (part + 0.5) / 16 is
// what the face is made of. Custom x is how many units one stacked box stands for, custom y the product.
// The labels come from tools/generate_packaging.py: the top three quarters of a cell are the main panel, the
// rest is a strip for the edge or top of the pack.

uniform sampler2D facts : source_color, filter_nearest, repeat_disable;
uniform sampler2DArray labels : source_color, filter_linear_mipmap_anisotropic, repeat_disable;

const vec2 SPANS[16] = vec2[16](
	vec2(-0.5, 0.5), vec2(-0.28, 0.10), vec2(-0.46, 0.46), vec2(-0.34, 0.14), vec2(-0.5, 0.38), vec2(-0.36, 0.0), vec2(-0.40, 0.18), vec2(-0.38, 0.05),
	vec2(-0.46, 0.26), vec2(-0.36, -0.02), vec2(-0.44, 0.44), vec2(-0.5, 0.43), vec2(-0.5, 0.28), vec2(-0.5, 0.5), vec2(-0.38, 0.04), vec2(-0.36, 0.16));

varying vec3 local_pos;
varying vec3 local_normal;
varying flat int part;
varying flat int span;
varying flat float stack;
varying flat float layer;
varying flat int flags;
varying flat vec3 body;
varying flat vec3 cap;
varying flat vec3 contents;
varying flat float tone;

void vertex() {
	part = int((1.0 - UV.y) * 16.0);
	span = int(UV.x * 16.0);
	local_pos = VERTEX;
	local_normal = NORMAL;
	tone = COLOR.r;
	stack = max(1.0, INSTANCE_CUSTOM.x);
	int product = int(INSTANCE_CUSTOM.y + 0.5);
	body = texelFetch(facts, ivec2(product, 0), 0).rgb;
	cap = texelFetch(facts, ivec2(product, 1), 0).rgb;
	contents = texelFetch(facts, ivec2(product, 2), 0).rgb;
	// The last row holds numbers, not a colour: undo the sRGB conversion the sampler applied.
	vec3 raw = texelFetch(facts, ivec2(product, 3), 0).rgb;
	raw = mix(raw * 12.92, 1.055 * pow(max(raw, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), raw));
	layer = floor(raw.r * 255.0 + 0.5) + 256.0 * floor(raw.g * 255.0 + 0.5);
	flags = int(raw.b * 255.0 + 0.5);
}

vec3 print_main(vec2 uv, vec2 dx, vec2 dy) {
	uv = clamp(uv, vec2(0.004), vec2(0.996));
	return textureGrad(labels, vec3(uv.x, uv.y * 0.75 * 0.992, layer), dx * vec2(1.0, 0.75), dy * vec2(1.0, 0.75)).rgb;
}

vec3 print_strip(vec2 uv, vec2 dx, vec2 dy) {
	uv = clamp(uv, vec2(0.004), vec2(0.996));
	return textureGrad(labels, vec3(uv.x, 0.755 + uv.y * 0.243, layer), dx * vec2(1.0, 0.25), dy * vec2(1.0, 0.25)).rgb;
}

// The back-of-pack panel on the narrow side: a white table of small print and a barcode.
vec3 side_panel(vec2 uv, vec3 ground) {
	if (uv.x < 0.14 || uv.x > 0.86) return ground;
	if (uv.y > 0.16 && uv.y < 0.60) {
		float line = fract((uv.y - 0.16) * 20.0);
		return vec3(line < 0.35 && uv.x > 0.20 && uv.x < 0.80 ? 0.35 : 0.86);
	}
	if (uv.y > 0.70 && uv.y < 0.88) {
		float bar = fract(sin(floor(uv.x * 34.0) * 12.9898) * 43758.5453);
		return vec3(bar > 0.5 && uv.x > 0.22 && uv.x < 0.78 ? 0.04 : 0.88);
	}
	return ground;
}

void fragment() {
	bool printed = (flags & 4) != 0;
	bool flat_pack = (flags & 1) != 0;
	bool deep = (flags & 2) != 0;
	vec3 colour = body;
	float rough = 0.42;
	float metal = 0.0;

	vec2 band = SPANS[span];
	float raw_y = (local_pos.y + 0.5) * stack;
	float unit = stack > 1.5 ? fract(raw_y) - 0.5 : local_pos.y;
	float down = 1.0 - (unit - band.x) / (band.y - band.x);
	float slope = stack / (band.y - band.x);
	vec2 dyv = vec2(dFdx(local_pos.y), dFdy(local_pos.y)) * -slope;
	vec3 px = dFdx(local_pos);
	vec3 py = dFdy(local_pos);
	vec3 n = abs(local_normal);

	if (part == 1) {
		// A label wrapped round, printed twice so there is always one facing the aisle.
		float turn = atan(local_pos.x, local_pos.z) / PI + 0.5;
		float r2 = max(0.0001, dot(local_pos.xz, local_pos.xz)) * PI;
		float tx = (px.x * local_pos.z - px.z * local_pos.x) / r2;
		float ty = (py.x * local_pos.z - py.z * local_pos.x) / r2;
		if (n.y < 0.9 && printed) colour = print_main(vec2(fract(turn), down), vec2(tx, dyv.x), vec2(ty, dyv.y));
		rough = 0.45;
	} else if (part == 2) {
		colour = cap;
		rough = 0.35;
	} else if (part == 3) {
		colour = vec3(0.70, 0.71, 0.72);
		metal = 0.75;
		rough = 0.32;
	} else if (part == 4) {
		colour = vec3(0.022, 0.022, 0.026);
		rough = 0.35;
	} else if (part == 5 && printed) {
		if (n.y > 0.72) {
			vec2 uv = vec2(local_pos.x + 0.5, local_pos.z + 0.5);
			vec2 dx = vec2(px.x, px.z);
			vec2 dy = vec2(py.x, py.z);
			colour = flat_pack ? print_main(uv, dx, dy) : print_strip(uv, dx, dy);
		} else if (n.x > n.z) {
			float way = local_normal.x > 0.0 ? -1.0 : 1.0;
			vec2 uv = vec2(local_pos.z * way + 0.5, down);
			vec2 dx = vec2(px.z * way, dyv.x);
			vec2 dy = vec2(py.z * way, dyv.y);
			colour = flat_pack ? print_strip(uv, dx, dy) : deep ? print_main(uv, dx, dy) : side_panel(uv, body);
		} else {
			float way = local_normal.z > 0.0 ? 1.0 : -1.0;
			vec2 uv = vec2(local_pos.x * way + 0.5, down);
			vec2 dx = vec2(px.x * way, dyv.x);
			vec2 dy = vec2(py.x * way, dyv.y);
			colour = flat_pack ? print_strip(uv, dx, dy) : print_main(uv, dx, dy);
		}
		// A dark line where one box sits on the next.
		if (stack > 1.5) colour *= mix(0.55, 1.0, smoothstep(0.0, 0.035, unit + 0.5));
	} else if (part == 6) {
		colour = contents;
		rough = 0.30;
	} else if (part == 7) {
		colour = vec3(0.80, 0.84, 0.86);
		rough = 0.18;
	} else if (part == 8) {
		colour = vec3(0.86, 0.86, 0.84);
		rough = 0.40;
	} else if (part == 9) {
		colour = vec3(0.10, 0.28, 0.05);
		rough = 0.75;
	} else if (part == 10 && printed) {
		float across = local_pos.x / 0.48;
		if (n.y > 0.6) colour = print_main(vec2(across + 0.5, local_pos.z + 0.5), vec2(px.x / 0.48, px.z), vec2(py.x / 0.48, py.z));
		else if (n.z > n.x) {
			float way = local_normal.z > 0.0 ? 1.0 : -1.0;
			colour = print_strip(vec2(across * way + 0.5, 0.40 - local_pos.y), vec2(px.x * way / 0.48, -px.y), vec2(py.x * way / 0.48, -py.y));
		}
	} else if (part == 11) {
		colour = vec3(0.32, 0.21, 0.12);
		rough = 0.85;
	}

	ALBEDO = colour * tone;
	ROUGHNESS = rough;
	METALLIC = metal;
	SPECULAR = 0.4;
}

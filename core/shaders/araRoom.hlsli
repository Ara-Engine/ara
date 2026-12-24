#ifndef ARA_ROOM_HLSLI
#define ARA_ROOM_HLSLI
// What lies around the camera in every direction, for the reflections of things that are not on the screen. Rays fill a cube map with the light they
// find and one over the distance they went, see room.cpp and room in stage.py. The distance puts a reflection where it belongs: a mirror shows the
// room as seen from its own place, although the picture was taken from the camera.

// Seen from the camera the way of a ray is an arc from its start P (s = 0) to its direction R (s = 1), and the point at s has the distance
// far * length(l) / (1 - s), where l = lerp(from, R, s). Compared with what the cube knows there, the result is below 0 in front of the walls and above 0 behind
// them. Along a flat wall it is a straight line, so where two samples have different signs the next one hits the mark.
static float ara_room_far = 0; // how far the last ray came
half4 AraRoomSharp(TextureCube<half4> cube, float3 from, float far, half3 R, float blur)
{
	static const float places[] = { 0.02, 0.06, 0.12, 0.21, 0.32, 0.45, 0.6, 0.78, 1 };
	half4 light = 0, guess = 0; // the guess is what the ray went behind last. If it does not come out again, that thing may well be thick
	float front = 0, before = -0.0001;
	for (uint i = 0; i < 9; ++i)
	{
		const float s = places[i];
		const float3 l = lerp(from, R, s);
		float at = far * cube.SampleLevel(sampler_linear_clamp, l, log2(max(1, 0.25 * blur * s / max(0.05, length(l))))).a * length(l) - (1 - s);
		if (i == 0 && at < 0.01) at = min(at, -0.0001); // the start lies on a wall itself, and the cube is not exact
		[branch] if (at >= 0 && before < 0)
		{
			// Closer to where it goes through. At a wall the two distances meet there; at the edge of something in front of the ray they never do, and what faces the camera is not what the ray would see
			float2 out_there = float2(front, before), in_there = float2(s, at); float m = s, gap = 1;
			for (uint j = 0; j < 3; ++j)
			{
				m = lerp(out_there.x, in_there.x, clamp(out_there.y / (out_there.y - in_there.y - 0.000001), 0.1, 0.9));
				const float3 l1 = lerp(from, R, m); const float seen = far * cube.SampleLevel(sampler_linear_clamp, l1, 0).a * length(l1), here = seen - (1 - m);
				gap = abs(here) / max(0.001, max(seen, 1 - m));
				if (here < 0) out_there = float2(m, here); else in_there = float2(m, here);
			}
			const float3 way = lerp(from, R, m);
			const float wide = length(way);
			const half4 there = cube.SampleLevel(sampler_linear_clamp, way, log2(max(1, blur * m / max(0.05, wide))));
			const half sure = 1 - smoothstep(0.05, 0.15, gap);
			const half fine = smoothstep(0.04, 0.16, m); // what lies closer has too few texels in the cube, which would be seen as blocks
			light += half4(there.rgb, 1) * (sure * fine * (1 - light.a));
			ara_room_far = far * m / max(0.001, 1 - m);
			[branch] if (sure > 0.9) return half4(light.rgb / max(0.001, light.a), light.a);
			guess = half4(there.rgb, 0.7 * fine);
		}
		front = s;
		before = at;
	}
	const half4 all = light + half4(guess.rgb, 1) * (guess.a * (1 - light.a));
	return half4(all.rgb / max(0.001, all.a), all.a);
}

// Rough surfaces see no outlines, so nothing in their reflections may have any. The walls are taken for a smooth shell here, which the ray meets for certain.
half4 AraRoomSoft(TextureCube<half4> cube, float3 away, float far, half3 R, float blur)
{
	const float along = dot(away, R);
	float3 way = R;
	float t = 0;
	for (uint i = 0; i < 2; ++i)
	{
		const float shell = max(far * 1.01, 1 / max(0.0002, cube.SampleLevel(sampler_linear_clamp, way, 4).a));
		t = sqrt(along * along - far * far + shell * shell) - along;
		way = away + R * t;
	}
	if (ara_room_far <= 0) ara_room_far = t;
	const float wide = length(way);
	const half4 there = cube.SampleLevel(sampler_linear_clamp, way, log2(max(1, blur * t / wide)));
	return half4(there.rgb, 1 - smoothstep(0.3, 0.8, abs(1 - wide * cube.SampleLevel(sampler_linear_clamp, way, 4).a)));
}

// The light from direction R at P, and how sure it is: 0 where something hides the place from the camera, -1 without a cube.
// grain moves the place about by that part of its distance, so things close by have no outlines in steps: 0.014 is a texel of the cube to all sides
half4 AraRoom(float3 P, half3 R, half roughness, uint2 pixel, float grain)
{
	const int id = int(GetWeather().rain_scale + 0.5) - 1; // see araDry.hlsli
	[branch] if (id < 0) return -1;
	const uint4 room = bindless_buffers[descriptor_index(id)].Load4(624);
	[branch] if (room.w == 0) return -1;
	TextureCube<half4> cube = bindless_cubemaps_half4[descriptor_index(int(room.w) - 1)];
	float3 away = P - asfloat(room.xyz);
	const float far = max(0.01, length(away));
	const float2 noise = blue_noise(pixel).xy;
	away += far * grain * (float3(noise, frac(noise.x + noise.y * 7)) - 0.5);
	const float blur = 300 * max(0.002, roughness * roughness); // of the picture at a distance as long as the ray, in texels
	const half sharp = saturate(4 - roughness * 10);
	half4 light = 0;
	[branch] if (sharp > 0) light = AraRoomSharp(cube, away / far, far, R, blur);
	light.a *= sharp;
	[branch] if (light.a > 0.99) return light;
	const half4 soft = AraRoomSoft(cube, away, far, R, blur);
	const half rest = soft.a * (1 - light.a);
	return half4((light.rgb * light.a + soft.rgb * rest) / max(0.001, light.a + rest), light.a + rest);
}
#endif

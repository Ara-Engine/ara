// Photographs an object for the flat pictures that stand in for it far away: colour, normal and surface, seen by the same surface function
// that draws it up close. The background is zero, so everything arrives multiplied by how much of a pixel it covers, and the smaller sizes stay right.
#define OBJECTSHADER_LAYOUT_COMMON
#define ARA_PICTURE
#include "objectHF.hlsli"

struct Picture { float4 color : SV_Target0, normal : SV_Target1, surface : SV_Target2; };

// Runs for each of the eight samples of a pixel: a whole twig fits into one, and seen only once it would be there or not, a lump instead of leaves
static const float2 places[8] = { float2(1, -3), float2(-1, 3), float2(5, 1), float2(-3, -5), float2(-5, 5), float2(-7, -1), float2(3, 7), float2(7, -7) };
static const float sharper = -4;

Picture main(PixelInput input, uint which : SV_SampleIndex)
{
	ShaderMaterial material = GetMaterial();
	float4 uvsets = input.GetUVSets(); uvsets += (ddx_coarse(uvsets) * places[which].x + ddy_coarse(uvsets) * places[which].y) / 16;
	half4 color = input.color, surface = half4(1, material.GetRoughness(), material.GetMetalness(), material.GetReflectance());
	[branch] if (material.textures[BASECOLORMAP].IsValid()) color *= material.textures[BASECOLORMAP].SampleBias(sampler_objectshader, uvsets, sharper);
	[branch] if (material.textures[SURFACEMAP].IsValid()) surface *= material.textures[SURFACEMAP].SampleBias(sampler_objectshader, uvsets, sharper);
	float3 N = normalize(input.nor);
	[branch] if (material.textures[NORMALMAP].IsValid() && material.GetNormalMapStrength() > 0)
	{
		float3 bitangent = cross(input.tan.xyz, input.nor) * (input.tan.w < 0 ? -1 : 1);
		float3 bump = float3(material.textures[NORMALMAP].SampleBias(sampler_objectshader, uvsets, sharper).rg, 1) * 2 - 1;
		N = normalize(lerp(N, mul(bump, float3x3(input.tan.xyz, bitangent, input.nor)), material.GetNormalMapStrength()));
	}
	float4 corner = mul(GetCamera().inverse_view_projection, float4(input.pos.xy / 256.0 * float2(2, -2) + float2(-1, 1), input.pos.z, 1));
	float3 P = corner.xyz / corner.w, px = ddx_coarse(P), py = ddy_coarse(P), V = -GetCamera().forward;
	float2 ux = ddx_coarse(uvsets.xy), uy = ddy_coarse(uvsets.xy);
	half3 glow = 0;
	AraApply(material, float4x4(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1), 0, P, V, 60, normalize(input.nor), uvsets.xy, px, py, ux, uy, 0, color, surface, N, glow);
	clip(color.a - material.GetAlphaTest());
	if (dot(N, V) < 0) N = reflect(N, V); // the back of a leaf
	Picture o;
	o.color = float4(saturate(color.rgb), 1);
	o.normal = float4(N * 0.5 + 0.5, 1);
	const float inside = dot(saturate(input.color.rgb), 1.0 / 3), leafy = saturate(material.GetSSS().g * 4); // leaves carry how deep in the crown they are as their shade
	o.surface = float4(surface.r * lerp(1, inside * inside, leafy), surface.g, saturate(material.GetSSS().g), input.pos.z); // blue is how much light shines through, the last how near it is, 1 before the crown and 0 behind it
	return o;
}

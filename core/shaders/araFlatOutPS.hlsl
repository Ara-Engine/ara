#include "araFlat.hlsli"
// From light to the screen. The colours an artist chose stay as they are up to near white, and only what is brighter bends.
struct Look { float bloom, exposure, contrast, saturation, brightness, vignette; float2 shift; float scale; float pad0, pad1, pad2; };

float4 main(float4 pos : SV_Position) : SV_Target
{
	const Look look = bindless_buffers[descriptor_index(push.buffer)].Load<Look>(push.offset);
	const float2 pixel = pos.xy - push.values.xy, size = float2(push.values.zw);
	const Texture2D scene = map(push.maps.x);
	float2 full; scene.GetDimensions(full.x, full.y);
	const float2 at = look.scale > 1 ? (pixel + look.shift) / look.scale : pixel;
	float3 c = scene[uint2(at)].rgb;
	if (push.maps.y >= 0) c += map(push.maps.y).SampleLevel(sampler_linear_clamp, at / full, 0).rgb * look.bloom * 0.35;
	const float2 v = (pixel / size - 0.5) * float2(1, 0.8);
	c *= look.exposure * (1 - look.vignette * smoothstep(0.1, 0.62, dot(v, v) * 1.9));
	c = max(0, lerp(dot(c, float3(0.2126, 0.7152, 0.0722)), c, look.saturation) + look.brightness);
	c = pow(max(c, 1e-6) / 0.18, look.contrast) * 0.18;
	const float top = max(1e-5, max3(c)), knee = 0.7;
	const float bent = top < knee ? top : knee + (1 - knee) * (1 - exp(-(top - knee) / (1 - knee)));
	c = lerp(c * (bent / top), bent, smoothstep(1.5, 12, top) * 0.7);
	c = ApplySRGBCurve(saturate(c));
	return float4(c + (dither(pos.xy) - 0.5) / 255, 1);
}

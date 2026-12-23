// The body of the lit particle shader for baked volumes. Output is premultiplied: smoke covers, flame adds.
float4 AraVolume(VertextoPixel input, ShaderMaterial material, float3 P, min16uint2 pixel, float2 screen, ShaderCamera camera)
{
	half4 a = material.textures[BASECOLORMAP].Sample(sampler_linear_clamp, input.tex.xyxy);
	half4 b = material.textures[NORMALMAP].Sample(sampler_linear_clamp, input.tex.xyxy);
	[branch] if (xEmitterOptions & EMITTER_OPTION_BIT_FRAME_BLENDING_ENABLED)
	{
		a = lerp(a, material.textures[BASECOLORMAP].Sample(sampler_linear_clamp, input.tex.zwzw), input.frameBlend);
		b = lerp(b, material.textures[NORMALMAP].Sample(sampler_linear_clamp, input.tex.zwzw), input.frameBlend);
	}
	half4 tint = unpack_rgba(input.color);
	half fade = tint.a;
	[branch] if (camera.texture_depth_index >= 0)
	{
		float4 scene = compute_lineardepth(texture_depth.GatherRed(sampler_linear_clamp, screen));
		fade *= smoothstep(-0.25, 0.8, (max(max(scene.x, scene.y), max(scene.z, scene.w)) - input.pos.w) / input.size); // see AraFront
	}
	fade *= saturate((input.pos.w - camera.z_near) / (input.size * 0.4)); // thins out instead of slicing through the camera
	half alpha = saturate(a.a * fade);
	float3 V = input.GetViewVector();
	float dist = length(V);
	V /= dist;
	// Which way the sprite's own axes point, whatever its turn, mirroring and stretch
	float3 px = ddx_coarse(P), py = ddy_coarse(P);
	float2 ux = ddx_coarse(input.unrotated_uv), uy = ddy_coarse(input.unrotated_uv);
	float det = ux.x * uy.y - ux.y * uy.x;
	float turn = det < 0 ? -1 : 1;
	ara_sprite = float3x3(normalize((px * uy.y - py * ux.y) * turn + 1e-9), normalize((px * uy.x - py * ux.x) * turn + 1e-9), V); // v runs down

	half3 color = 0;
	[branch] if (alpha > 0.002)
	{
		ara_volume = true;
		ara_plus = a.rgb;
		ara_minus = b.rgb;
		Surface surface;
		surface.init();
		surface.create(material, half4(1, 1, 1, 1), half4(1, 1, 0, 0));
		surface.f0 = 0;
		surface.P = P;
		surface.N = V;
		surface.V = V;
		surface.pixel = pixel;
		surface.extinction = 0;
		surface.update();
		Lighting lighting;
		lighting.create(0, 0, GetAmbient(V), 0); // which stays where no probes are
		TiledLighting(surface, lighting, GetFlatTileIndex(pixel, camera), camera);
		half3 sky = 0; ara_open = AraOpen(P, 0);
		[branch] if (GetScene().ddgi.probe_buffer >= 0)
			sky = lighting.indirect.diffuse * dot(a.rgb + b.rgb, 1.0 / 6);
		else
		{
			sky += GetAmbient(ara_sprite[0]) * a.r + GetAmbient(-ara_sprite[0]) * b.r;
			sky += GetAmbient(ara_sprite[1]) * a.g + GetAmbient(-ara_sprite[1]) * b.g;
			sky += GetAmbient(ara_sprite[2]) * a.b + GetAmbient(-ara_sprite[2]) * b.b;
			sky /= 6;
		}
		color = tint.rgb * (lighting.direct.diffuse + sky * 1.6) * alpha;
	}
	// Flame: the material's glow is the colour of its hottest gas, and cooler gas shifts towards red the way embers do.
	half heat = saturate(b.a * 1.3 - 0.3); // soot hides what has cooled down
	half3 glow = material.GetEmissive();
	[branch] if (heat > 0.02 && any(glow > 0)) // smoke knows its heat too, but does not shine
	{
		half strength = max(glow.r, max(glow.g, glow.b));
		half3 hue = glow / max(strength, 1e-3);
		half h2 = heat * heat;
		color += pow(max(hue, 0.02), lerp(2.6, 0.75, saturate(heat * 1.1))) * (h2 * h2 * strength * saturate(fade * 1.4));
		alpha = max(alpha, saturate(heat * 1.3) * 0.7 * saturate(fade)); // flames hide a bright background a little, or they turn pink before a sky
	}
	half4 fog = GetFog(dist, camera.position, -V);
	color = lerp(color, fog.rgb * alpha, fog.a);
	return float4(max(0, color), alpha);
}

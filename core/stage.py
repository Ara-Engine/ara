"""Stage the renderer's shaders with the engine's own files and hooks. Every edit names the text it expects,
so an upgrade of the renderer fails here with a clear message instead of drawing something subtly wrong."""
from pathlib import Path
import re
import shutil

here = Path(__file__).resolve().parent


def replace(text, old, new, where, count=1):
    if text.count(old) != count:
        raise SystemExit(f"{where}: expected {count} of {old!r}, found {text.count(old)}. Review core/stage.py against this renderer version.")
    return text.replace(old, new)


def object_shader(text):
    """Rasterized surfaces: colour pass, and the alpha tested prepass and shadows for custom cutouts."""
    text = replace(text, "struct VertexSurface\n", '#include "araSurface.hlsli"\n\nstruct VertexSurface\n', "objectHF")
    end = "\t\t\tposition.xyz += sample_wind(position.xyz, pos_wind.w);\n\t\t}\n#endif // DISABLE_WIND\n"
    text = replace(text, end, end + "\t\tAraMove(material, position.xyz, normal, uvsets.xy, color, pos_wind.w, 0);\n", "objectHF")
    # Decals come last, on top of whatever a surface function made. Their bumps tilt its normal.
    hook = """#ifdef OBJECTSHADER_USE_TANGENT
#ifndef WATER
	[branch] if (any(surface.bumpColor)) surface.N = normalize(mul(surface.bumpColor, TBN));
	surface.bumpColor = 0;
#endif
#endif
#if defined(OBJECTSHADER_LAYOUT_COMMON) || defined(OBJECTSHADER_LAYOUT_PREPASS_TEX) || defined(ENVMAPRENDERING)
#ifndef WATER
	{
		float3 ara_px = ddx_coarse(surface.P), ara_py = ddy_coarse(surface.P);
		float4 ara_ux = ddx_coarse(uvsets), ara_uy = ddy_coarse(uvsets);
#ifdef OBJECTSHADER_USE_NORMAL
		float3 ara_face = surface.facenormal;
#else
		float3 ara_face = normalize(cross(ara_px, ara_py) + 1e-9);
		surface.N = ara_face;
#endif
		AraApply(material, meshinstance.transformRaw.GetMatrix(), meshinstance.uid, surface.P, surface.V, dist, ara_face, uvsets.xy, ara_px, ara_py, ara_ux.xy, ara_uy.xy, 0,
			surface.baseColor, surfaceMap, surface.N, surface.emissiveColor);
	}
#endif // WATER
#endif

#ifndef PREPASS
#ifndef WATER
#ifdef TILEDFORWARD
	TiledDecals("""
    text = replace(text, "surface.clearcoat.N = normalize(surface.clearcoat.N);", "surface.clearcoat.N = normalize(surface.clearcoat.N + ara_beads);", "objectHF")
    text = replace(text, "\t\tsurface.N = normalize(mul(surface.bumpColor, TBN));\n", "\t\tsurface.N = normalize(surface.N + mul(half3(surface.bumpColor.rg, 0), TBN));\n", "objectHF")
    # Bumps smaller than a pixel would sparkle on anything shiny. Where the normal turns from pixel to pixel, the light spreads instead.
    text = replace(text, "\tsurface.update();\n", """#ifndef WATER
	surface.roughness = AraCalm(surface.roughness, surface.N);
#ifdef CLEARCOAT
	surface.clearcoat.roughness = AraCalm(surface.clearcoat.roughness, surface.clearcoat.N);
#endif
#endif
	surface.update();
""", "objectHF")
    text = replace(text, "struct VertexSurface\n", """inline half AraCalm(half roughness, float3 N)
{
	const float3 a = ddx_fine(N), b = ddy_fine(N);
	const float r = roughness * roughness;
	return sqrt(sqrt(saturate(r * r + min(0.5 * (dot(a, a) + dot(b, b)), 0.2))));
}

struct VertexSurface
""", "objectHF")
    # Unlit things show their glow too. What only glows then costs no lighting.
    text = replace(text, "#ifdef UNLIT\n\tcolor = surface.baseColor;\n", "#ifdef UNLIT\n\tcolor = surface.baseColor;\n\tcolor.rgb += surface.emissiveColor;\n", "objectHF")
    # Shadow maps press what lies before their near plane onto it, so that no roof is too high for the sun. For a lamp, a bit of its own socket would then hide everything:
    # what is nearer to it than its Radius is cut away instead, see lamp_bodies in renderer.py. Only a map in perspective has a w that changes.
    text = replace(text, "#ifdef OBJECTSHADER_LAYOUT_SHADOW\n", "#if defined(OBJECTSHADER_LAYOUT_SHADOW) || defined(OBJECTSHADER_LAYOUT_SHADOW_TEX)\n#define OBJECTSHADER_USE_CLIPPLANE\n#define ARA_NEAR_CUT\n#endif\n#ifdef OBJECTSHADER_LAYOUT_SHADOW\n", "objectHF")
    text = replace(text, "	Out.clip = dot(surface.position, camera.clip_plane);\n", "#ifdef ARA_NEAR_CUT\n	Out.clip = any(camera.view_projection[3].xyz) ? Out.pos.w - Out.pos.z : 1;\n#else\n	Out.clip = dot(surface.position, camera.clip_plane);\n#endif\n", "objectHF")
    return replace(text, "#ifndef PREPASS\n#ifndef WATER\n#ifdef TILEDFORWARD\n\tTiledDecals(", hook, "objectHF")


def ray_surface(text):
    """The same surfaces seen by reflections, bounced light and screen-space effects."""
    text = replace(text, "struct SheenSurface\n", '#include "araSurface.hlsli"\n#ifdef ARA_MATTER // the picture itself, see araMatterCS.hlsl\n#define ARA_KIND 0\n#else\n#define ARA_KIND 1\n#endif\n\nstruct SheenSurface\n', "surfaceHF")
    text = replace(text, "\t\tclearcoat.N = normalize(clearcoat.N);\n", "\t\tclearcoat.N = normalize(clearcoat.N + ara_beads);\n", "surfaceHF")
    # Pixels that are worked out together may lie under different decals
    text = replace(text, "while (WaveActiveAnyTrue(bucket_bits != 0 && decalAccumulation.a < 1 && decalBumpAccumulation.a < 1 && decalSurfaceAccumulationAlpha < 1))", "while (bucket_bits != 0 && decalAccumulation.a < 1 && decalBumpAccumulation.a < 1 && decalSurfaceAccumulationAlpha < 1)", "surfaceHF")
    for name in ("Displacementmap", "Texture", "Normal", "Surfacemap"): text = replace(text, f"[descriptor_index(decal{name})]", f"[NonUniformResourceIndex(descriptor_index(decal{name}))]", "surfaceHF")
    # The picture itself knows the part of the model already, see araMatterCS.hlsl
    text = replace(text, "		uint geometryIndex = inst.geometryOffset + prim.subsetIndex;\n", "#ifdef ARA_MATTER\n		const uint geometryIndex = ara_model;\n#else\n		uint geometryIndex = inst.geometryOffset + prim.subsetIndex;\n#endif\n", "surfaceHF")
    # How much the smooth normal turns up to the pixel beside and below, on the pixel's own triangle: a hard edge in between is not a curve
    text = replace(text, "			N = attribute_at_bary(n0, n1, n2, bary);\n", """			N = attribute_at_bary(n0, n1, n2, bary);
#ifdef ARA_MATTER
			ara_turn_x = AraUnit(attribute_at_bary(n0, n1, n2, bary_quad_x)) - AraUnit(N);
			ara_turn_y = AraUnit(attribute_at_bary(n0, n1, n2, bary_quad_y)) - AraUnit(N);
			[flatten] if (is_backface) { ara_turn_x = -ara_turn_x; ara_turn_y = -ara_turn_y; }
#endif
""", "surfaceHF")
    text = replace(text, "		const uint3 tri = prim.tri();\n", "#ifdef ARA_MATTER\n		const uint3 tri = AraCorners(prim.primitiveIndex, geometry);\n#else\n		const uint3 tri = prim.tri();\n#endif\n", "surfaceHF")
    for a, b, c, late in (("P0", "P1", "P2", 0), ("pre0", "pre1", "pre2", 1)):
        end = f"\t\t\t{c} += sample_wind{'_prev' if late else ''}({c}, data2.w);\n\t\t}}\n"
        moved = "".join(f"\t\tAraMovePoint(material, {n}, data{i}.w, {late});\n" for i, n in enumerate((a, b, c)))
        text = replace(text, end, end + moved, "surfaceHF", 1 if late else 2)
    hook = """		if (any(bumpColor)) N = normalize(mul(bumpColor, TBN));
		bumpColor = 0;
		if (!is_emittedparticle && !is_hairparticle)
		{
#ifdef SURFACE_LOAD_QUAD_DERIVATIVES
			float3 ara_px = P_dx, ara_py = P_dy;
			float2 ara_ux = uvsets_dx.xy, ara_uy = uvsets_dy.xy;
#else
			// Secondary rays only need the scale of detail their cone can resolve.
			float ara_size = max(0.004, length(P - GetCamera().position) * 0.0025);
			float3 ara_px = normalize(cross(facenormal, abs(facenormal.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0))) * ara_size;
			float3 ara_py = cross(facenormal, ara_px);
			float2 ara_ux = float2(ara_size, 0), ara_uy = float2(0, ara_size);
#endif
			AraApply(material, inst.transformRaw.GetMatrix(), inst.uid, P, V, length(P - GetCamera().position), facenormal, uvsets.xy, ara_px, ara_py, ara_ux, ara_uy, simple_lighting ? 2 : ARA_KIND,
				baseColor, surfaceMap, N, emissiveColor);
			if (dot(N, facenormal) < -0.2) facenormal = -facenormal; // leaves turn towards who looks at them, and the light of a face is asked for on that side
		}

#ifdef SURFACE_LOAD_QUAD_DERIVATIVES
		// I need to copy"""
    text = replace(text, "\t\t\tN = normalize(mul(bumpColor, TBN));\n", "\t\t\tN = normalize(N + mul(half3(bumpColor.rg, 0), TBN));\n", "surfaceHF")
    # A bump that leans away from the eye is not seen flat along. It would shine like water.
    # The leaves of a crown shade each other. Rays between them know that; every other light has to be told, or a tree in the shade is as bright as the meadow
    text = replace(text, "		sss = material.GetSSS();\n", "		sss = material.GetSSS(); ara_crown = AraCrown(material) ? 0.4 : 1;\n", "surfaceHF")
    text = replace(text, "struct Surface\n", "static half ara_crown = 1;\ninline bool AraCrown(in ShaderMaterial material) { return material.GetSSS().a > 0 && material.GetAlphaTest() > 0; }\n\nstruct Surface\n", "surfaceHF")
    text = replace(text, "		NdotV = saturate(dot(N, V) + 1e-5);\n", "		NdotV = saturate(abs(dot(N, V)) + 1e-5);\n", "surfaceHF")
    return replace(text, "#ifdef SURFACE_LOAD_QUAD_DERIVATIVES\n\t\t// I need to copy", hook, "surfaceHF")


def matter_lean(text):
    """The picture itself works out where the corners were in the last picture first of all, so that nothing of them stays in registers until the end: with fewer of them a card works on more pixels at a time."""
    where = "surfaceHF"
    # What Ara has no use for: maps that no material of it can have, light that was baked before, water that rises on a model
    for name in ("SPECULARMAP", "TRANSMISSIONMAP", "SHEENCOLORMAP", "SHEENROUGHNESSMAP", "CLEARCOATMAP", "CLEARCOATROUGHNESSMAP", "ANISOTROPYMAP"):
        text = replace(text, f"if (material.textures[{name}].IsValid()", "if (false", where)
    for gone in ("inst.vb_ao >= 0", "inst.lightmap >= 0", "inst.vb_wetmap >= 0"): text = replace(text, f"if ({gone}", "if (false", where)
    # and what most materials do without. A branch that is never taken still costs a third of the time here
    text = replace(text, "if (!simple_lighting && !decals().empty())", "if (ARA_RICH && !simple_lighting && !decals().empty())", where)
    a = text.index("		float3 pre0;\n		float3 pre1;\n"); b = text.index("#endif // SURFACE_LOAD_ENABLE_WIND\n", a)+len("#endif // SURFACE_LOAD_ENABLE_WIND\n")
    late = text[a:b]
    text = text[:a]+"#if !defined(ARA_MATTER) && !defined(ARA_ONLY_LIGHT)\n"+late+"#endif\n"+text[b:]
    text = replace(text, "if (geometry.vb_tan >= 0)\n", "if (ARA_BUMPS && geometry.vb_tan >= 0)\n", where) # light that goes any way does not see them
    return replace(text, "	void load_internal(uint flatTileIndex = 0)\n	{\n", "	void load_internal(uint flatTileIndex = 0)\n	{\n#ifdef ARA_MATTER\n		{\n"+late+"		}\n#endif\n", where)


def mirrored(text):
    """A negative scale mirrors a thing, and its normals must still point out of it."""
    return replace(text, "\treturn float3x3(\n\t\tcross(m[1].xyz, m[2].xyz),\n\t\tcross(m[2].xyz, m[0].xyz),\n\t\tcross(m[0].xyz, m[1].xyz)\n\t);\n",
                   "\tfloat3x3 turned = float3x3(\n\t\tcross(m[1].xyz, m[2].xyz),\n\t\tcross(m[2].xyz, m[0].xyz),\n\t\tcross(m[0].xyz, m[1].xyz)\n\t);\n\treturn dot(m[0].xyz, turned[0]) < 0 ? -turned : turned;\n", "globals")


def sky(text):
    # The world ends somewhere. Past its edge lies ground lost in haze, not a black planet, and light still bounces from there.
    text = replace(text, "bool clouds_enabled = true)\n{\n    float3 sky = 0;", "bool clouds_enabled = true)\n{\n\tfloat ara_down = saturate(-V.y * 5);\n\tif (V.y < 0.004) V = normalize(float3(V.x, 0.004, V.z));\n\tfloat3 sky = 0;", "skyHF")
    text = replace(text, "#include \"fogHF.hlsli\"\n", "#include \"fogHF.hlsli\"\n#ifdef ARA_SKY_DETAIL\n#define ARA_DECK_DETAIL true\n#else\n#define ARA_DECK_DETAIL false\n#endif\n", "skyHF")
    # The clouds in mirrors and extra cameras come from a small map. Blend it smoothly instead of showing its squares.
    text = replace(text, "float3 GetDynamicSkyColor(in float2 pixel,", """float4 AraCloudMap(float2 uv)
{
	Texture2D map = bindless_textures[descriptor_index(GetScene().texture_cloudmap)];
	float2 size; map.GetDimensions(size.x, size.y);
	float2 p = uv * size - 0.5, f = frac(p), i = floor(p), g = 1 - f;
	float2 w0 = g * g * g / 6, w1 = (4 - 6 * f * f + 3 * f * f * f) / 6, w3 = f * f * f / 6, w2 = 1 - w0 - w1 - w3;
	float2 a = w0 + w1, b = w2 + w3, u = (i - 0.5 + w1 / a) / size, v = (i + 1.5 + w3 / b) / size;
	return (map.SampleLevel(sampler_linear_clamp, u, 0) * a.x + map.SampleLevel(sampler_linear_clamp, float2(v.x, u.y), 0) * b.x) * a.y
		+ (map.SampleLevel(sampler_linear_clamp, float2(u.x, v.y), 0) * a.x + map.SampleLevel(sampler_linear_clamp, v, 0) * b.x) * b.y;
}
float3 GetDynamicSkyColor(in float2 pixel,""", "skyHF")
    text = replace(text, "bindless_textures[descriptor_index(GetScene().texture_cloudmap)].SampleLevel(sampler_linear_clamp, encode_hemioct(V.xzy) * 0.5 + 0.5, 0);", "AraCloudMap(encode_hemioct(V.xzy) * 0.5 + 0.5);", "skyHF", 2)
    text = replace(text, "	sky *= GetWeather().sky_exposure;\n	\n", "	sky *= GetWeather().sky_exposure;\n	[branch] if (AraOvercast() > 0) sky = lerp(sky, dark_enabled ? 0 : AraDeck(V, ARA_DECK_DETAIL), AraOvercast());\n	\n", "skyHF")
    # Light from the sky onto the land counts the clouds too, and is a little less blue, as an eye or a camera in the shade would see it.
    text = replace(text, "GetScene().texture_cloudmap >= 0 && !stationary)", "GetScene().texture_cloudmap >= 0)", "skyHF")
    head, tail = text.split("return sky;", 1)  # the first function, for simulated skies
    text = head+"if (stationary) sky = lerp(dot(sky, float3(0.2126, 0.7152, 0.0722)), sky, 0.72);\n\treturn sky * lerp(1, 0.4, ara_down);"+tail
    text = replace(text, "saturate(V.y * 0.5f + 0.5f)", "pow(saturate(V.y), 0.65)", "skyHF")
    # Panoramas are linear in elevation, and a unit ray's Y is the sine of that angle.
    return replace(text, "-atan2(V.z, V.x) / PI, -V.y", "-atan2(V.z, V.x) / PI, -(2.0 / PI) * asin(clamp(V.y, -1.0, 1.0))", "skyHF")


def emission_once(text):
    if "					lighting.indirect.diffuse = ddgi_sample_irradiance(surface.P" in text:
        # Rays reach as far as probes miss things. What lies beyond is what the probes there see in the same direction, not the average of the place
        text = replace(text, "				half3 dominant_lightdir = 0;\n				half3 dominant_lightcolor = 0;\n				payload.data += ddgi_sample_irradiance(P, N, dominant_lightdir, dominant_lightcolor);\n", "				payload.data.rgb += ara_far_light(P + ray.Direction * ray.TMax, (half3)ray.Direction) + GetAmbient(ray.Direction) * ara_beyond;\n", "ray tracing")
        text = replace(text, "					lighting.indirect.diffuse = ddgi_sample_irradiance(surface.P", "					ara_seen = surface.V;\n					lighting.indirect.diffuse = ddgi_sample_irradiance(surface.P", "ray tracing")
    # Lighting already adds emission after occlusion. Adding it to the specular term again doubles every light source.
    return replace(text, "lighting.indirect.specular += surface.emissiveColor;", "", "ray tracing")


def probe_shells(text):
    """Three grids of probes around the camera in place of one over the whole world, see araProbes.hlsli."""
    text = replace(text, "DDGI_MAX_RAYCOUNT = 512;", "DDGI_MAX_RAYCOUNT = 128;", "ddgi")  # see also probe_shells in renderer.py
    text = replace(text, "	float blendSpeed;\n", "	float blendSpeed;\n	uint newTurns; // see probes_in_turn in renderer.py\n", "ddgi")
    # The long average moves by about a hundredth at a time. Small floats of six bits would round that away, and light would stay for seconds after its lamp is off.
    a, b = text.index("		data.x = Pack_R11G11B10_FLOAT(varianceData.mean);"), text.index("		return varianceData;")
    text = text[:a]+"""		data.xy = pack_half4(half4(varianceData.mean, varianceData.variance.x));
		data.z = Pack_R11G11B10_FLOAT(varianceData.shortMean);
		data.w = pack_half2(half2(varianceData.vbbr, varianceData.inconsistency));
	}
	inline DDGIVarianceData load()
	{
		DDGIVarianceData varianceData;
		const half4 long_run = unpack_half4(data.xy);
		varianceData.mean = long_run.rgb;
		varianceData.variance = long_run.a;
		varianceData.shortMean = Unpack_R11G11B10_FLOAT(data.z);
		const half2 other = unpack_half2(data.w);
		varianceData.vbbr = other.x;
		varianceData.inconsistency = other.y;
"""+text[b:]
    a, b = text.index("inline float3 ddgi_cellsize()"), text.index("static const uint4 DDGI_DEPTH_BORDER_OFFSETS[68]")
    return text[:a]+'#include "araProbes.hlsli"\n\n'+text[b:]


def lamp_chosen(text):
    """The rays of the bounced light ask a lamp that reaches the place, see araLamps.hlsli."""
    a, b = text.index("#if 1\n	// Light sampling - direct static:"), text.index("#endif\n", text.index("radiance += light_count * max(0, shadow"))  # no lamp here has its light baked
    text = text[:a]+text[b+len("#endif\n"):]
    text = replace(text, "const uint light_index = lights().first_item() + rng.next_uint(light_count);", "float light_share;\n				const uint light_index = ara_lamp(surface.P, surface.N, rng, light_share);", "bounce")
    text = replace(text, "if (NdotL > 0 && dist > 0)", "if (light_share > 0 && NdotL > 0 && dist > 0)", "bounce")
    text = replace(text, "hit_result += light_count * max(0,", "hit_result += light_share * max(0,", "bounce")
    text = replace(text, "				const uint light_count = lights().item_count();\n", "", "bounce")
    i, fall = text.index("case ENTITY_TYPE_RECTLIGHT:"), "attenuation_pointlight(dist2, range, light.GetRange2Rcp())"
    text = text[:i]+text[i:].replace(fall, f"({fall} * saturate(dot(-L, forward)))", 1)  # a panel shines ahead, not to its sides
    return replace(text, "PUSHCONSTANT(push,", '#include "araLamps.hlsli"\n\nPUSHCONSTANT(push,', "bounce")


def light_through_glass(text):
    """Window panes and the like must not keep the light outside when it bounces. The rays took everything for solid."""
    text = replace(text, "0xFF,							// uint InstanceInclusionMask", "push.instanceInclusionMask,		// uint InstanceInclusionMask", "bounce", 2)
    head, tail = text.split("			RAY_FLAG_FORCE_OPAQUE,", 1)
    return head + "			0," + replace(tail, "		while (q.Proceed());\n		if (q.CommittedStatus()", "		while (q.Proceed())\n			if (!AraLetsThrough(q.CandidateInstanceID(), q.CandidateGeometryIndex()))\n				q.CommitNonOpaqueTriangleHit();\n		if (q.CommittedStatus()", "bounce")


def probe_rays(text):
    # Rays depend on the probe and frame alone, so the same run lights the same way. Each probe turns them its own way, or all of a room would err alike at once.
    text = replace(text, "rng.init(DTid.xx, GetFrame().frame_count);", """rng.init(uint2(probeIndex, 0xA7A), 0);
	const DDGIProbe ara_probe = bindless_structured_ddgi_probes[descriptor_index(GetScene().ddgi.probe_buffer)][probeIndex]; const uint ara_turn = (probeIndex + push.frameIndex) / ara_turns(push.rayCount, ara_probe, push.frameIndex == 0 ? 0 : ara_age(ara_probe, probeCoord), push.newTurns);
	const float3 ara_way = ara_probe_way(ara_turn * rayCount + rayIndex, float2(rng.next_float(), rng.next_float()));
	rng.init(uint2(probeIndex, rayIndex), push.frameIndex);""", "ddgi")
    text = replace(text, "const float3x3 random_orientation = (float3x3)g_xTransform;", "", "ddgi")
    text = replace(text, "normalize(mul(random_orientation, spherical_fibonacci(rayIndex, rayCount)))", "ara_way", "ddgi")
    text = lamp_chosen(light_through_glass(text))
    # The back of something solid is told from its front by a negative number.
    return replace(text, "				hit_depth *= 0.9; // push inwards to help avoid shadow leaks from inwards to outside\n", "				hit_depth = surface.material.IsDoubleSided() ? hit_depth * 0.9 : -2 - hit_depth;\n", "ddgi")


def in_turn(text, slot):
    """A step of the probes that starts only for those which have their turn, see araTurnsCS.hlsl."""
    text = replace(text, "PUSHCONSTANT(push, DDGIPushConstants);\n", f"PUSHCONSTANT(push, DDGIPushConstants);\nStructuredBuffer<uint> turns : register(t{slot});\n", "ddgi")
    return replace(text, "	const uint probeIndex = Gid.x;\n", "	const uint probeIndex = turns[4 + Gid.x];\n", "ddgi")


def probe_pace(text):
    """Half of the probes in the innermost grid and an eighth of the others have their turn in a frame, those nobody needs less often, see ara_turns. One that is new or looks for its place gets all the rays there are, and takes turns with the others when there are many, see probe_turns in view.cpp."""
    text = replace(text, "	const float3 probePos = ddgi_probe_position(probeCoord);\n", """	const float3 probePos = ddgi_probe_position(probeCoord);
	StructuredBuffer<DDGIProbe> probe_buffer = bindless_structured_ddgi_probes[descriptor_index(GetScene().ddgi.probe_buffer)];
	const uint age = push.frameIndex == 0 ? 0 : ara_age(probe_buffer[probeIndex], probeCoord);
""", "ddgi")
    text = in_turn(text, 1)
    text = replace(text, "clamp(rayCount, DDGI_RAY_BUCKET_COUNT, DDGI_MAX_RAYCOUNT);", "clamp(rayCount, ara_shell == 0 ? 16 : 8, push.newTurns > 1 ? 32 : DDGI_MAX_RAYCOUNT);", "ddgi")
    return replace(text, "		if(push.frameIndex == 0)\n", "		if (age < (push.newTurns > 1 ? 2 : 16) || ara_full_look(age))\n", "ddgi")


def probes_settle(text):
    """Every probe counts its own updates, for they come into being whenever the camera moves."""
    text = in_turn(text, 2)
    text = replace(text, "	const float maxDistance = ddgi_max_distance();\n", """	const float maxDistance = ddgi_max_distance();
	const DDGIProbe before = ddgiProbeBuffer[probeIndex];
	const uint age = push.frameIndex == 0 ? 0 : ara_age(before, probeCoord);
	const float3 offset_before = age == 0 ? 0 : (float3)unpack_half3(before.offset) * ddgi_cellsize() * 0.5;
	uint backs = 0;
	float near_front = 1000000, near_back = 1000000, far_front = 0;
	float3 near_front_way = 0, near_back_way = 0, far_front_way = 0;
""", "ddgi")
    text = replace(text, """	[branch]
	if (groupIndex == 0 && push.frameIndex == 0)
	{
		ddgiProbeBuffer[probeIndex].offset = 0;
	}
	const float3 probe_limit = ddgi_cellsize() * 0.5;
	float3 probeOffsetNew = 0;
	const float probeOffsetDistance = maxDistance * DDGI_KEEP_DISTANCE;
""", "", "ddgi")
    text = replace(text, "	uint offset = 0;\n", "	const uint all_rays = remaining_rays;\n	uint offset = 0;\n	if (all_rays == 0)\n		return;\n", "ddgi")
    text = replace(text, "				depth = clamp(ray.depth - 0.01, 0, maxDistance);\n			}\n", """				depth = clamp(ray.depth - 0.01, 0, maxDistance);
				if (ray.depth < near_front) { near_front = ray.depth; near_front_way = ray.direction; }
				if (ray.depth > far_front) { far_front = ray.depth; far_front_way = ray.direction; }
			}
			else if (ray.depth < -1.5)
			{
				depth = clamp((-2 - ray.depth) * 0.9, 0, maxDistance);
				++backs;
				if (-2 - ray.depth < near_back) { near_back = -2 - ray.depth; near_back_way = ray.direction; }
			}
""", "ddgi")
    text = replace(text, "				depth = maxDistance;\n			}\n\n			if (depth < probeOffsetDistance)\n			{\n				probeOffsetNew -= ray.direction * (probeOffsetDistance - depth);\n			}\n", "				depth = maxDistance;\n				far_front = 1000000; far_front_way = ray.direction;\n			}\n", "ddgi")
    # A plain average over the first updates, so the light is right soon after a level starts. Then the slow blending takes over.
    text = replace(text, "	if (push.frameIndex > 0)\n	{\n		result = lerp(prev_result, result, 0.02);", "	if (age > 0)\n	{\n		result = lerp(prev_result, result, saturate(130 * total_weight / all_rays * max(0.02, rcp(age + 1.0))));", "ddgi")
    # Few of a turn's rays go near one direction, often none. How far it is there counts by how near they came, 1/130 of each on average, and not as nothing. Where the first turn has none the nearest has to do.
    text = replace(text, "			weight = pow(weight, 64);\n#endif // DDGI_UPDATE_DEPTH\n\n			if (weight > WEIGHT_EPSILON)\n", "			const float near_way = pow((float)weight, 64) + 0.000001 * weight;\n			if (near_way > 0)\n#else\n			const float near_way = weight;\n			if (weight > WEIGHT_EPSILON)\n#endif // DDGI_UPDATE_DEPTH\n", "ddgi")
    text = replace(text, "				result += half2(depth, sqr(depth)) * weight;\n", "				result += float2(depth, sqr((float)depth)) * near_way;\n", "ddgi")
    text = replace(text, "				total_weight += weight;\n", "				total_weight += near_way;\n", "ddgi")
    text = replace(text, "	if (total_weight > WEIGHT_EPSILON)\n	{\n		result /= total_weight;", "	if (total_weight > 0)\n	{\n		result /= total_weight;", "ddgi")
    a, b = text.index("		[branch]\n		if(GetScene().voxelgrid.IsValid())"), text.index("#else\n\n	if (GTid.x < DDGI_COLOR_RESOLUTION")
    text = text[:a]+"""		// A probe inside of something solid moves out through the nearest back of a surface, one close to a wall moves away from it, and one that has the room goes home.
		// None leaves its own cell.
		bool buried = ara_buried(before), idle = ara_idle(before) && (buried ? backs * 4 > all_rays : near_front > ara_reach());
		float3 moved = offset_before;
		if (ara_full_look(age) || age == 0)
		{
			const float keep = ddgi_cellsize().y * 0.2;
			buried = backs * 4 > all_rays; idle = buried || near_front > ara_reach();
			if (buried)
				moved += near_back_way * (near_back + keep * 0.5);
			else if (near_front < keep)
				moved += dot(near_front_way, far_front_way) <= 0 ? far_front_way * min(far_front * 0.5, keep - near_front) : -near_front_way * (keep - near_front);
			else if (length(offset_before) > 0.001)
				moved -= normalize(offset_before) * min(near_front - keep, length(offset_before));
			if (any(abs(moved) > ddgi_cellsize() * 0.45))
				moved = offset_before;
		}
		ddgiProbeBuffer[probeIndex].offset = ara_remember(moved / (ddgi_cellsize() * 0.5), probeCoord, age == 255 ? 192 : age + 1, buried, idle);
	}
"""+text[b:]
    text = replace(text, "		if (push.frameIndex == 0)\n		{\n			varianceData = (DDGIVarianceData)0;", "		if (age == 0)\n		{\n			varianceData = (DDGIVarianceData)0;", "ddgi")
    # Each texel holds the rays around it weighed by the cosine, as a surface would. ara_irradiance does that once more, so the part that has a direction is brought back to what the rays saw.
    # And the texels are not of the same size on the sphere, one towards a corner of the octahedron is five times as large as one in the middle of a side.
    text = replace(text, "				radiance = SH::Add(radiance, SH::ProjectOntoL1_RGB(direction, value));\n", """				const float2 flat = abs((float2(x, y) + 0.5) / RESOLUTION * 2 - 1);
				const float side = 1 - flat.x - flat.y;
				const float2 folded = side < 0 ? 1 - flat : flat;
				const float share = pow(dot(folded, folded) + side * side, -1.5);
				all_shares += share;
				radiance = SH::Add(radiance, SH::ProjectOntoL1_RGB(direction, value * share));
""", "ddgi")
    text = replace(text, "groupshared half shared_b[DDGI_COLOR_RESOLUTION][DDGI_COLOR_RESOLUTION];\n", "groupshared half shared_b[DDGI_COLOR_RESOLUTION][DDGI_COLOR_RESOLUTION];\nRWTexture2D<float3> probe_lights : register(u2);\n", "ddgi")
    text = replace(text, "	if (groupIndex == 0)\n	{\n		SH::L1_RGB radiance", """	const uint2 tile = ara_light_pixel(probeCoord);
	probe_lights[tile + GTid.xy] = min(result, 60000);
	if (groupIndex < 4 * DDGI_COLOR_RESOLUTION + 4)
	{
		// Around the 64 directions lies a border with what comes after them on the other side of the octahedron
		const int last = DDGI_COLOR_RESOLUTION - 1, n = groupIndex, across = last + 3;
		const int2 edge = n < across ? int2(n - 1, -1) : n < 2 * across ? int2(n - across - 1, last + 1) : n < 2 * across + last + 1 ? int2(-1, n - 2 * across) : int2(last + 1, n - 2 * across - last - 1);
		int2 from = clamp(edge, 0, last);
		if (edge.x != from.x) from.y = last - from.y;
		if (edge.y != clamp(edge.y, 0, last)) from.x = last - from.x;
		probe_lights[int2(tile) + edge] = min(float3(shared_r[from.x][from.y], shared_g[from.x][from.y], shared_b[from.x][from.y]), 60000);
	}

	if (groupIndex == 0)
	{
		SH::L1_RGB radiance""", "ddgi")
    text = replace(text, "		SH::L1_RGB radiance = SH::L1_RGB::Zero();\n", "		SH::L1_RGB radiance = SH::L1_RGB::Zero();\n		float all_shares = 0;\n", "ddgi")
    text = replace(text, "		radiance = SH::Multiply(radiance, rcp(RESOLUTION * RESOLUTION * SPHERE_SAMPLING_PDF));\n", "		radiance = SH::Multiply(radiance, rcp(all_shares * SPHERE_SAMPLING_PDF));\n		for (uint way = 1; way < 4; ++way)\n			radiance.C[way] *= 1.5;\n", "ddgi")
    return replace(text, "		MultiscaleMeanEstimator(result, varianceData, push.blendSpeed);\n", "		ara_settle(result, 4 * total_weight / all_rays, varianceData, age, push.blendSpeed, ara_turns(push.rayCount, ara_idle(before)));\n", "ddgi")


def probe_edge(text):
    """Beyond the probes there is the light of the sky, as everywhere without them. Within them reflections show only as much of the sky as really arrives."""
    where, ask = "rtreflectionCS", "ddgi_sample_irradiance(surface.P, surface.N, surface.dominant_lightdir, surface.dominant_lightcolor);"
    mirror = "			lighting.indirect.specular += max(0, EnvironmentReflection_Global(surface));\n"
    text = replace(text, mirror, "			half3 ara_bounce = 0;\n			[branch] if (GetScene().ddgi.probe_buffer >= 0)\n			{\n				ara_seen = surface.V;\n				ara_bounce = "+ask+"\n				ara_sees = ara_sees_sky(surface.R, GetAmbient(surface.R)); ara_dim = half4(min(ara_irradiance(surface.R), 60000), 1 - ara_beyond);\n			}\n"+mirror, where)
    return replace(text, "lighting.indirect.diffuse = "+ask, "lighting.indirect.diffuse = ara_bounce + lighting.indirect.diffuse * ara_beyond;", where)


def occlusion_rays(text):
    # Rays meet a lighter version of each mesh. Where the picture's surface lies below that one, a ray would leave through its back and see darkness.
    return replace(text, "		RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES |\n		RAY_FLAG_ACCEPT_FIRST_HIT_AND_END_SEARCH,", "		RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES |\n		RAY_FLAG_CULL_BACK_FACING_TRIANGLES |\n		RAY_FLAG_ACCEPT_FIRST_HIT_AND_END_SEARCH,", "rtao")


def dithering(text):
    # The picture is kept in 16 bits, so only the step of the screen has to be hidden, not that of the small floats it once had.
    return replace(text, "result.rgb += (dither(DTid.xy) - 0.5) / 64.0;", "result.rgb += (dither(DTid.xy) - 0.5) / 255;", "tonemap")


def sharpen(text):
    # The renderer's own takes the same share of every difference: edges get a rim, the steps of a thin line stand out, and the dither turned into a grid that could be seen.
    # This one leaves off where there is contrast already, and dithers after it (see setDitherEnabled in view.cpp).
    return replace(text, "	output[DTid.xy] = center + (4 * center - top - bottom - left - right) * postprocess.params0[0];\n", """	const float3 low = min(center, min(min(top, bottom), min(left, right))).rgb, high = max(center, max(max(top, bottom), max(left, right))).rgb;
	const float3 share = sqrt(saturate(min(low, 1 - high) / max(high, 0.001))) * postprocess.params0[0] / (1 + 4 * postprocess.params0[0]);
	output[DTid.xy] = float4((center - share.xyzz * (top + bottom + left + right)).rgb / (1 - 4 * share) + (dither(DTid.xy) - 0.5) / 255, center.a);
""", "sharpen")


def film(text):
    # This left the outermost pixels black when the picture is drawn smaller and scaled up.
    text = replace(text, "	if(!GetCamera().is_uv_inside_scissor(uv)) // Note: uv scissoring is used because this supports upscaled resolution (FSR 2)\n		return;\n", "", "tonemap")
    # The engine's own film curve in place of Reinhard: open shadows, a soft shoulder, and bright colours that burn towards white instead of
    # clipping. Colours are mixed a little before the curve and unmixed after it (matrices from AgX by Troy Sobotka, public domain).
    text = replace(text, "half3 RRTAndODTFit(half3 v)", """float3 Film(float3 c)
{
	c = max(0, mul(float3x3(0.8425, 0.0784, 0.0792, 0.0423, 0.8785, 0.0792, 0.0424, 0.0784, 0.8791), min(c, 1000)));
	c = pow(c, 1.22);
	c = c / (c + 0.55) * 1.03;
	c = mul(float3x3(1.1969, -0.0980, -0.0990, -0.0529, 1.1519, -0.0990, -0.0530, -0.0980, 1.1511), c);
	return saturate(lerp(dot(c, float3(0.2126, 0.7152, 0.0722)), c, 1.12));
}

half3 RRTAndODTFit(half3 v)""", "tonemap")
    return replace(text, "result.rgb = tonemap(result.rgb);", "result.rgb = Film(result.rgb);", "tonemap")


def bloom(text):
    # Only what is far brighter than a white wall bleeds: lamps, fire, the sun on metal. A bright sky must not wash out what stands before it.
    # Beyond that it grows with the logarithm, so that a lamp glows and a whole sea of sun glitter is no veil. The threshold value carries the strength.
    text = replace(text, "color = min(color, 10);", "color *= min(1, 60 / max(0.001, max(color.r, max(color.g, color.b))));", "bloom")
    return replace(text, "color = max(color - bloom.threshold, 0);", "const half ara_top = max(color.r, max(color.g, color.b));\n\tcolor *= 5 * log2(1 + max(0, ara_top - 3.5) / 5) / max(0.001, ara_top) * 0.3 * bloom.threshold;", "bloom")


def shafts(text):
    # With the sun well outside the picture there are no shafts to see, only a veil over everything.
    return replace(text, "	color *= postprocess.params0.w;", "	color *= postprocess.params0.w;\n	const float2 ara_out = max(0, abs(lightPos - 0.5) - 0.5);\n	color *= saturate(1 - 2.2 * max(ara_out.x, ara_out.y));", "light shafts")


def adaptation(text):
    # Start adapted instead of blind, and never push night to look like day.
    text = replace(text, "float adaptedLuminance = luminanceLastFrame +", "if (luminanceLastFrame <= 0) luminanceLastFrame = weightedAverageLuminance;\n\t\tfloat adaptedLuminance = luminanceLastFrame +", "luminance")
    # The beam of a torch in a dark room must not burn out: the eye opens up for the dark only as far as the brightest twelfth of the picture stays below white.
    # The histogram reaches up to 128 for that (see bright_histogram in renderer.py), while the average counts nothing above 4, as it always did.
    text = replace(text, "groupshared uint histogram[LUMINANCE_NUM_HISTOGRAM_BINS];", "groupshared uint histogram[LUMINANCE_NUM_HISTOGRAM_BINS];\ngroupshared uint ara_counts[LUMINANCE_NUM_HISTOGRAM_BINS];", "luminance")
    text = replace(text, "	histogram[groupIndex] = countForThisBin * (float)groupIndex;\n", "	histogram[groupIndex] = countForThisBin * min((float)groupIndex, (2 - luminance_log_min) * luminance_log_range_rcp * (LUMINANCE_NUM_HISTOGRAM_BINS - 2) + 1);\n	ara_counts[groupIndex] = (uint)countForThisBin;\n", "luminance")
    text = replace(text, "		float luminanceLastFrame = ", """		uint ara_top = LUMINANCE_NUM_HISTOGRAM_BINS - 1;
		for (float ara_sum = ara_counts[ara_top]; ara_top > 1 && ara_sum < luminance_pixelcount / 12; ara_sum += ara_counts[ara_top])
			--ara_top;
		const float ara_bright = exp2((ara_top - 1.0) / (LUMINANCE_NUM_HISTOGRAM_BINS - 2) * luminance_log_range + luminance_log_min);
		weightedAverageLuminance = max(weightedAverageLuminance, luminance_eyeadaptionkey * min(1, pow(ara_bright / 0.9, 1 / 0.7)));
		float luminanceLastFrame = """, "luminance")
    return replace(text, "luminance_eyeadaptionkey / max(adaptedLuminance, 0.0001)", "clamp(pow(luminance_eyeadaptionkey / max(adaptedLuminance, 0.0001), 0.7), 0.125, 5.0)", "luminance")


def cloud_turns(text):
    """Of every four pixels of the clouds one is drawn in each picture. In a fixed order some points never had their turn while the camera moved at a speed that kept in step with it: they stayed as coarse
    as they were first seen, and the clouds wore a grid. Now each block has another order in every round of four."""
    a = text.index("int ComputeCheckerBoardIndex(int2 renderCoord, int subPixelIndex)"); b = text.index("}\n", a) + 2
    return text[:a] + """int ComputeCheckerBoardIndex(uint2 block, uint picture)
{
	uint h = block.x * 0x9E3779B1u ^ block.y * 0x85EBCA77u ^ picture / 4 * 0xC2B2AE3Du; h = (h ^ h >> 15) * 0x2C1B3C6Du; h ^= h >> 12;
	return ((h & 4 ? 3 : 1) * picture + h) & 3;
}
""" + text[b:]


def clouds(text):
    # Average what is seen from the first frame on, and start soft, or clouds stay blocky for two seconds after every cut.
    text = replace(text, "temporalResponseMinMax = float2(0.86, 0.96);", "temporalResponseMinMax = float2(0, 0.96);", "clouds")
    text = replace(text, "result = lerp(newResult, previousResult, previousAdditionalResult);", "result = lerp(lerp(mean, newResult, saturate((previousAdditionalResult - 0.5) * 2.5)), previousResult, previousAdditionalResult);", "clouds")
    # Compare only with neighbours at the same distance. At the outline of a horse the others are all sky, and it got a dotted white fringe.
    text = replace(text, "				float4 m2 = 0.0;\n", "				float4 m2 = 0.0;\n				float ara_count = 0;\n", "clouds")
    text = replace(text, "						float4 neighborResult = cloud_current[neighborCoord];\n\n						m1", "						float4 neighborResult = cloud_current[neighborCoord];\n						if (abs(cloud_depth_current[neighborCoord].y - newDepthResult.y) > newDepthResult.y * 0.1) continue;\n						ara_count++;\n\n						m1", "clouds")
    text = replace(text, "				float4 mean = m1 / 9.0;\n				float4 variance = (m2 / 9.0)", "				float4 mean = m1 / max(1, ara_count);\n				float4 variance = (m2 / max(1, ara_count))", "clouds")
    text = replace(text, "\t\tresult = cloud_current.SampleLevel(sampler_linear_clamp, uv, 0);\n", """\t\tif (depth != 0) result = cloud_current.SampleLevel(sampler_point_clamp, uv, 0);
		else for (int i = 0; i < 9; i++)
			result += cloud_current.SampleLevel(sampler_linear_clamp, uv + float2(i % 3 - 1, i / 3 - 1) * 2 * postprocess.resolution_rcp, 0) / 9;
""", "clouds")
    # A cloud in front of both the sky and a hill is the same cloud. Its outline against the hill got a dotted line.
    text = replace(text, "if (abs(tToDepthBuffer - previousDepthResult.y) > tToDepthBuffer * 0.1)", "if (abs(tToDepthBuffer - previousDepthResult.y) > tToDepthBuffer * 0.1 && previousDepthResult.x * 1.2 > min(tToDepthBuffer, previousDepthResult.y))", "clouds", 2)
    # In flight, near clouds slide across those behind them. Three of four pixels keep what was there before, which showed as a grid of dots:
    # hold them to what this frame sees around them, by how far the cloud has moved against the sky.
    text = replace(text, "	bool validHistory = is_saturated(prevUV)", """	float4 ara_sky = mul(GetCamera().previous_view_projection, float4(normalize(reconstruct_position(uv, 1) - GetCamera().position), 0));
	const float ara_slide = length((prevUV - (ara_sky.xy / ara_sky.w * float2(0.5, -0.5) + 0.5)) * postprocess.resolution);
	bool validHistory = is_saturated(prevUV)""", "clouds")
    text = replace(text, "#ifdef ADDITIONAL_BOX_CLAMP\n", """				[branch] if (ara_slide > 0.5)
				{
					float4 low = newResult, high = newResult;
					for (int i = 0; i < 9; ++i)
					{
						float4 near = cloud_current[clamp(int2(renderCoord) + int2(i % 3, i / 3) - 1, int2(minRenderCoord), int2(maxRenderCoord))];
						low = min(low, near); high = max(high, near);
					}
					result = lerp(result, clamp(result, low, high), saturate(ara_slide - 0.5));
				}
#ifdef ADDITIONAL_BOX_CLAMP
""", "clouds")
    text = replace(text, "	int subPixelIndex = uint(volumetricclouds_frame) % 4;\n", "	const uint subPixelIndex = uint(volumetricclouds_frame);\n", "clouds")
    return replace(text, "additionalResult = temporalResponseMinMax.y;", "additionalResult = min(temporalResponseMinMax.y, 1 / (2 - previousAdditionalResult));", "clouds")


def fog(text):
    # Below the surface of a lake, which sets the end of the fog under zero, a beam of the sun takes the colour of the water.
    text = replace(text, "\t\tfogColor += inscatteringColor;\n", "\t\tif (GetWeather().fog.height_end < 0) inscatteringColor *= fogColor / max(0.001, max3(fogColor)) * 0.3;\n\t\tfogColor += inscatteringColor;\n", "fogHF")
    # Under a closed cover the air is grey too.
    text = replace(text, "inline half4 GetFog(float distance", "#include \"araDeck.hlsli\"\ninline half4 GetFog(float distance", "fogHF")
    text = replace(text, "inscatteringColor *= UniformPhase();", "inscatteringColor *= UniformPhase() * (1 - 0.8 * AraOvercast());", "fogHF")
    return replace(text, "		fogColor = texture_skyluminancelut.SampleLevel(sampler_point_clamp, float2(0.5, 0.5), 0).rgb;\n", "		fogColor = lerp(lerp(texture_skyluminancelut.SampleLevel(sampler_point_clamp, float2(0.5, 0.5), 0).rgb, AraHaze(), AraOvercast()), GetHorizonColor(), GetWeather().rain_splash_scale);\n", "fogHF")


def sun_shadow(text):
    # Look up the sun's shadow a little above the surface, by the size of the soft edge there. A low sun drew stripes otherwise.
    # Occlusion is about light from all around. A smooth surface mirrors only a small part of that, and bright surfaces pass light on into their own corners.
    text = replace(text, "surface.occlusion + surface.ssgi;", "AraCorner(surface) + surface.ssgi;", "lightingHF")
    text = replace(text, "lighting.indirect.specular * surface.occlusion;", "lighting.indirect.specular * AraMirror(surface);", "lightingHF")
    text = replace(text, "inline void ApplyLighting(", """inline half AraMirror(in Surface surface) { return saturate(pow(abs(surface.NdotV + surface.occlusion), exp2(-16 * surface.roughness - 1)) - 1 + surface.occlusion); }
inline half3 AraCorner(in Surface surface)
{
	half ao = surface.occlusion; half3 c = surface.albedo;
	return max(ao, ((ao * (2.0404 * c - 0.3324) + (0.6417 - 4.7951 * c)) * ao + (2.7552 * c + 0.6903)) * ao);
}
inline void ApplyLighting(""", "lightingHF")
    text = replace(text, "inline void light_directional(", """inline float3 AraShadowPoint(in ShaderEntity light, in Surface surface, uint cascade, half NdotL)
{
	float4 across = load_entitymatrix(light.GetMatrixIndex() + cascade)[0];
	float texel = 2 / (length(across.xyz) * light.shadowAtlasMulAdd.x * GetFrame().shadow_atlas_resolution.x);
	return surface.P + surface.facenormal * min(0.3, texel * mad(light.GetRadius(), 8, 2.5) * sqrt(saturate(1 - NdotL * NdotL)));
}
// The same for lamps, as far as a texel of their map reaches there. It is a pyramid for each side of a lamp that shines all around, and one for a spot.
inline float3 AraLampPoint(in ShaderEntity light, in Surface surface, float3 to, float deep)
{
	const float across = dot(surface.facenormal, normalize(to)), texel = 2 * deep / (light.shadowAtlasMulAdd.x * GetFrame().shadow_atlas_resolution.x);
	return surface.facenormal * min(0.3, texel * mad(light.GetRadius(), 8, 3) * sqrt(saturate(1 - across * across)));
}
inline void light_directional(""", "lightingHF")
    text = replace(text, "light_color *= shadow_cube(light, LunnormalizedShadow, surface.pixel);", "light_color *= AraSoftCube(light, surface, LunnormalizedShadow - AraLampPoint(light, surface, LunnormalizedShadow, max3(abs(LunnormalizedShadow))));", "lightingHF")
    i = text.index("inline void light_spot("); text = text[:i]+replace(text[i:], "			float4 shadow_pos = mul(load_entitymatrix(light.GetMatrixIndex() + 0), float4(surface.P, 1));\n", "			const float4x4 ara_map = load_entitymatrix(light.GetMatrixIndex() + 0); const float3 ara_to = light.position - surface.P;\n			float4 shadow_pos = mul(ara_map, float4(surface.P + AraLampPoint(light, surface, ara_to, abs(dot(ara_to, light.GetDirection())) / length(ara_map[0].xyz)), 1));\n", "lightingHF", 2)
    text = replace(text, "load_entitymatrix(light.GetMatrixIndex() + cascade), float4(surface.P, 1)", "load_entitymatrix(light.GetMatrixIndex() + cascade), float4(AraShadowPoint(light, surface, cascade, surface_to_light.NdotL), 1)", "lightingHF")
    # The bright clouds around a hidden sun are already in every reflection. Its own sharp highlight would show it twice.
    text = replace(text, "surface.P, L, texture_transmittancelut);\n	}\n\n	lighting.direct.diffuse = mad(light_color, BRDF_GetDiffuse(surface, surface_to_light), lighting.direct.diffuse);\n	lighting.direct.specular = mad(light_color, ",
        "surface.P, L, texture_transmittancelut);\n	}\n\n	lighting.direct.diffuse = mad(light_color, BRDF_GetDiffuse(surface, surface_to_light), lighting.direct.diffuse);\n	lighting.direct.specular = mad(light_color * (1 - GetWeather().rain_length), ", "lightingHF")
    return replace(text, "load_entitymatrix(light.GetMatrixIndex() + fallback_cascade), float4(surface.P, 1)", "load_entitymatrix(light.GetMatrixIndex() + fallback_cascade), float4(AraShadowPoint(light, surface, fallback_cascade, surface_to_light.NdotL), 1)", "lightingHF")


def panel_shadow(text):
    """See wide_panels in renderer.py: nothing of the light goes where the shadow map of a panel does not look."""
    i = text.index("inline void light_rect(")
    return text[:i]+replace(text[i:], "				light_color *= shadow_2D(light, shadow_pos.z, shadow_uv.xy, 0, surface.pixel);\n			}\n", "				light_color *= shadow_2D(light, shadow_pos.z, shadow_uv.xy, 0, surface.pixel) * (1 - smoothstep(0.35, 1, length(shadow_pos.xy)));\n			}\n			else light_color = 0;\n", "lightingHF")


def soft_lamps(text):
    """See araSoft.hlsli."""
    ask = "shadow_2D(light, shadow_pos.z, shadow_uv.xy, 0, surface.pixel)"
    for name, size in (("light_spot", "light.GetRadius() * 2"), ("light_rect", "float2(light_length, light_height)")):
        i = text.index(f"inline void {name}("); j = text.index(ask, i)
        text = text[:j]+f"AraSoftShadow(light, surface, {size}, ara_map, shadow_pos.xyz, shadow_uv, shadow_pos.w)"+text[j+len(ask):]
    # What a shadow leaves of the light may have a colour, see araLight.hlsli
    text = replace(text, "in half shadow_mask = 1)", "in half3 shadow_mask = 1)", "lightingHF", 4)
    text = replace(text, "	if (shadow_mask <= 0.001)\n", "	if (all(shadow_mask <= 0.001))\n", "lightingHF", 4)
    return replace(text, "inline void light_point(", '#include "araSoft.hlsli"\ninline void light_point(', "lightingHF")


def shared_lamps(text):
    """The light of the picture itself has a loop over the lamps of its own, see araLight.hlsli."""
    text = replace(text, "inline void TiledLighting(", '#ifdef ARA_TOGETHER\n#include "araLight.hlsli"\n#endif\n#ifdef ARA_FAR_TREE\n#include "araPicture.hlsli"\n#endif\ninline void TiledLighting(', "shadingHF")
    text = replace(text, "			light_directional(light, surface, lighting, shadow_mask);\n", "#ifdef ARA_FAR_TREE\n			[branch] if (entity_index == iterator.first_item()) { AraFarSun(light, surface, lighting); continue; }\n#endif\n			light_directional(light, surface, lighting, shadow_mask);\n", "shadingHF")
    text = replace(text, "	[branch]\n	if (!directional_lights().empty())\n", "#ifdef ARA_TOGETHER\n	AraLamps(surface, lighting, flatTileIndex, camera);\n#else\n	[branch]\n	if (!directional_lights().empty())\n", "shadingHF")
    return replace(text, "	// Capsule shadows and capsule reflection blockers:\n", "#endif // ARA_TOGETHER\n	// Capsule shadows and capsule reflection blockers:\n", "shadingHF")


def panel_power(text):
    """A panel lights what is in front of it as strongly as a lamp of the same power would. The renderer counted its size and its distance twice, which left next to nothing but its reflection.
    The solid angle comes from van Oosterom and Strackee, which stays exact for lamps that are small or far."""
    i = text.index("inline void light_rect("); head, text = text[:i], text[i:]
    a, b = text.index("	// Solid angle based on the Frostbite"), text.index("	surface_to_light.NdotL = solid_angle * 0.2 * (")
    text = text[:a]+"""	// The light of a panel by its solid angle, see Moving Frostbite to Physically Based Rendering by Sebastien Lagarde and Charles de Rousiers
	const float3 r0 = p0 - surface.P, r1 = p1 - surface.P, r2 = p2 - surface.P, r3 = p3 - surface.P;
	const float3 v0 = normalize(r0), v1 = normalize(r1), v2 = normalize(r2), v3 = normalize(r3);
	const float ara_front = dot(surface.P - light.position, forward) * light_area;
	const float solid_angle = 2 * (atan2(ara_front / (length(r0) * length(r1) * length(r2)), 1 + dot(v0, v1) + dot(v1, v2) + dot(v2, v0)) + atan2(ara_front / (length(r0) * length(r2) * length(r3)), 1 + dot(v0, v2) + dot(v2, v3) + dot(v3, v0)));

"""+text[b:]
    text = replace(text, "	light_color = AraReach(light_color, attenuation_pointlight(dist2, range, light.GetRange2Rcp()));", "	const float ara_fall = attenuation_pointlight(dist2, range, light.GetRange2Rcp()); const half3 ara_full = AraReach(light_color, ara_fall * dist2 / light_area);\n	light_color = AraReach(light_color, ara_fall * saturate(dot(-L, forward)));", "lightingHF")
    return head+replace(text, "half3 light_color_diffuse = light_color * light_area * PI; // I increase the light color by the surface area, because I want larger lights to illuminate more.", "half3 light_color_diffuse = ara_full;", "lightingHF")


def sky_light(text):
    return replace(text, "		ambient = cubemap.SampleLevel(sampler_linear_clamp, N, mipcount).rgb;\n", "		ambient = cubemap.SampleLevel(sampler_linear_clamp, N, mipcount).rgb;\n		ambient = lerp(dot(ambient, half3(0.2126, 0.7152, 0.0722)), ambient, 0.72); // see sky\n", "lightingHF")


def sun_colour(text):
    # A light this weak is the moon: a larger disc with seas on it, and stars around it.
    text = replace(text, "	float sunCosHalfApexAngle = cos(sunHalfApexAngleRadian);\n", "	float ara_moon = saturate(1.5 - dot(GetSunColor(), half3(0.33, 0.34, 0.33)));\n	float sunCosHalfApexAngle = cos(sunHalfApexAngleRadian * (1 + ara_moon * 1.6));\n", "skyAtmosphere")
    text = replace(text, "			retval = weight * sunIlluminance;\n", """			retval = weight * sunIlluminance;
			[branch] if (ara_moon > 0)
			{
				float3 ara_side = normalize(cross(sunDirection, float3(0, 1, 0.01))), ara_top = cross(ara_side, sunDirection);
				float2 ara_at = float2(dot(worldDirection, ara_side), dot(worldDirection, ara_top)) / sin(sunHalfApexAngleRadian * (1 + ara_moon * 1.6));
				float ara_seas = smoothstep(0.42, 0.62, noise_gradient_3D(float3(ara_at * 1.7 + 3.7, 0.5)) * 0.75 + noise_gradient_3D(float3(ara_at * 6, 9)) * 0.25);
				retval *= lerp(1, 9 * lerp(1, 0.5, ara_seas) * (0.75 + 0.25 * sqrt(saturate(1 - dot(ara_at, ara_at)))), ara_moon);
			}
""", "skyAtmosphere")
    text = replace(text, "float stars_visibility = pow(saturate(1 - sunDirection.y), 2);", "float stars_visibility = lerp(pow(saturate(1 - sunDirection.y), 2), 0.8, ara_moon);", "skyAtmosphere")
    # A low sun is orange, but the light that comes through a closed cover has mixed with that of the whole sky.
    return replace(text, "	return atmosphereTransmittance;\n}\n\nfloat3 GetSkyWorldCameraOrigin", "	return lerp(atmosphereTransmittance, dot(atmosphereTransmittance, half3(0.3, 0.55, 0.15)) * half3(0.96, 1, 1.06), 0.85 * GetWeather().rain_length);\n}\n\nfloat3 GetSkyWorldCameraOrigin", "skyAtmosphere")


def sun_haze(text):
    # Little sun reaches the air under a closed cover.
    text = replace(text, "	float marchedDistance = 0;\n", """	// Below the surface of a lake, see Weather.Under: beams in the colour of the water, broken up by the waves above
	const ShaderFog fog = GetWeather().fog;
	const bool under = fog.height_end < 0;
	const float3 tint = under ? GetHorizonColor() / max(0.001, max3(GetHorizonColor())) * 0.45 : 1;
	if (under)
	{
		float dist = intersectPlaneClampInfiniteDist(GetCamera().position, -V, float3(0, 1, 0), fog.height_start);
		if (dist > 0 && dist < cameraDistance)
		{
			P = GetCamera().position - V * dist;
			cameraDistance = dist;
		}
	}

	float marchedDistance = 0;
""", "volumetricLight_Directional")
    # A straight line stays one in the space of each shadow map, and it only gets nearer: no place has to be turned into every map at every step
    text = replace(text, "	// Perform ray marching to integrate light volume along view ray:\n", """	const uint cascades = light.GetShadowCascadeCount();
	uint cascade = 0;
	float3 at = 0, along = 0, next = 0, next_along = 0; // in the map that is looked up, and in the next smaller one
	[loop]
	for (; cascade < cascades; ++cascade)
	{
		const float4x4 map = load_entitymatrix(light.GetMatrixIndex() + cascade);
		at = mul(map, float4(P, 1)).xyz;
		along = mul((float3x3)map, V * stepSize);
		if (is_saturated(clipspace_to_uv(at))) break;
	}
	[branch]
	if (cascade > 0)
	{
		const float4x4 map = load_entitymatrix(light.GetMatrixIndex() + cascade - 1);
		next = mul(map, float4(P, 1)).xyz;
		next_along = mul((float3x3)map, V * stepSize);
	}
	const float3 start = P;
	// Perform ray marching to integrate light volume along view ray:
""", "volumetricLight_Directional")
    a, b = text.index("		for (uint cascade = 0;"), text.index("		if (GetFrame().options & OPTION_BIT_VOLUMETRICCLOUDS_CAST_SHADOW)")
    text = text[:a]+"""		[loop]
		while (cascade > 0 && is_saturated(clipspace_to_uv(next + next_along * i)))
		{
			at = next;
			along = next_along;
			[branch]
			if (--cascade > 0)
			{
				const float4x4 map = load_entitymatrix(light.GetMatrixIndex() + cascade - 1);
				next = mul(map, float4(start, 1)).xyz;
				next_along = mul((float3x3)map, V * stepSize);
			}
		}
		shadow = saturate(AraOpen(P, 0) * 40); // not in caves, see open_sky
		[branch]
		if (cascade < cascades && shadow.r > 0)
			shadow *= shadow_2D(light, at.z + along.z * i, clipspace_to_uv(at.xy + along.xy * i), cascade, input.pos.xy);

"""+text[b:]
    text = replace(text, "		accumulation += shadow;\n", """		[branch]
		if (under)
		{
			const float2 top = P.xz + L.xz / max(0.2, L.y) * (fog.height_start - P.y);
			shadow *= 0.35 + 2.2 * pow(saturate(noise_simplex_2D(top * 0.55 + GetTime() * 0.12) * 0.35 + noise_simplex_2D(top * 1.4 - GetTime() * 0.2) * 0.25 + 0.5), 4);
		}
		accumulation += shadow;
""", "volumetricLight_Directional")
    text = replace(text, "		// Evaluate sample height for height fog", "		shadow *= AraSmokeShadow(P);\n\n		// Evaluate sample height for height fog", "volumetricLight_Directional")
    return replace(text, "* atmosphere_transmittance, 1)));", "* atmosphere_transmittance * (1 - 0.85 * AraOvercast()) * tint, 1)));", "volumetricLight_Directional")


def sky_detail(text):
    return "#define ARA_SKY_DETAIL\n"+text


def emit(text):
    text = replace(text, "GetFrame().frame_count);", "GetFrame().frame_count - (uint(GetFrame().blue_noise_phase) << 20)); // the same sparks whatever ara_seed says", "emit")
    # Velocity is relative to where a burst faces, so one emitter can spray in any direction.
    text = replace(text, "float2((rng.next_float() - 0.5f) * xParticleRandomFactor * PI * 2,", "float2((rng.next_float() - 0.5f) * (EmitterGetMaterial().userdata.w >> 8) / 255.0 * PI * 2,", "emit")
    # Scaling the node scales the whole effect. For a box of emission the scale is the size of the box instead.
    text = replace(text, "float3 velocity = xParticleVelocity;", """float3x3 ara_turn = transpose((float3x3)worldMatrix);
	float ara_scale = length(ara_turn[0]);
	ara_turn = transpose(float3x3(normalize(ara_turn[0]), normalize(ara_turn[1]), normalize(ara_turn[2])));
#if defined(EMITTER_VOLUME) || defined(EMIT_FROM_MESH)
	ara_scale = 1;
#endif
	float3 velocity = mul(ara_turn, xParticleVelocity) * ara_scale;""", "emit")
    text = replace(text, "* xParticleNormalFactor;", "* xParticleNormalFactor * ara_scale;", "emit")
    return replace(text, "* (rng.next_float() - 0.5f) * xParticleRandomFactor;\n\n\t// create", "* (rng.next_float() - 0.5f) * xParticleRandomFactor;\n\tparticleStartingSize *= ara_scale;\n\n\t// create", "emit")


def sheet_frame(text, elapsed="(particle.maxLife - particle.life)"):
    # Looping sheets start every particle at another frame, or a row of fires would flicker as one.
    return replace(text, f"((xEmitterFrameStart + {elapsed} * xEmitterFrameRate) % xEmitterFrameCount)",
                   f"((xEmitterFrameStart + (particleIndex * 7) % xEmitterFrameCount + (particle.maxLife - particle.life) * xEmitterFrameRate) % xEmitterFrameCount)", "particle sheet")


def simulate(text):
    # Half of the sprites are mirrored, so the same sheet is not recognised twice.
    text = replace(text, "quadPos.xy = mul(quadPos.xy, rot);", "if ((EmitterGetMaterial().userdata.w & 2) && (particleIndex & 1)) quadPos.x = -quadPos.x;\n\t\t\tquadPos.xy = mul(quadPos.xy, rot);", "simulate")
    return sheet_frame(text)


def haze_input(text):
    return replace(text, "	nointerpolation uint color : PARTICLECOLOR;\n", "	nointerpolation uint color : PARTICLECOLOR;\n	half3 light : LIGHT;\n	half4 air : AIR;\n", "particle")


def haze_corner(text, mesh=False):
    """Light for thin haze, and how far in front of its picture a puff begins, see araHaze.hlsli."""
    text = replace(text, '#include "emittedparticleHF.hlsli"\n', '#include "emittedparticleHF.hlsli"\n#include "araHaze.hlsli"\n', "particle")
    if mesh:
        text = replace(text, "	half2 unrotated_uv : UNROTATED_UV;\n", "	half2 unrotated_uv : UNROTATED_UV;\n	half3 light : LIGHT;\n	half4 air : AIR;\n", "particle")
        return replace(text, "		verts[tig * BILLBOARD_VERTEXCOUNT + i] = Out;", "		AraHaze(EmitterGetMaterial(), lerp(position, particle.position, 0.3), Out.light, Out.air);\n	Out.pos.z = AraFront(EmitterGetMaterial(), position, size, Out.pos);\n		verts[tig * BILLBOARD_VERTEXCOUNT + i] = Out;", "particle")
    return replace(text, "	Out.frameBlend = half(frameBlend);\n", "	Out.frameBlend = half(frameBlend);\n	AraHaze(EmitterGetMaterial(), lerp(position, particle.position, 0.3), Out.light, Out.air);\n	Out.pos.z = AraFront(EmitterGetMaterial(), position, size, Out.pos);\n", "particle")


def ball_shadow(text):
    """A puff casts the shadow of a ball. The flat picture that faces the sun sinks into the ground behind it, which cut the shadow off along a
    straight line. So the picture stands at the front of the ball, and its texels remember the front and the back in turn, see AraTint: what
    lies deeper in the smoke gets less light."""
    text = replace(text, "	VertextoPixel Out;\n", "	VertextoPixel Out;\n	Out.light = 0; Out.air = 0;\n", "particle")
    return replace(text, "	Out.pos = mul(camera.view_projection, Out.pos);\n", """	Out.pos = mul(camera.view_projection, Out.pos);
	float4 ara_front = mul(camera.view_projection, float4(position + mul(float3(0, 0, -0.45 * particleSize), (float3x3)camera.view), 1));
	float ara_near = max(Out.pos.z / Out.pos.w, min(1, ara_front.z / max(ara_front.w, 0.05)));
	Out.light.x = half(ara_near - Out.pos.z / Out.pos.w);
	Out.pos.z = ara_near * Out.pos.w;
""", "particle")


def ball_depth(text):
    text = replace(text, "	color.rgb = lerp(1, color.rgb, opacity);\n", "	if (material.userdata.w & 1) color.rgb = 1; // these hold light from three sides, not a colour\n	color.rgb = lerp(1, color.rgb, opacity);\n", "particle")
    return replace(text, "	color.a = input.pos.z; // secondary depth\n", "	color.a = input.pos.z - input.light.x * 2.2 * ((uint(input.pos.x) + uint(input.pos.y)) & 1); // secondary depth: the front and the back of the ball in turn, see AraTint\n", "particle")


def volume_sprites(text):
    text = replace(text, "	[branch]\n	if (color.a > 0)\n	{\n		float3 N;", """	[branch]
	if (material.userdata.w & 4)
	{
		color.a *= saturate((input.pos.w - camera.z_near) / (input.size * 0.5)); // thins out instead of slicing through the camera
		color.rgb = lerp(color.rgb * input.light, input.air.rgb, input.air.a);
		return max(0, color);
	}
	[branch]
	if (color.a > 0)
	{
		float3 N;""", "particle")
    text = replace(text, '#include "objectHF.hlsli"\n', '#include "objectHF.hlsli"\n#ifdef EMITTEDPARTICLE_LIGHTING\n#include "araVolumePS.hlsli"\n#endif\n', "particle")
    return replace(text, "\tShaderMaterial material = EmitterGetMaterial();\n", "\tShaderMaterial material = EmitterGetMaterial();\n#ifdef EMITTEDPARTICLE_LIGHTING\n\t[branch] if (material.userdata.w & 1)\n\t\treturn AraVolume(input, material, pos3D, pixel, ScreenCoord, camera);\n#endif\n", "particle")


def volume_light(text):
    text = replace(text, '#include "surfaceHF.hlsli"\n', '#include "surfaceHF.hlsli"\n#include "araVolume.hlsli"\n', "brdf")
    text = replace(text, "\t\tNdotL_sss = saturate(NdotL_sss);\n\t}", "\t\tNdotL_sss = saturate(NdotL_sss);\n#ifdef EMITTEDPARTICLE_LIGHTING\n\t\tif (ara_volume)\n\t\t{\n\t\t\tNdotL = 1;\n\t\t\tNdotL_sss = AraVolumeLight(L);\n\t\t\tF = 0;\n\t\t}\n#endif\n\t}", "brdf")
    # The highlight of a lamp with a size is as large as the lamp, and only as bright as its light spread over that size.
    text = replace(text, "	half3 F;		// fresnel term computed from VdotH\n", "	half3 F;		// fresnel term computed from VdotH\n	half spread;	// how much the size of the lamp widens a highlight\n", "brdf")
    text = replace(text, "		F = F_Schlick(surface.f0, VdotH);\n", "		F = lerp(F_Schlick(surface.f0, VdotH), surface.f0, 0.8 * sqr(surface.roughness)); // seen flat along, a rough wall hides its own shine\n		spread = 0;\n", "brdf")
    # What a surface mirrors it cannot scatter. How much that is depends on how flat the eye looks along it, not on the half way to the lamp: seen from far a rough ground was too bright by a tenth.
    text = replace(text, "	half3 diffuse = (1 - lerp(surface_to_light.F, 0, saturate(surface.sss.a)));\n", """#ifdef EMITTEDPARTICLE_LIGHTING
	half3 diffuse = (1 - lerp(surface_to_light.F, 0, saturate(surface.sss.a)));
#else
	half3 diffuse = (1 - lerp(surface.F, 0, saturate(surface.sss.a)));
#endif
""", "brdf")
    text = replace(text, "half3 BRDF_GetSpecular(", "inline half AraSpread(half a, half spread) { return sqr(a / saturate(a + spread)); }\nhalf3 BRDF_GetSpecular(", "brdf")
    text = replace(text, "	half Vis = V_SmithGGXCorrelated_Anisotropic(", "	D *= AraSpread(sqrt(surface.aniso.at * surface.aniso.ab), surface_to_light.spread);\n	half Vis = V_SmithGGXCorrelated_Anisotropic(", "brdf")
    # Where bumps lean away from the eye the formula has no answer, and a rough wall seen flat along got plain bright patches.
    text = replace(text, "	half Vis = V_SmithGGXCorrelated(roughnessBRDF, surface.NdotV, surface_to_light.NdotL);", "	D *= AraSpread(roughnessBRDF, surface_to_light.spread);\n	half Vis = V_SmithGGXCorrelated(roughnessBRDF, max(surface.NdotV, surface.roughness * 0.2), max(surface_to_light.NdotL, surface.roughness * 0.2));", "brdf")
    text = replace(text, "	inline void create(in Surface surface, in highp float3 Lnormalized)\n", """	inline void wrap(in Surface surface, half size)
	{
#if !defined(EMITTEDPARTICLE_LIGHTING) && !defined(CARTOON)
		const half n = dot(L, surface.N);
		size = min(size, 1);
		if (size > 0.02 && abs(n) < size)
		{
			NdotL = sqr(n + size) / (4 * size);
			NdotL_sss = max(NdotL_sss, saturate((NdotL + surface.sss.rgb) * surface.sss_inv.rgb));
		}
#endif
	}

	inline void create(in Surface surface, in highp float3 Lnormalized)
""", "brdf")
    return replace(text, "	Vis = V_Kelemen(", "	D *= AraSpread(clearcoat_roughnessBRDF, surface_to_light.spread);\n	Vis = V_Kelemen(", "brdf")


def lamp_size(text):
    text = replace(text, "		// Energy conservation for radius:\n		light_color /= max(1, sphere_volume(light.GetRadius()));\n", "", "lightingHF", 2)
    text = replace(text, "		surface_to_light.create(surface, L); // recompute all surface-light vectors\n", "		surface_to_light.create(surface, L); // recompute all surface-light vectors\n		surface_to_light.spread = light.GetRadius() * rsqrt(dot(Lunnormalized, Lunnormalized)) / 3;\n", "lightingHF", 2)
    # A surface that turns away from the middle of a lamp still sees a part of a large one.
    return replace(text, "	surface_to_light.create(surface, L);\n		\n", "	surface_to_light.create(surface, L);\n	surface_to_light.wrap(surface, light.GetRadius() * dist_rcp);\n		\n", "lightingHF", 2)


def glow_in_gas(text):
    # A flame lights its own smoke from its whole body, not from a point in the middle of it. A wall is never closer to a lamp than the lamp's own surface.
    text = replace(text, "inline void light_point(", "#ifdef EMITTEDPARTICLE_LIGHTING\n#define AraNear(light, dist2) (dist2 + light.GetRadius() * light.GetRadius())\n#else\n#define AraNear(light, dist2) max(dist2, light.GetRadius() * light.GetRadius())\n#endif\ninline void light_point(", "lightingHF")
    text = replace(text, "light_color *= attenuation_pointlight(dist2, range, light.GetRange2Rcp()); //", "light_color = AraReach(light_color, attenuation_pointlight(dist2, range, light.GetRange2Rcp())); //", "lightingHF")
    return replace(text, "light_color *= attenuation_pointlight(dist2, range, light.GetRange2Rcp());", "light_color = AraReach(light_color, attenuation_pointlight(AraNear(light, dist2), range, light.GetRange2Rcp()));", "lightingHF")


# Half floats end at 65504: a light could not be stronger than that, and none reached further than 256 m. Lamps are stored at 1/64 of their strength (see
# far_lights in renderer.py), and distances are whole floats.
def far_lights(text):
    a, b = text.index("inline half attenuation_pointlight("), text.index("#ifdef EMITTEDPARTICLE_LIGHTING\n#define AraNear")
    text = text[:a] + """inline float AraFalloff(float dist2, float range2_rcp)
{
	const float k = dist2 * range2_rcp;
	return saturate(1 - k * k) / max(0.002, dist2);
}
inline float attenuation_pointlight(in float dist2, in half range, in float range2_rcp)
{
	return AraFalloff(dist2, range2_rcp) * 64;
}
inline half3 AraReach(float3 color, float falloff)
{
	color *= falloff;
	return half3(color * min(1, 16000 / max(1, max(color.r, max(color.g, color.b)))));
}
""" + text[b:]
    text = replace(text, "inline half attenuation_spotlight(in half dist2, in half range, in half range2_rcp,", "inline float attenuation_spotlight(in float dist2, in half range, in float range2_rcp,", "lightingHF")
    text = replace(text, "half attenuation = attenuation_pointlight(dist2, range, range2_rcp);", "float attenuation = attenuation_pointlight(dist2, range, range2_rcp);", "lightingHF")
    text = replace(text, "light_color *= attenuation_spotlight(dist2, range, light.GetRange2Rcp(), spot_factor, light.GetAngleScale(), light.GetAngleOffset());", "light_color = AraReach(light_color, attenuation_spotlight(AraNear(light, dist2), range, light.GetRange2Rcp(), spot_factor, light.GetAngleScale(), light.GetAngleOffset()));", "lightingHF")
    return long_distances(text, 3)


def long_distances(text, count=1):
    text = replace(text, "const half dist2 = ", "const float dist2 = ", "light distance", count)
    return replace(text, "const half range2 = range * range;", "const float range2 = float(range) * range;", "light distance", count)


def figure_shade(text):
    text = replace(text, "saturate(attenuation_pointlight(", "saturate(AraFalloff(", "shadingHF", 2)
    return replace(text, ", range, entity.GetRange2Rcp())", ", entity.GetRange2Rcp())", "shadingHF", 2)


def light_range(text):
    # Whether something that colours light is in a step of the sun's shadow map or in the map of a lamp, see coloured_maps in renderer.py
    text = replace(text, "	inline bool IsStaticLight()\n", "	inline bool HasGlass(uint cascade = 0)\n	{\n		return GetFlags() & (32u << min(cascade, 2u));\n	}\n	inline bool IsStaticLight()\n", "ShaderInterop_Renderer")
    return replace(text, "\tinline half GetRange2Rcp()\n\t{\n\t\treturn GetColor().a;", "\tinline float GetRange2Rcp()\n\t{\n\t\tconst float rcp = GetColor().a;\n\t\treturn rcp * rcp;", "ShaderInterop_Renderer")


def shadow_colours(text):
    """What glass lets through is only looked up in maps that hold some, see coloured_maps in renderer.py."""
    text = replace(text, "half2 radius, min16uint2 pixel)\n", "half2 radius, min16uint2 pixel, bool glass)\n", "shadowHF")
    text = replace(text, "inline half3 sample_shadow(float2 uv, float cmp, float4 uv_clamping,", """// What is left of the light behind glass and smoke. The texels of a puff remember the front and the back of its ball in turn, see ball_depth: between the two it gets darker little by little
inline half3 AraTint(Texture2D<half4> map, float2 uv, float4 border, float cmp)
{
	const float2 at = uv * GetFrame().shadow_atlas_resolution - 1.5, first = floor(at), part = at - first;
	const bool odd = (int(first.x) + int(first.y)) & 1;
	float behind = 0;
	float3 colour = 0;
	for (uint i = 0; i < 4; ++i) // three by three texels, wherever they begin
	{
		const float2 place = clamp((first + 1 + 2 * float2(i & 1, i >> 1)) * GetFrame().shadow_atlas_resolution_rcp, border.xy, border.zw);
		const float2 x = i & 1 ? float2(1, part.x) : float2(1 - part.x, 1), y = i & 2 ? float2(1, part.y) : float2(1 - part.y, 1);
		const float share = (x.x + x.y) * (y.x + y.y);
		const float4 deep = map.GatherAlpha(sampler_linear_clamp, place);
		const float one = max(deep.x, deep.z), other = max(deep.y, deep.w), front = odd ? one : other, back = odd ? other : one;
		behind += saturate((front - cmp) / max(back > 0 ? front - back : 0, 1e-6)) * share;
		colour += map.SampleLevel(sampler_linear_clamp, place, 0).rgb * share;
	}
	return lerp(1, colour / 9, behind / 9);
}

inline half3 sample_shadow(float2 uv, float cmp, float4 uv_clamping,""", "shadowHF")
    a, b = text.index("	half3 shadow = 0;\n	const half cmpf16 = (half)cmp;\n"), text.index("// This is used to clamp the uvs to last texel center")
    text = text[:a]+"""	half3 shadow = 0;
#ifdef DISABLE_SOFT_SHADOWMAP
	const float2 at = clamp(uv, uv_clamping.xy, uv_clamping.zw);
	[branch]
	if (glass)
	{
		const half4 tint = texture_shadowatlas_transparent.SampleLevel(sampler_linear_clamp, at, 0);
		shadow = texture_shadowatlas.SampleCmpLevelZero(sampler_cmp_depth, at, cmp).r * lerp(1, tint.rgb, step((half)cmp, tint.a));
	}
	else shadow = texture_shadowatlas.SampleCmpLevelZero(sampler_cmp_depth, at, cmp).r;
	return shadow;
#else
	const float2 spread = GetFrame().shadow_atlas_resolution_rcp.xy * mad(radius, 8, 2); // remap radius to try to match ray traced shadow result
	[branch]
	if (glass)
		shadow = AraTint(texture_shadowatlas_transparent, uv, uv_clamping, cmp);
	else shadow = 1;
	half open = 0;
	[loop]
	for (min16uint i = 0; i < soft_shadow_sample_count; ++i)
		open += texture_shadowatlas.SampleCmpLevelZero(sampler_cmp_depth, clamp(mad(vogel_points[i], spread, uv), uv_clamping.xy, uv_clamping.zw), cmp).r;
	return shadow * open * soft_shadow_sample_count_rcp;
#endif
}

"""+text[b:]
    text = replace(text, ": light.GetRadius(), pixel);\n", ": light.GetRadius(), pixel, light.HasGlass(cascade));\n", "shadowHF")
    return replace(text, "shadow_border_clamp(light, uv_slice.z), light.GetRadius(), pixel);\n", "shadow_border_clamp(light, uv_slice.z), light.GetRadius(), pixel, light.HasGlass());\n", "shadowHF")


def contact_shadows(text):
    # The size of the small mask arrives uninitialised, and the last column and row read outside it as full shadow.
    text = replace(text, "const float2 lowres_size = postprocess.params1.xy;", "uint2 ara_low;\n\tinput.GetDimensions(ara_low.x, ara_low.y);\n\tconst float2 lowres_size = ara_low;", "rtshadow_upsample")
    text = replace(text, "const float2 lowres_texel_size = postprocess.params1.zw;", "const float2 lowres_texel_size = 1.0 / lowres_size;", "rtshadow_upsample")
    # It also blends the wrong four: every other row and column was off by one, and the upper two were swapped, so edges looked like combs.
    for i, (offset, right) in enumerate((("0, 1",) * 2, ("1, 1",) * 2, ("0, 0", "1, 0"), ("1, 0", "0, 0"))):
        text = replace(text, f"uint2 pixel{i} = DTid.xy / 2 + uint2({offset});", f"uint2 pixel{i} = clamp(int2(floor(sam_pixel)) + int2({right}), 0, int2(ara_low) - 1);", "rtshadow_upsample")
    return text


def shadow_backs(text):
    """What faces away from a light counted as in full shadow. How much a bump, a leaf or something beside a large lamp gets is not decided here, and it had hard black patches."""
    return replace(text, "					shadow_mask[mask_bucket] |= mask << mask_shift;\n				}\n", "					shadow_mask[mask_bucket] |= mask << mask_shift;\n				}\n				else\n				{\n					shadow_mask[shadow_index / 4] |= 255u << ((shadow_index % 4) * 8);\n				}\n", "screenspaceshadow")


def every_surface(text):
    """Rays meet any surface, so these shaders carry all of them in a cheap form without fine detail."""
    return "#ifndef ARA_EVERY_SURFACE\n#define ARA_EVERY_SURFACE\n#endif\n"+text


def ray_part(text):
    # Rays meet one lighter version of every mesh, see light_ray_scene in renderer.py, while the instance describes the version that is on screen.
    return text+"""
#ifndef ARA_RAY_PART
#define ARA_RAY_PART
inline uint AraRayPart(uint instance, uint part)
{
	ShaderMeshInstance inst = load_instance(instance);
	uint per = max(1, inst.geometryCount), levels = max(1, inst.baseGeometryCount / per), level = GetFrame().options & (1u << 23) ? 0 : min(levels > 6 ? 3 : 2, levels - 1); // see ara_truth
	return inst.baseGeometryOffset + level * per + part - inst.geometryOffset;
}
// Where the lighter version stands out a little in front of the surface that a ray starts on, a thing with two sides would shade and mirror its own inside. Meeting that does not count: the ray goes on behind it
inline bool AraOwnBack(float met, uint instance, inout RayDesc ray)
{
	if (met > min(0.2, load_instance(instance).radius * 0.08)) return false;
	ray.TMin = met + 0.0005;
	return true;
}
inline bool AraLetsThrough(uint instance, uint part)
{
	ShaderMaterial material = load_material(load_geometry(load_instance(instance).geometryOffset + part).materialIndex);
	return material.IsTransparent() || !material.IsCastingShadow();
}
#endif
"""


def past_own_back(text, start, end, where):
    """See AraOwnBack. start is the first line of a trace and end the first one after its loop."""
    text = replace(text, start, "	[loop] for (uint ara_back = 0; ara_back < 4; ++ara_back)\n	{\n"+start, where)
    return replace(text, end, "	if (q.CommittedStatus() != COMMITTED_TRIANGLE_HIT || q.CommittedTriangleFrontFace() || !AraOwnBack(q.CommittedRayT(), q.CommittedInstanceID(), ray)) break;\n	}\n"+end, where)


def ray_parts(text):
    for kind in ("Candidate", "Committed"):
        text = text.replace(f"q.{kind}GeometryIndex()", f"AraRayPart(q.{kind}InstanceID(), q.{kind}GeometryIndex())")
    return text


def mirrored_once(text):
    # What the screen or rays found replaces what the probe shows, inside each layer. Upstream put it in place of all layers together with
    # the strength of the lowest one, so lacquer lost its reflections.
    text = replace(text, "inline half3 EnvironmentReflection_Global(in Surface surface)\n", """static half4 ara_traced = 0;
// How far a surface shows what the screen or rays found: beyond that the light gathered for each pixel says more, or the picture of the surroundings is as good
inline half AraMirrors(half roughness) { return GetCamera().texture_rtdiffuse_index >= 0 ? saturate((0.45 - roughness) * 6.5) : saturate((0.6 - roughness) * 8); }
inline half3 AraMirrored(half3 probe) { return lerp(probe, ara_traced.rgb, ara_traced.a); }
#ifdef CLEARCOAT
#define ARA_UNDER(probe) (probe)
#define ARA_COVERED false
#else
#define ARA_UNDER(probe) AraMirrored(probe)
#define ARA_COVERED true
#endif // CLEARCOAT
#include "araRoom.hlsli"
// covered: what the screen or rays found lies over it, so there may be nothing left to see
inline half3 AraAround(float3 P, uint2 pixel, half3 R, half roughness, half3 sky, bool covered)
{
#ifndef ENVMAPRENDERING
#ifdef ARA_GATHERED
	if (covered) return ara_dim.rgb; // the rays bring what a smooth surface shows and the light gathered for the pixel what a rough one does, and together they cover it all
#endif
	[branch] if (covered && ara_traced.a > 0.99) return sky;
	[branch] if (ara_rough > 0.99) return ara_dim.rgb;
	const half4 near = AraRoom(P, R, roughness, pixel, 0.014);
	return lerp(near.a < 0 ? sky : lerp(lerp(sky, ara_dim.rgb, ara_dim.a), near.rgb, near.a), ara_dim.rgb, ara_rough);
#else
	return sky;
#endif // ENVMAPRENDERING
}
inline half3 EnvironmentReflection_Global(in Surface surface)
""", "lightingHF")
    for way, coat in (("surface.R", "surface.clearcoat.R"), ("R_parallaxCorrected", "R_parallaxCorrected")):
        text = replace(text, f"envColor = cubemap.SampleLevel(sampler_linear_clamp, {way}, MIP).rgb * surface.F;", f"envColor = ARA_UNDER(cubemap.SampleLevel(sampler_linear_clamp, {way}, MIP).rgb) * surface.F;", "lightingHF")
        text = replace(text, f"envColor += cubemap.SampleLevel(sampler_linear_clamp, {coat}, MIP).rgb * surface.clearcoat.F;", f"envColor += AraMirrored(cubemap.SampleLevel(sampler_linear_clamp, {coat}, MIP).rgb) * surface.clearcoat.F;", "lightingHF")
    return text


def traced_first(where, light, uv):
    """The traced reflections are read before the lighting instead of being laid over it. Rough surfaces have no use for them, see setReflectionRoughnessCutoff in view.cpp:
    they fade out before that, or a wall whose roughness varies around the limit would be spotted."""
    read = f"		half4 ssr = bindless_textures_half4[descriptor_index(camera.texture_ssr_index)].SampleLevel(sampler_linear_clamp, {uv}, 0);\n"
    merge = "	[branch]\n	if (camera.texture_ssr_index >= 0)\n	{\n" + read + "		lighting.indirect.specular = lerp(lighting.indirect.specular, ssr.rgb * surface.F, ssr.a);\n	}\n"
    guard = "#if !defined(CARTOON) && !defined(WATER) && !defined(ENVMAPRENDERING) && !defined(TRANSPARENT)\n"
    def patch(text):
        return replace(replace(text, merge, "", where), light, guard + "	[branch] if (camera.texture_ssr_index >= 0) ara_traced = bindless_textures_half4[descriptor_index(camera.texture_ssr_index)].SampleLevel(sampler_linear_clamp, " + uv + """, 0);
#ifdef CLEARCOAT
	ara_traced.a *= AraMirrors(surface.clearcoat.roughness);
#else
	ara_traced.a *= AraMirrors(surface.roughness);
#endif // CLEARCOAT
#endif
""" + light, where)
    return patch


def focus(text):
    # What is in focus and what is not was decided for whole pixels of the depth, which is coarser than the picture and moves by a part of a pixel in
    # every frame. Outlines in front of a blurred background were jagged. Ask around the pixel instead, where it stands without that movement.
    # What is only a little out of focus came from the picture of half the size, all in steps. Blur that at full size.
    where = "depthoffield_upsampleCS"
    text = replace(text, "[numthreads(", """// How much comes from the picture of half the size.
float AraHalf(float coc) { return smoothstep(0.9, 2.2, coc); }

[numthreads(""", where)
    text = replace(text, "	const float center_depth = texture_lineardepth.SampleLevel(sampler_point_clamp, uv, 0);\n", "", where)
    a, b = text.index("	const float coc = get_coc(center_depth);"), text.index("	float4 color = float4(lerp(")
    return text[:a]+"""	uint2 ara_size; texture_lineardepth.GetDimensions(ara_size.x, ara_size.y);
	const float2 ara_step = 0.75 * max(postprocess.resolution_rcp, rcp(float2(ara_size))), ara_at = uv + GetCamera().temporalaa_jitter * float2(0.5, -0.5);
	float combinedFactor = 0;
	for (int y = -1; y <= 1; ++y)
		for (int x = -1; x <= 1; ++x)
		{
			const float depth = texture_lineardepth.SampleLevel(sampler_point_clamp, ara_at + float2(x, y) * ara_step, 0);
			const float coc = AraHalf(get_coc(depth)), foreground = lerp(AraHalf(maxcoc), coc, saturate(1.0 - GetCamera().z_far * (depth - mindepth)));
			combinedFactor += lerp(coc, foreground, alpha) * (2 - abs(x)) * (2 - abs(y)) / 16.0;
		}
	const float ara_coc = get_coc(texture_lineardepth.SampleLevel(sampler_point_clamp, ara_at, 0));
	[branch]
	if (ara_coc > 0.1 && combinedFactor < 0.999)
	{
		float4 sum = float4(fullres.rgb, 1) * SampleAlpha(ara_coc);
		for (uint i = 0; i < ringSampleCount[2]; ++i)
		{
			const float2 way = disc[i].xy * 3 * ara_coc * GetCamera().aperture_shape * postprocess.resolution_rcp;
			const float there = get_coc(texture_lineardepth.SampleLevel(sampler_point_clamp, ara_at + way, 0));
			sum += float4(input.SampleLevel(sampler_linear_clamp, uv + way, 0).rgb, 1) * SampleAlpha(there) * saturate(1.5 * there - length(disc[i].xy) * 3 * ara_coc + 1);
		}
		fullres.rgb = sum.rgb / sum.a;
	}

"""+text[b:]


def open_sky(text):
    """Caves see little of the sky, see araOpen.hlsli."""
    text = replace(text, "inline half3 GetAmbient(in float3 N)\n", '#include "araOpen.hlsli"\ninline half3 GetAmbient(in float3 N)\n', "lightingHF")
    # Nor does the sun get in where nothing of the sky can be seen. Its shadow map does not reach the mountain far away that a low sun would have to shine through.
    text = replace(text, "	half3 L = light.GetDirection();\n	SurfaceToLight surface_to_light;\n	surface_to_light.create(surface, L);\n\n	if (!any(surface_to_light.NdotL_sss))\n		return; // facing away from light\n",
        "	const half ara_sun = saturate(ara_open * 40);\n	if (ara_sun <= 0)\n		return;\n	half3 L = light.GetDirection();\n	SurfaceToLight surface_to_light;\n	surface_to_light.create(surface, L);\n\n	if (!any(surface_to_light.NdotL_sss))\n		return; // facing away from light\n", "lightingHF")
    text = replace(text, "surface.P, L, texture_transmittancelut);\n	}\n\n	lighting.direct.diffuse = mad(light_color, ", "surface.P, L, texture_transmittancelut);\n	}\n	light_color *= ara_sun;\n#ifdef ARA_GATHERED\n	ara_sunny += light_color * surface_to_light.NdotL;\n#endif\n\n	lighting.direct.diffuse = mad(light_color, ", "lightingHF")
    text = replace(text, "#endif // NO_FLAT_AMBIENT\n\n	return ambient;\n", "#endif // NO_FLAT_AMBIENT\n\n	return ambient * ara_open;\n", "lightingHF")
    a, b = text.index("inline half3 EnvironmentReflection_Global("), text.index("half4 EnvironmentReflection_Local(")
    own = text[a:b]
    # The sky takes no notice of what stands around a place. Rays do, see araRoom.hlsli.
    for way, rough, covered in (("surface.R", "surface.roughness", "ARA_COVERED"), ("surface.clearcoat.R", "surface.clearcoat.roughness", "true")):
        look = f"cubemap.SampleLevel(sampler_linear_clamp, {way}, MIP).rgb"
        own = replace(own, f"({look})", f"(AraAround(surface.P, surface.pixel, {way}, {rough}, {look} * (ara_open * ara_sees), {covered}))", "lightingHF")
    own = replace(own, "MIP).rgb * surface.sheen", "MIP).rgb * (ara_open * ara_sees) * surface.sheen", "lightingHF")
    return text[:a]+own+text[b:]


def room(text):
    """The reflections' rays, sent from the camera in every direction to fill the cube map of araRoom.hlsli. One texel of every 4x2 has its turn at a time."""
    where = "araRoomCS"
    text = replace(text, """RWTexture2D<float4> output_rayIndirectSpecular : register(u0);
RWTexture2D<float4> output_rayDirectionPDF : register(u1);
RWTexture2D<float4> output_rayLengths : register(u2);
""", "RWTexture2DArray<float4> output : register(u0);\n", where)
    a, b = text.index("[numthreads(8, 4, 1)]"), text.index("	RayPayload payload;\n")
    text = text[:a]+"""[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
	const uint part = uint(postprocess.params0.w);
	const uint2 DTid = id.xy * uint2(4, 2) + uint2(part & 3, part >> 2);

	RayDesc ray;
	ray.TMin = 0.05;
	ray.TMax = 5000;
	ray.Origin = postprocess.params0.xyz;
	ray.Direction = normalize(uv_to_cubemap((DTid + 0.5) * postprocess.resolution_rcp, id.z));
	const bool ara_fast = false;

"""+text[b:]
    a, b = text.index("	const float minraycone = 0.05;\n"), text.index("	float4 additive_dist = ")
    text = text[:a]+"	RayCone raycone = RayCone::from_spread_angle(2 * postprocess.resolution_rcp.y);\n\n"+text[b:]
    a, b = text.index("	output_rayIndirectSpecular[ara_field] = "), text.rindex("}")
    # The glint on a ball belongs to whoever looks from here. In the cube map it would be a flash that every reflection nearby takes over, so it is spread out
    text = replace(text, "			Lighting lighting;\n			lighting.create(0, 0, surface.gi, 0);\n", "			Lighting lighting;\n			lighting.create(0, 0, surface.gi, 0);\n			const half ara_rough = surface.roughness; surface.roughness = max(ara_rough, 0.45);\n#ifdef CLEARCOAT\n			surface.clearcoat.roughness = max(surface.clearcoat.roughness, 0.45);\n#endif\n", where)
    text = replace(text, "			half3 ara_bounce = 0;\n", "			surface.roughness = ara_rough;\n			half3 ara_bounce = 0;\n", where)
    a, b = text.index("	output_rayIndirectSpecular[ara_field] = "), text.rindex("}")
    return text[:a]+"	output[uint3(DTid, id.z)] = float4(min(payload.data.xyz, 60000), payload.data.w < ray.TMax ? 1 / max(0.05, payload.data.w) : 0);\n"+text[b:]


def open_place(where, line, place="surface.P, surface.N"):
    return lambda text: replace(text, line, f"	ara_open = AraOpen({place}, true);\n"+line, where)


def open_probes(text):
    """Probes in the rock over a cave would hand the light of the sky down from one to the next."""
    text = replace(text, "			radiance += envColor;\n", "			radiance += envColor * smoothstep(0, 0.05, AraOpen(ray.Origin, 0));\n", "ddgi")
    # What ddgi_sample_irradiance gives is already divided by PI. Once more, and every bounce after the first would lose two thirds of its light.
    text = replace(text, "				energy_conservation /= PI; // one more divide by PI is inside the ddgi_sample_irradiance, with that we will have 2 PI divides, which is needed for hemishpere sampling\n", "", "ddgi")
    text = replace(text, "				float energy_conservation = 0.95;\n", "				float energy_conservation = 1; ara_seen = surface.V;\n", "ddgi")
    # What a surface mirrors goes on as well, without its colour: a twentieth of the light for stone or paint, most of it for metal, and more the flatter it is seen. In a room
    # that adds up to a fifth. Sunlight goes on where it glances off: the far wall gets it from a polished floor, and it is as blue as the sky it came from.
    # A leaf passes on what falls on its back. Without that a crown of leaves in the shade is a black hole.
    text = replace(text, "NdotL = saturate(dot(L, surface.N));", "NdotL = saturate((dot(L, surface.N) + max3(surface.sss.rgb)) * min3(surface.sss_inv.rgb));", "ddgi", 4)
    text = replace(text, "normalize(L + max3(surface.sss))", "normalize(L)", "ddgi")
    # A lamp's pattern and shadow as in the picture itself: a headlight threw the light of a bare bulb back from the road, and the glass around a lamp hid it, although that casts no shadow
    for lamp in ("pointlight(dist2, range, light.GetRange2Rcp())", "spotlight(dist2, range, light.GetRange2Rcp(), spot_factor, light.GetAngleScale(), light.GetAngleOffset())"):
        text = replace(text, f"lightColor * attenuation_{lamp};", f"lightColor * attenuation_{lamp} * ara_pattern(light, surface.P, 0);", "ddgi")
    text = replace(text, "						push.instanceInclusionMask,		// uint InstanceInclusionMask\n						newRay", "						1,		// raytracing_inclusion_mask_shadow\n						newRay", "ddgi")
    text = replace(text, "#if 1\n			// Light sampling:\n", """			const float3 ara_mirrors = max(0, EnvBRDFApprox(surface.f0, surface.roughness, surface.NdotV)), ara_own = surface.albedo * (1 - ara_mirrors);
			float3 ara_straight = 0, ara_glint = 0;
#if 1
			// Light sampling:
""", "ddgi")
    text = replace(text, "						hit_result += light_share * max(0, shadow * lighting.direct.diffuse * NdotL / PI);\n", """						ara_straight = light_share * max(0, shadow * lighting.direct.diffuse * NdotL / PI);
						const float a = sqr(max(surface.roughness, 0.35)), aa = a * a; const float3 to = normalize(L), H = normalize(to + surface.V); // a sharper one would only flash
						const float NH = saturate(dot(surface.N, H)), D = aa / sqr(NH * NH * (aa - 1) + 1), seen = 0.5 / max(0.001, NdotL * sqrt(sqr(surface.NdotV) * (1 - aa) + aa) + surface.NdotV * sqrt(NdotL * NdotL * (1 - aa) + aa));
						ara_glint = ara_straight * (surface.f0 + (max(1 - surface.roughness, surface.f0) - surface.f0) * pow5(1 - saturate(dot(to, H)))) * min(D * seen, 20);
						if (light.GetType() != ENTITY_TYPE_DIRECTIONALLIGHT) ara_glint *= saturate(max3(surface.f0) * 4 - 0.4); // of a lamp only metal throws back enough to be worth its flashes
""", "ddgi")
    text = replace(text, "			hit_result *= surface.albedo;\n", "			hit_result = ara_straight * min(ara_own, 0.9) + ara_glint + hit_result * min(ara_own + ara_mirrors, 0.9); // or the light in a closed white room would never end\n", "ddgi")
    text = replace(text, "				ddgi *= energy_conservation;\n", """				ddgi *= energy_conservation; { const half open = AraOpen(surface.P, surface.facenormal); ddgi *= surface.IsBackface() ? open : lerp(0.4, 1, open); }
				// The probes stand in the open, up to a metre and more from here, and know nothing of a corner or the shade under a chair: rooms got a third too much light.
				// A short ray asks for them. What it meets hides that much of the room, and gives back a part of what it hides.
				[branch] if (ara_from_probes)
				{
					RayDesc close;
					close.Origin = surface.P + surface.facenormal * 0.002; close.TMin = 0.001; close.TMax = 2 * ddgi_cellsize().y;
					close.Direction = normalize(mul(hemispherepoint_cos(rng.next_float(), rng.next_float()), get_tangentspace(surface.facenormal)));
#ifdef RTAPI
					q.TraceRayInline(scene_acceleration_structure, RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES | RAY_FLAG_FORCE_OPAQUE, push.instanceInclusionMask, close);
					while (q.Proceed());
					if (q.CommittedStatus() == COMMITTED_TRIANGLE_HIT) ddgi *= lerp(0.3, 1, q.CommittedRayT() / close.TMax);
#else
					if (TraceRay_Any(close, push.instanceInclusionMask, rng)) ddgi *= 0.65;
#endif // RTAPI
				}
""", "ddgi")
    return replace(text, "				float3 ddgi = ddgi_sample_irradiance(", "				const bool ara_from_probes = !surface.IsBackface();\n				float3 ddgi = ddgi_sample_irradiance(", "ddgi")


def gather_rays(text):
    """Rays for the bounced light of each pixel, see araGather.hlsli. What they meet is lit by the very lines that light it for the probes, so both agree."""
    a, b = text.index("PUSHCONSTANT(push, DDGIPushConstants);"), text.index("	{\n		RayDesc ray;\n		ray.Origin = probePos;")
    text = text[:a]+"""#include "araGatherWay.hlsli"
#include "araLens.hlsli"
static struct { uint frameIndex, instanceInclusionMask; } push;
Texture2D<float4> before : register(t0);
Texture2D<float4> before_way : register(t1);
Texture2D<uint2> faces : register(t2);
Texture2D<uint2> before_faces : register(t3);
RWTexture2D<float4> output : register(u0); // the light and how far it came, less than 0 from the sky
RWTexture2D<float4> output_sent : register(u1); // the way of the ray, and what it counts
#ifdef RTAPI
#define ARA_LEAFY 1.7 // a leaf passes on what falls on its back as well
#else
#define ARA_LEAFY 0.4 // crowns are not in the tree of triangles, see AraCrown
#endif
// Two steps. The first sends the rays and is done where they meet the sky or a place that the last picture shows. The second works out the light at all other places (ARA_HITS), which are
// written down one after the other: in one step every pixel would wait for the few that need the large part of this shader.
struct AraMet { uint cell, instance, primitive, part; float2 bary; float far, spare; }; // part: with 1 << 31 for its back and 1 << 30 for leaves that send the light through
#ifdef ARA_HITS
StructuredBuffer<AraMet> met : register(t4);
ByteAddressBuffer many : register(t5); // the groups that the second step needs, and at 12 how many places there are
#else
RWStructuredBuffer<AraMet> met : register(u2);
RWByteAddressBuffer many : register(u3);
// What went out of every second pixel of the last picture, see araShadeCS: the light that goes any way, and what the surface throws back of the sun, with its roughness
Texture2D<float3> left : register(t4);
Texture2D<float4> left_sun : register(t5);

bool AraLeft(float3 P, float3 way, inout float3 light)
{
	const float4 clip = mul(GetCamera().previous_view_projection, float4(P, 1));
	const float2 uv = clipspace_to_uv(clip.xy / clip.w);
	if (clip.w <= 0 || any(uv <= 0.002) || any(uv >= 0.998) || postprocess.params0.w < 1) return false;
	const int2 at = uv * GetCamera().internal_resolution * 0.5;
	const uint2 face = before_faces[at];
	if (face.x == 0) return false;
	const float3 gap = AraSpotBefore(at * 2, asfloat(face.x)) + GetCamera().position - P, N = AraUnpackFace(face.y); const float slack = 0.01 + 0.004 * length(P - GetCamera().position);
	if (dot(N, way) > -0.05 || abs(dot(gap, N)) > slack || dot(gap, gap) > sqr(slack * 4)) return false;
	light = left[at];
	if (!any(light > 0)) return false; // nothing at all is also what is left of things that are drawn later
	const float4 sun = left_sun[at];
	[branch] if (any(sun.rgb > 0))
	{
		const float a = sqr(max(frac(sun.a), 0.35)), aa = a * a; const float3 to = GetSunDirection(), H = normalize(to - way); // as in the second step
		const float NV = max(0.001, -dot(N, way)), NL = max(0.001, dot(N, to)), NH = saturate(dot(N, H)), D = aa / sqr(NH * NH * (aa - 1) + 1);
		const float seen = 0.5 / (NL * sqrt(NV * NV * (1 - aa) + aa) + NV * sqrt(NL * NL * (1 - aa) + aa)), most = max(1, (1 - frac(sun.a)) * 128 / max(1, floor(sun.a))); // how much brighter it is at a slant
		light += sun.rgb * (lerp(1, most, pow5(1 - saturate(dot(to, H)))) * min(D * seen, 20));
	}
	return true;
}
#endif

// The bounced light at a place that a ray met, if the last picture shows it: that one knows every corner, and the probes only the room
bool AraShown(float3 P, float3 N, float slack, inout float3 light)
{
	const float4 clip = mul(GetCamera().previous_view_projection, float4(P, 1));
	const float2 uv = clipspace_to_uv(clip.xy / clip.w);
	if (clip.w <= 0 || any(uv <= 0.002) || any(uv >= 0.998) || postprocess.params0.w < 1) return false;
	const int2 at = uv * GetCamera().internal_resolution * 0.5;
	const uint2 face = before_faces[at]; const float4 known = before[at];
	const float3 gap = AraSpotBefore(at * 2, asfloat(face.x)) + GetCamera().position - P;
	if (face.x == 0 || known.a <= 0 || AraMany(known.a) < 3 || !AraFacing(known.a, N) || abs(dot(gap, N)) > slack || dot(gap, gap) > sqr(slack * 4)) return false;
	light = known.rgb;
	return true;
}

#ifdef ARA_HITS
[numthreads(32, 1, 1)]
void main(uint3 thread : SV_DispatchThreadID)
{
	if (thread.x >= many.Load(12)) return;
	const AraMet place = met[thread.x]; const uint2 DTid = uint2(place.cell & 0xFFFF, place.cell >> 16);
	push.frameIndex = 1; push.instanceInclusionMask = asuint(postprocess.params1.x);
	const uint number = uint(postprocess.params0.w); const int every = int(postprocess.params0.x);
	const int2 cell = DTid * every + AraTurn(number, every); const uint2 seen = faces[cell];
	const float3 from = AraSpot(cell * 2, asfloat(seen.x)) + GetCamera().position + AraUnpackFace(seen.y) * 0.001;
	RNG rng;
	rng.init(DTid + uint2(0, 4096), number);
	const float ara_share = place.part & 1u << 30 ? ARA_LEAFY : 1;
	float3 radiance = 0;
	{
#ifdef RTAPI
		wiRayQuery q;
#endif
		RayDesc ray;
		{
@@HITS@@
#else
[numthreads(8, 4, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	push.frameIndex = 1; push.instanceInclusionMask = asuint(postprocess.params1.x);
	const uint number = uint(postprocess.params0.w); const int every = int(postprocess.params0.x);
	const int2 cell = DTid.xy * every + AraTurn(number, every); const uint2 pixel = cell * 2, seen = faces[cell];
	output_sent[DTid.xy] = 0;
	if (seen.x == 0) { output[DTid.xy] = 0; return; }
	const float3 face = AraUnpackFace(seen.y), from = AraSpot(pixel, asfloat(seen.x)), place = from + GetCamera().position;
	RNG rng;
	rng.init(DTid.xy, number);
	float counts;
	const float3 probePos = place + face * (0.001 + 0.0002 * length(from)), raydir = AraWay(DTid.xy, face, number > 0 ? float4(before[cell].rgb, AraMany(before[cell].a)) : 0, before_way[cell].xyz, counts);
	output_sent[DTid.xy] = float4(raydir, counts);
	if (counts <= 0) { output[DTid.xy] = 0; return; } // into the ground
	PrimitiveID ara_own; ara_own.init(); ara_own.unpack(texture_primitiveID[pixel]);
	const bool ara_leaves = AraCrown(load_material(ara_own.materialIndex)); const float ara_share = ara_leaves ? ARA_LEAFY : 1;
	float3 radiance = 0;

"""+text[b:]
    text = replace(text, "			//RAY_FLAG_CULL_BACK_FACING_TRIANGLES |\n", "			RAY_FLAG_CULL_BACK_FACING_TRIANGLES | // see occlusion_rays\n", "gather")
    text = replace(text, "				const bool ara_from_probes = !surface.IsBackface();\n				float3 ddgi = ddgi_sample_irradiance(surface.P, surface.facenormal, surface.dominant_lightdir, surface.dominant_lightcolor);\n", "				float3 ddgi = 0;\n				const bool ara_from_probes = !surface.IsBackface() && !AraShown(surface.P, surface.facenormal, 0.01 + 0.004 * length(surface.P - GetCamera().position), ddgi);\n				[branch] if (surface.IsBackface() || ara_from_probes) ddgi = ddgi_sample_irradiance(surface.P, surface.facenormal, surface.dominant_lightdir, surface.dominant_lightcolor);\n", "gather")
    text = past_own_back(text, "		q.TraceRayInline(\n			scene_acceleration_structure,	// RaytracingAccelerationStructure AccelerationStructure\n			RAY_FLAG_CULL_BACK_FACING_TRIANGLES", "		if (q.CommittedStatus() != COMMITTED_TRIANGLE_HIT)\n#else\n", "gather")
    text = replace(text, "rayBuffer[probeIndex * DDGI_MAX_RAYCOUNT + rayIndex].store(rayData);", "output[DTid.xy] = float4(rayData.radiance * ara_share, rayData.depth);\n			return;", "gather", 2)
    # The two steps: what comes after a hit goes to the second, and the first writes down where it was
    at = text.index("			Surface surface;\n			surface.init();\n\n			float hit_depth = 0;\n")
    first, second = text[:at], text[at:]
    a, b = second.index("#ifdef RTAPI\n"), second.index("#endif // RTAPI\n") + len("#endif // RTAPI\n")
    second = second[:a]+"""			PrimitiveID prim;
			prim.init();
			prim.primitiveIndex = place.primitive;
			prim.instanceIndex = place.instance;
			prim.subsetIndex = place.part & 0xFFFFFF;
			surface.SetBackface(place.part >> 31);
			if (!surface.load(prim, place.bary))
				return;
			ray.Origin = surface.P;
			ray.Direction = normalize(surface.P - from);
			hit_depth = place.far;
"""+second[b:]
    first = first.replace("@@HITS@@\n", second)
    return first+"""#ifdef RTAPI
			AraMet here = { 0, q.CommittedInstanceID(), q.CommittedPrimitiveIndex(), AraRayPart(q.CommittedInstanceID(), q.CommittedGeometryIndex()), q.CommittedTriangleBarycentrics(), q.CommittedRayT(), 0 };
			const bool back = !q.CommittedTriangleFrontFace();
#else
			AraMet here = { 0, hit.primitiveID.instanceIndex, hit.primitiveID.primitiveIndex, hit.primitiveID.subsetIndex, hit.bary, hit.distance, 0 };
			const bool back = hit.is_backface;
#endif
			float3 known = 0;
			const bool shown = AraLeft(ray.Origin + ray.Direction * here.far, ray.Direction, known);
			output[DTid.xy] = float4(known * ara_share, here.far);
			[branch] if (!shown)
			{
				here.cell = DTid.x | DTid.y << 16; here.part |= (back ? 1u << 31 : 0) | (ara_leaves ? 1u << 30 : 0);
				uint most, wide; met.GetDimensions(most, wide);
				const uint all = WaveActiveCountBits(true), own = WavePrefixCountBits(true); uint begin = 0, old;
				if (WaveIsFirstLane()) { many.InterlockedAdd(12, all, begin); many.InterlockedMax(0, (min(begin + all, most) + 31) / 32, old); }
				const uint at = WaveReadLaneFirst(begin) + own;
				if (at < most) met[at] = here;
			}
		}
	}
}
#endif
"""


def noise_in_time(text):
    """Upstream adds the same number to all four channels of the noise from one picture to the next. Two of them together, which make the way of a ray, then walk along a
    slanted line and never see the rest of the square: a mean over many pictures stayed spotted for good. With steps of their own they fill it evenly (R2 sequence)."""
    text = replace(text, "	return frac(texture_bluenoise[pixel % 128].rgba + GetFrame().blue_noise_phase);\n", "	return frac(texture_bluenoise[(pixel + uint(GetFrame().blue_noise_phase) * uint2(37, 71)) % 128].rgba + float(GetFrame().frame_count & 1023) * float4(0.7548776662, 0.5698402910, 0.6180339887, 0.4142135624));\n", "globals")
    text = replace(text, "		uint s1 = frameIndex;\n", "		uint s1 = frameIndex + (uint(GetFrame().blue_noise_phase) << 20); // see ara_seed\n", "globals")
    return replace(text, "	return frac(texture_bluenoise[pixel % 128].rgba + GetFrame().blue_noise_phase + depth);\n", "	return frac(blue_noise(pixel) + depth);\n", "globals")


def mirror_rays(text):
    """One ray for every four pixels, each of the four in turn. Upstream took the place from one pixel and its slant from another two further on, so balls had pale rims."""
    where = "rtreflectionCS"
    a, b = text.index("	const float2 uv = ((float2)DTid.xy + 0.5) * postprocess.resolution_rcp;\n"), text.index("	const half3 normal_roughness = texture_normal_roughness[jitterPixel].rgb;\n")
    text = text[:a]+"""	const float depth = texture_depth[jitterPixel];

"""+text[b:]
    text = replace(text, "	const float3 P = reconstruct_position(jitterUV, depth);\n	const float3 V = normalize(GetCamera().frustum_corners.screen_to_nearplane(uv) - P); // ortho support\n", "	const float3 P = AraPlace(jitterPixel, depth), V = normalize(GetCamera().position - P);\n", where)
    text = replace(text, "sqr(max(minraycone, roughness)), lineardepth * GetCamera().z_far);", "sqr(max(minraycone, roughness)), length(GetCamera().position - P));", where)
    # What a ray meets may be in the last picture: then the light there is known for that very place, see araGather.hlsli. The probes only know the room.
    text = replace(text, "				ara_bounce = ddgi_sample_irradiance(surface.P, surface.N, surface.dominant_lightdir, surface.dominant_lightcolor);\n", """				[branch] if (!AraShown(surface.P, surface.facenormal, 0.01 + 0.004 * length(surface.P - GetCamera().position), ara_bounce))
				{
					ara_bounce = ddgi_sample_irradiance(surface.P, surface.N, surface.dominant_lightdir, surface.dominant_lightcolor);
					if (GetCamera().texture_rtdiffuse_index >= 0) ara_bounce *= 0.75; // about what the short ray of open_probes takes away
				}
""", where)
    text = mirrored_mirrors(text)
    # Reflections.RayTracedFast comes with a cutoff less than 0. The ray finds the right place, and the last picture mostly has the light there. A look into the picture alone also finds
    # places, but takes what is behind a ball for what the ball hides: it stood on a shiny table without its own reflection.
    # A dull surface gathers dozens of pictures anyway, so there every other ray does, like the black fields of a chessboard. Those run side by side in the left half and the rest in the
    # right one: threads that wait for others in the same group would save nothing.
    # A mirror that moves by itself, like a rolling ball, and one that the last picture did not show have no pictures before to take the other three pixels from: their windows
    # had saw teeth. All four send a ray there. The three more lie beside, below and across from the first one's field, in the other quarters of a texture twice as large.
    text = replace(text, "void main(uint2 DTid : SV_DispatchThreadID)\n{\n", """void main(uint2 ara_thread : SV_DispatchThreadID)
{
	const bool ara_fast = rtreflection_roughness_cutoff < 0; const uint ara_half = (uint(postprocess.resolution.x) + 1) / 2, ara_round = uint(rtreflection_frame), ara_every = uint(rtreflection_downscalefactor);
	const bool ara_more = postprocess.params1.y > 0, ara_rest = ara_fast && !ara_more && ara_thread.x >= ara_half; // in a pass of their own, as a loop around it all took longer than the rays
	const uint ara_which = ara_more ? ara_thread.x / uint(postprocess.resolution.x) + 1 : 0; const uint2 ara_apart = uint2(ara_which & 1, ara_which >> 1), ara_turn = AraTurn(ara_round, ara_every);
	const uint2 ara_cell = ara_more ? uint2(ara_thread.x % uint(postprocess.resolution.x), ara_thread.y) : ara_fast ? uint2((ara_rest ? ara_thread.x - ara_half : ara_thread.x) * 2 + ((ara_thread.y + ara_round + (ara_round >> 2) + ara_rest) & 1), ara_thread.y) : ara_thread;
	const bool ara_alone = ara_every == 2 && AraAlone(ara_cell * ara_every + ara_turn);
	if (ara_more && !ara_alone) return;
	const uint2 jitterPixel = ara_cell * ara_every + (ara_turn ^ ara_apart), ara_field = ara_cell + ara_apart * uint2(postprocess.resolution.xy), DTid = ara_alone ? jitterPixel : ara_cell;
	const float ara_sure = ara_alone && !ara_more ? 2 : 1;
""", where)
    text = replace(text, "	if (!NeedReflection(roughness, depth, rtreflection_roughness_cutoff))\n", "	if (!NeedReflection(roughness, depth, abs(rtreflection_roughness_cutoff)) || (ara_rest && roughness > 0.2))\n", where)
    text = replace(text, "		output_rayIndirectSpecular[DTid.xy] = 0;\n		output_rayDirectionPDF[DTid.xy] = 0;\n		output_rayLengths[DTid.xy] = FLT_MAX;\n", "		output_rayIndirectSpecular[ara_field] = float4(0, 0, 0, ara_sure > 1 ? 2 : 0);\n		output_rayDirectionPDF[ara_field] = 0;\n		output_rayLengths[ara_field] = FLT_MAX;\n", where)
    text = replace(text, "	output_rayIndirectSpecular[DTid.xy] = float4(payload.data.xyz, 1);\n	output_rayDirectionPDF[DTid.xy] = float4(R, PDF);\n", "	output_rayIndirectSpecular[ara_field] = float4(payload.data.xyz, ara_sure);\n	output_rayDirectionPDF[ara_field] = float4(R, PDF);\n", where)
    text = replace(text, "		// closest hit:\n		PrimitiveID prim;\n", """		// closest hit:
		const float3 ara_met = q.WorldRayOrigin() + q.WorldRayDirection() * q.CommittedRayT(); half3 ara_light = 0; ara_moved = AraMoved(q, ara_met);
		[branch] if (ara_fast && !AraMetal(q) && AraPictured(ara_met - ara_moved, ara_light)) payload.data.xyz += ara_light;
		else {
		PrimitiveID prim;
""", where)
    text = replace(text, "		if (!ara_again) payload.data.w = q.CommittedRayT();\n", "		}\n		if (!ara_again) payload.data.w = q.CommittedRayT();\n", where)
    text = replace(text, "RWTexture2D<float> output_rayLengths", "RWTexture2D<float4> output_rayLengths", where)
    text = replace(text, "	output_rayLengths[DTid.xy] = payload.data.w;\n", "	output_rayLengths[ara_field] = float4(payload.data.w, ara_moved);\n", where)
    return replace(text, "[numthreads(8, 4, 1)]\n", """#include "araGatherWay.hlsli"
// Whether a smooth surface has no use for the pictures before: it moves by itself, or they did not show it
bool AraAlone(uint2 pixel)
{
	const ShaderCamera camera = GetCamera(); const float depth = texture_depth[pixel];
	if (depth <= 0 || texture_normal_roughness[pixel].b > 0.2) return false;
	const float3 P = AraPlace(pixel, depth); const float2 size = camera.internal_resolution;
	const float4 clip = mul(camera.previous_view_projection, float4(P, 1)); const float2 still = clipspace_to_uv(clip.xy / clip.w) * size;
	if (clip.w <= 0 || any(still < 0) || any(still >= size) || distance(texture_velocity[pixel] * size + pixel + 0.5, still) > 1) return true;
	const float4 place = mul(camera.previous_inverse_view_projection, float4(uv_to_clipspace((floor(still) + 0.5) / size), texture_depth_history[uint2(still)], 1));
	return distance(place.xyz / place.w, P) > 0.03 * distance(P, camera.position) + 0.03;
}
// The bounced light at a place that a ray met, if the last picture shows it
bool AraShown(float3 P, float3 N, float slack, inout half3 light)
{
	const ShaderCamera camera = GetCamera();
	const float4 clip = mul(camera.previous_view_projection, float4(P, 1));
	const float2 uv = clipspace_to_uv(clip.xy / clip.w);
	if (camera.texture_rtdiffuse_index < 0 || rtreflection_frame < 2 || clip.w <= 0 || any(uv <= 0.002) || any(uv >= 0.998)) return false;
	const int2 at = uv * camera.internal_resolution;
	const float depth = texture_depth_history[at];
	const float4 place = mul(camera.previous_inverse_view_projection, float4(uv_to_clipspace((at + 0.5) * camera.internal_resolution_rcp), depth, 1));
	const float3 gap = place.xyz / place.w - P;
	if (depth <= 0 || abs(dot(gap, N)) > slack || dot(gap, gap) > sqr(slack * 4)) return false;
	light = bindless_textures_half4[descriptor_index(camera.texture_rtdiffuse_index)][at].rgb;
	return true;
}
[numthreads(8, 4, 1)]
""", where)


def mirrored_mirrors(text):
    """Metal seen in a mirror is itself one, and has no other colour than what it faces. With the mean light of the place instead, the underside of a gold ball shone where the ball
    stands on a table, so its reflection was a bright spot and the ball seemed to float. One more ray follows from there. All the lines below a second time would fill the registers of
    any card, so what this one meets is looked up in the last picture, or has the mean colour of its texture in the bounced light."""
    where = "rtreflectionCS"
    text = replace(text, "			lighting.indirect.specular += max(0, EnvironmentReflection_Global(surface));\n", """			[branch] if (surface.roughness < 0.6 && max3(surface.F) > 0.3 && !surface.IsBackface())
			{
				ray.Origin = surface.P + surface.facenormal * 0.002; ray.TMin = 0.001;
				ray.Direction = normalize(ReflectionDir_GGX(surface.V, surface.N, surface.roughness, blue_noise(DTid.xy).zw).xyz);
				payload.data.w = q.CommittedRayT(); ara_again = true;
				lighting.indirect.specular += surface.F * AraSecond(q, ray, asuint(postprocess.params1.x), 0.25 * sqr(surface.roughness));
			}
			else
				lighting.indirect.specular += max(0, EnvironmentReflection_Global(surface));
""", where)
    text = replace(text, "		payload.data.w = q.CommittedRayT();\n	}\n", "		if (!ara_again) payload.data.w = q.CommittedRayT();\n	}\n", where)
    text = replace(text, "	float4 additive_dist = float4(0, 0, 0, FLT_MAX);\n", "	float4 additive_dist = float4(0, 0, 0, FLT_MAX); bool ara_again = false; float3 ara_moved = 0;\n", where)
    return replace(text, "PUSHCONSTANT(postprocess, PostProcess);\n", """PUSHCONSTANT(postprocess, PostProcess);
// The light that came from a place in the last picture, if that shows it
bool AraPictured(float3 P, inout half3 light)
{
	const ShaderCamera camera = GetCamera();
	const float4 clip = mul(camera.previous_view_projection, float4(P, 1));
	const float2 uv = clipspace_to_uv(clip.xy / clip.w);
	if (camera.texture_refraction_index < 0 || clip.w <= 0 || any(uv <= 0.002) || any(uv >= 0.998)) return false;
	const float4 seen = mul(camera.previous_inverse_view_projection, float4(clip.xy / clip.w, texture_depth_history[uint2(uv * camera.internal_resolution)], 1));
	const float far = distance(P, camera.position);
	if (distance(seen.xyz / seen.w, P) > 0.005 + 0.005 * far) return false;
	light = bindless_textures_half4[descriptor_index(camera.texture_refraction_index)].SampleLevel(sampler_linear_clamp, uv, 0).rgb; // it has smaller versions only when glass asks for them
	return true;
}
ShaderMaterial AraMaterial(wiRayQuery q) { return load_material(load_geometry(load_instance(q.CommittedInstanceID()).geometryOffset + q.CommittedGeometryIndex()).materialIndex); }
// How far something at this place has moved since the last picture. Its reflection moves with it
float3 AraMoved(wiRayQuery q, float3 P)
{
	const ShaderMeshInstance thing = load_instance(q.CommittedInstanceID());
	return P - mul(mul(thing.transformPrev.GetMatrix(), inverse(thing.transform.GetMatrix())), float4(P, 1)).xyz;
}
// Metal looks different from every side, so what the picture shows of it does not count
bool AraMetal(wiRayQuery q)
{
	const ShaderMaterial material = AraMaterial(q); half metal = material.GetMetalness();
	[branch] if (metal > 0.2 && material.textures[SURFACEMAP].IsValid()) metal *= material.textures[SURFACEMAP].GetTexture().SampleLevel(sampler_linear_clamp, 0.5, 16).b;
	return metal > 0.2;
}
half3 AraSecond(inout wiRayQuery q, RayDesc ray, uint mask, float wide)
{
	q.TraceRayInline(scene_acceleration_structure, RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES | RAY_FLAG_FORCE_OPAQUE | RAY_FLAG_CULL_BACK_FACING_TRIANGLES, mask, ray);
	while (q.Proceed());
	if (q.CommittedStatus() != COMMITTED_TRIANGLE_HIT)
		return GetScene().globalprobe < 0 ? 0 : bindless_cubemaps_half4[descriptor_index(GetScene().globalprobe)].SampleLevel(sampler_linear_clamp, ray.Direction, 8 * wide).rgb;
	const float3 P = ray.Origin + ray.Direction * q.CommittedRayT();
	half3 light = 0;
	if (AraPictured(P, light)) return light;
	const ShaderMaterial material = AraMaterial(q);
	half3 colour = material.GetBaseColor().rgb;
	[branch] if (material.textures[BASECOLORMAP].IsValid()) colour *= material.textures[BASECOLORMAP].GetTexture().SampleLevel(sampler_linear_clamp, 0.5, 16).rgb;
	ara_seen = (half3)-ray.Direction; half3 ignored = 0, ignored_too = 0;
	return colour * (GetScene().ddgi.probe_buffer >= 0 ? ddgi_sample_irradiance(P, -ray.Direction, ignored, ignored_too) : GetAmbient(-ray.Direction)) + material.GetEmissive().rgb;
}
""", where)


def picture_rays(text):
    """The same for the rays that only look within the last picture: place, normal and turn as araMirror.hlsli takes them, and how far they truly came."""
    where = "ssr_raytraceCS"
    a, b = text.index("	// This is necessary for accurate upscaling."), text.index("	const half3 normal_roughness = texture_normal_roughness[jitterPixel].rgb;\n")
    text = text[:a]+"""	const uint2 jitterPixel = pixel * uint(ssr_downscalefactor) + AraTurn(uint(ssr_frame), int(ssr_downscalefactor));
	const float depth = texture_depth[jitterPixel];

"""+text[b:]
    text = replace(text, "	float3 P = reconstruct_position(jitterUV, depth);\n	float3 V = normalize(GetCamera().frustum_corners.screen_to_nearplane(uv) - P);\n", "	const float3 P = AraPlace(jitterPixel, depth), V = normalize(GetCamera().position - P);\n", where)
    # A ray that comes from behind meets the side of a wall that the picture does not show: from the garden, gold in a dark room shone with the sun on the wall outside
    text = replace(text, "	float confidence = validHit ? ValidateHit(hit, hitDepth, prevHitUV) : 0;\n", "	float confidence = validHit ? ValidateHit(hit, hitDepth, prevHitUV) * saturate(1.5 - 5 * dot(AraFace(hit.xy * GetCamera().internal_resolution), L)) : 0;\n", where)
    # What the picture does not show comes from the cube map around the camera. The surfaces would look it up themselves, but there nothing takes the grain out: dots beside every foot
    text = replace(text, "	output_rayIndirectSpecular[pixel] = indirectSpecular;\n", """	[branch] if (confidence < 0.99)
	{
		const half4 near = AraRoom(P, reflect(-V, N), roughness, jitterPixel, 0.004); // blurred as far as the surface is rough, so all rays agree
		const float rest = (1 - confidence) * max(0, near.a);
		indirectSpecular = float4((indirectSpecular.rgb * confidence + near.rgb * rest) / max(0.001, confidence + rest), confidence + rest);
	}
	output_rayIndirectSpecular[pixel] = indirectSpecular;
""", where)
    text = replace(text, "	else\n	{\n		output_rayLengths[pixel] = 0;\n", "	else\n	{\n		output_rayLengths[pixel] = float4(ara_room_far, 0, 0, 0);\n", where)
    text = replace(text, "		const float3 Phit = reconstruct_position(jitterUV, hit.z);\n", "", where)
    text = replace(text, "	float4 indirectSpecular;\n", """	// The last picture may have shown something else there: the glint on a ball that has rolled on since, not the floor behind it
	const float3 Phit = reconstruct_position(hit.xy, hitDepth);
	const float4 ara_then = mul(GetCamera().previous_inverse_view_projection, float4(uv_to_clipspace(prevHitUV), texture_depth_history.SampleLevel(sampler_point_clamp, prevHitUV, 0), 1)), ara_still = mul(GetCamera().previous_view_projection, float4(Phit, 1));
	float3 ara_moved = Phit - ara_then.xyz / ara_then.w; const float ara_far = distance(Phit, GetCamera().position);
	const float ara_own = distance(clipspace_to_uv(ara_still.xy / ara_still.w), prevHitUV) * ara_far * 2; // about how many metres it moved by itself
	if (!(length(ara_moved) < 0.02 + 0.02 * ara_far + 3 * ara_own)) { confidence = 0; ara_moved = 0; }

	float4 indirectSpecular;
""", where)
    # A ray that far behind a thing has passed it. What the thing shows the camera is not what the ray would have met
    text = replace(text, "	float confidence = 1.0 - smoothstep(0.0, traceThickness, distance);\n", "	float confidence = 1.0 - smoothstep(0.05 + 0.01 * surfaceViewPosition.z, 0.2 + 0.04 * surfaceViewPosition.z, distance);\n", where)
    text = replace(text, "RWTexture2D<float> output_rayLengths", "RWTexture2D<float4> output_rayLengths", where)
    text = replace(text, "		output_rayLengths[pixel] = distance(P, Phit);\n", "		output_rayLengths[pixel] = float4(distance(P, Phit), ara_moved);\n", where)
    return replace(text, "[numthreads(POSTPROCESS_BLOCKSIZE * POSTPROCESS_BLOCKSIZE, 1, 1)]\n", '#include "araGatherWay.hlsli"\n#include "araRoom.hlsli"\n[numthreads(POSTPROCESS_BLOCKSIZE * POSTPROCESS_BLOCKSIZE, 1, 1)]\n', where)


def shine(text):
    """How much of the light a surface mirrors, over the whole lobe. The renderer had the short formula from the page about phones, which gives a fifth too little from the front and
    half of it seen flat along, for every rough surface there is. This one is fitted to the integral itself (GGX, 60000 samples), within 2 of 100 on average."""
    a, b = text.index("// https://www.unrealengine.com/en-US/blog/physically-based-shading-on-mobile"), text.index("#include \"araSurface.hlsli\"")
    text = text[:a]+"""// Of white light from everywhere, how much a surface mirrors: x if it mirrored all of it, y the part that grows towards the edge
inline half2 AraShine(float r, float v)
{
	return (half2)saturate(float2(0.976 + v * (-0.026 + v * (0.392 + v * -0.413)) + r * (-0.024 + v * (-0.267 + v * 0.925) + r * (-0.257 + v * -1.273 + r * (0.244))),
		exp2(-0.002 + v * (-6.609 + v * (-7.876 + v * (-6.881 + v * 10.772))) + r * (-0.621 + v * (18.661 + v * (-0.122 + v * -14.494)) + r * (-17.554 + v * (-22.653 + v * 27.118) + r * (21.69 + v * -3.126 + r * (-7.654))))) - 0.001));
}
inline half3 EnvBRDFApprox(half3 f0, half roughness, half NdotV) { const half2 s = AraShine(roughness, NdotV); return f0 * (s.x - s.y) + s.y * saturate(50 * dot(f0, 0.33)); }

"""+text[b:]
    return replace(text, "		F = EnvBRDFApprox(f0, roughness, NdotV);\n		// Multi-scatter energy compensation: Fdez-Aguero 2019, Turquin 2019\n		multiscatter = 1.0 / EnvBRDFApprox(1, roughness, NdotV).x - 1;\n",
        "		const half2 ara_shine = AraShine(roughness, NdotV);\n		F = f0 * (ara_shine.x - ara_shine.y) + ara_shine.y * saturate(50 * dot(f0, 0.33));\n		// Multi-scatter energy compensation: Fdez-Aguero 2019, Turquin 2019\n		multiscatter = 1.0 / max(0.2, ara_shine.x) - 1;\n", "surfaceHF")


def open_bounce(text):
    ask = "ddgi_sample_irradiance(surface.P, surface.N, surface.dominant_lightdir, surface.dominant_lightcolor)"
    # The probes come before the reflections, which want to know how much of the sky they may show.
    text = replace(text, "#ifndef DISABLE_ENVMAPS\n	// Apply environment maps:\n", "	half3 ara_bounce = 0;\n#if defined(ARA_GATHERED)\n	const bool ara_gathered = true;\n#elif !defined(TRANSPARENT) && !defined(ARA_FAR_TREE)\n	const bool ara_gathered = camera.texture_rtdiffuse_index >= 0; // for each pixel, see araGather.hlsli\n#else\n	const bool ara_gathered = false;\n#endif\n#ifdef ARA_FAR_TREE\n	ara_bounce = ara_far.bounce.rgb; ara_beyond = ara_far.bounce.a; ara_sees = ara_far.sees;\n#else\n	[branch] if (ara_gathered)\n	{\n#ifdef ARA_WIDENS\n		ara_bounce = ara_onto; ara_dim = half4(ara_back, 1);\n#else\n		Texture2D<half4> gathered = bindless_textures_half4[descriptor_index(camera.texture_rtdiffuse_index)];\n		ara_bounce = gathered[surface.pixel].rgb;\n		ara_dim = half4(gathered[surface.pixel + uint2(camera.internal_resolution.x, 0)].rgb, 1);\n#endif\n		ara_sees = saturate(ara_dim.rgb / max(0.00001, GetAmbient(surface.R)));\n		ara_rough = saturate((surface.roughness - 0.3) * 5);\n	}\n	else if (GetScene().ddgi.probe_buffer >= 0)\n	{\n		ara_bounce = "+ask+";\n		ara_sees = ara_sees_sky(surface.R, GetAmbient(surface.R)); ara_dim = half4(min(ara_irradiance(surface.R), 60000), 1 - ara_beyond);\n	}\n#endif\n#ifndef DISABLE_ENVMAPS\n	// Apply environment maps:\n", "shadingHF")
    text = replace(text, "		half3 irradiance = "+ask+";\n", "		half3 irradiance = ara_bounce * lerp(0.6, 1, ara_open);\n", "shadingHF")
    # Where no sky is to be seen metal would have nothing to mirror. It shows the light that the walls throw back.
    text = replace(text, "		SurfaceToLight surface_to_light;\n		surface_to_light.create(surface, surface.dominant_lightdir);\n", "		lighting.indirect.specular += irradiance * GetGIBoost() * (1 - ara_open) * surface.F;\n		SurfaceToLight surface_to_light;\n		surface_to_light.create(surface, surface.dominant_lightdir);\n", "shadingHF")
    # One light that stands for all the bounced light gives rough things some shape. On a polished floor it left white spots that wandered.
    text = replace(text, "max(0, BRDF_GetSpecular(surface, surface_to_light) * (float3)surface.dominant_lightcolor)", "max(0, BRDF_GetSpecular(surface, surface_to_light) * (float3)surface.dominant_lightcolor) * saturate((surface.roughness - 0.3) * 5)", "shadingHF")
    text = replace(text, "	[branch]\n	if (GetScene().ddgi.probe_buffer >= 0)\n	{\n		// Note: even if GI", "	[branch]\n	if (!ara_gathered && GetScene().ddgi.probe_buffer >= 0)\n	{\n		// Note: even if GI", "shadingHF")
    # Beyond the probes there is the light of the sky. Where the map tells how much of it a place sees it gets at least that.
    # A flat picture of a tree brings its own. Rays from its pixels would run into the real tree that stands in the same place
    text = replace(text, "	if (!surface.IsGIApplied() && camera.texture_rtdiffuse_index >= 0)\n", "#ifdef ARA_FAR_TREE\n	if (false)\n#else\n	if (!surface.IsGIApplied() && (ara_gathered || camera.texture_rtdiffuse_index >= 0))\n#endif\n", "shadingHF")
    text = replace(text, "		lighting.indirect.diffuse = bindless_textures_half4[descriptor_index(camera.texture_rtdiffuse_index)][surface.pixel].rgb;\n", "#ifdef ARA_WIDENS\n		lighting.indirect.diffuse = ara_bounce;\n#else\n		lighting.indirect.diffuse = bindless_textures_half4[descriptor_index(camera.texture_rtdiffuse_index)][surface.pixel].rgb;\n#endif\n", "shadingHF")
    return replace(text, "			lighting.indirect.diffuse = irradiance;\n", "			irradiance += lighting.indirect.diffuse * ara_beyond;\n			lighting.indirect.diffuse = (ara_mapped ? max(irradiance, lighting.indirect.diffuse) : irradiance) * ara_crown;\n", "shadingHF")


def shown(name):
    """One property of the surfaces instead of the picture: colours, normals, roughness, metal. See ara_look in view.cpp and shown in renderer.py."""
    old, new = {
        "lightingHF": ("inline void ApplyLighting(in Surface surface, in Lighting lighting, inout half4 color)\n{\n", """#ifndef ENVMAPRENDERING
	const uint ara_look = GetFrame().options >> 24;
	[branch] if (ara_look && ara_look < 5)
	{
		const half4 colours = surface.baseColor;
		color.rgb = ara_look == 1 ? colours.rgb : ara_look == 2 ? (half3)(surface.N * 0.5 + 0.5) : ara_look == 3 ? (half3)surface.roughness : (half3)saturate(1 - dot(surface.albedo, 1) / max(0.001, dot(colours.rgb, 1)));
		return;
	}
	if (ara_look == 5) surface.albedo = 0.5;
#endif // ENVMAPRENDERING
"""),
        "fogHF": ("inline half GetFogAmount(float distance, float3 O, float3 V)\n{\n", "	if (GetFrame().options >> 24) return 0;\n"),
        "tonemap": ("	result = saturateMediump(result);\n", None),
    }[name]
    if new is None:
        text = lambda t: replace(replace(t, "	result.rgb *= exposure;\n", "	const half3 ara_raw = result.rgb;\n	result.rgb *= exposure;\n", name), old, "	{ const uint ara_look = GetFrame().options >> 24; if (ara_look && ara_look < 5) result.rgb = ara_look == 1 ? ApplySRGBCurve_Fast(saturate(ara_raw)) : saturate(ara_raw); }\n" + old, name)
        return text
    return lambda t: replace(t, old, old + new, name)


def open_fog(text):
    text = replace(text, '#include "araDeck.hlsli"\n', '#include "araDeck.hlsli"\n#include "araOpen.hlsli"\n', "fogHF")
    return replace(text, "	return half4(fogColor, GetFogAmount(distance, O, V));\n", """	half amount = GetFogAmount(distance, O, V);
	[branch] if (amount > 0.002) { const half open = AraOpenWay(O, V, distance); amount *= open; fogColor *= lerp(0.3, 1, open); }
	return half4(fogColor, amount);
""", "fogHF")


def depth_of_clusters(text):
    """Dense models come as clusters, see objectHF_mesh_shading.hlsli. In the depth pass the number of a triangle belongs to the triangle and not to its corners, and Vulkan wants the
    pixel shader to say so as well: PerPrimitiveEXT, which the compiler has no word for. Such inputs come after those of the corners. In the colour pass all of it comes from the corners."""
    a = "#ifndef OBJECTSHADER_COMPILE_MS // Per-primitive params are handled separately by mesh shader\n#if defined(OBJECTSHADER_USE_INSTANCEINDEX)"
    text = replace(text, a, "#if !defined(ARA_PER_PRIMITIVE) && (!defined(OBJECTSHADER_COMPILE_MS) || defined(OBJECTSHADER_LAYOUT_COMMON)) // Per-primitive params are handled separately by mesh shader\n#if defined(OBJECTSHADER_USE_INSTANCEINDEX)", "objectHF")
    text = replace(text, "#endif // OBJECTSHADER_USE_UVSETS\n\n#ifdef OBJECTSHADER_USE_TANGENT\n	float4 tan : TANGENT;", """#endif // OBJECTSHADER_USE_UVSETS

#ifdef ARA_PER_PRIMITIVE
	[[vk::ext_decorate(5271)]] uint poi : INSTANCEPOINTER;
	[[vk::ext_decorate(5271)]] uint primitiveID : PRIMITIVEID;
#endif

#ifdef OBJECTSHADER_USE_TANGENT
	float4 tan : TANGENT;""", "objectHF")
    text = replace(text, "#ifndef OBJECTSHADER_COMPILE_MS\n\n#if defined(OBJECTSHADER_USE_INSTANCEINDEX) || defined(OBJECTSHADER_USE_DITHERING) || defined(OBJECTSHADER_USE_CAMERAINDEX)\n	Out.poi = input.GetInstancePointer().data;\n#endif // OBJECTSHADER_USE_INSTANCEINDEX || OBJECTSHADER_USE_DITHERING || OBJECTSHADER_USE_CAMERAINDEX\n",
        "#if defined(OBJECTSHADER_COMPILE_MS) && defined(OBJECTSHADER_LAYOUT_COMMON)\n	Out.poi = input.GetInstancePointer().data;\n#endif\n#ifndef OBJECTSHADER_COMPILE_MS\n\n#if defined(OBJECTSHADER_USE_INSTANCEINDEX) || defined(OBJECTSHADER_USE_DITHERING) || defined(OBJECTSHADER_USE_CAMERAINDEX)\n	Out.poi = input.GetInstancePointer().data;\n#endif // OBJECTSHADER_USE_INSTANCEINDEX || OBJECTSHADER_USE_DITHERING || OBJECTSHADER_USE_CAMERAINDEX\n", "objectHF")
    return replace(text, "#ifdef EARLY_DEPTH_STENCIL\n[earlydepthstencil]", "#ifdef ARA_PER_PRIMITIVE\n[[vk::ext_extension(\"SPV_EXT_mesh_shader\")]] [[vk::ext_capability(5283)]]\n#endif\n#ifdef EARLY_DEPTH_STENCIL\n[earlydepthstencil]", "objectHF")


def groups_of_the_rest(text):
    """What is drawn as clusters has a list of its own, see seen_clusters. These are the groups of everything else, and they are always counted along the index buffer."""
    a, b = text.index("			if (mesh.vb_clu < 0"), text.index("			uint meshletIndex = globalMeshletOffset")
    return text[:a] + "			meshlet.primitiveOffset = j * MESHLET_TRIANGLE_COUNT;\n\n" + text[b:]


def seen_clusters(text):
    """A pixel knows its triangle by a group and a number in it. The groups from ARA_CLUSTERS on are the clusters the depth pass has drawn, in the list dense_models in renderer.py keeps for each picture."""
    return replace(text, "#define load_meshlet(meshletIndex) (bindless_structured_meshlet[descriptor_index(GetFrame().meshletbuffer)][meshletIndex])\n", """static const uint ARA_CLUSTERS = 1u << 24;
inline ShaderMeshlet load_meshlet(uint index)
{
	[branch]
	if (index >= ARA_CLUSTERS)
	{
		ShaderMeshlet drawn = bindless_buffers[descriptor_index(int(GetFrame().cluster_lod_threshold))].Load<ShaderMeshlet>((index - ARA_CLUSTERS) * 16); // the field has no other use here
		drawn.instanceIndex &= 0xFFFFFF;
		return drawn;
	}
	return bindless_structured_meshlet[descriptor_index(GetFrame().meshletbuffer)][index];
}
static const uint ARA_CLUSTER_ROOM = 1u << 17; // SeenClusters::room. Behind the list there is a bit for each: whether any pixel shows it
inline bool AraSeen(uint place)
{
	return bindless_buffers[descriptor_index(int(GetFrame().cluster_lod_threshold))].Load(ARA_CLUSTER_ROOM * 16 + (place >> 5) * 4) >> (place & 31) & 1;
}
""", "globals")


def mark_clusters(text):
    """While the depth of every pixel is read back from its triangle, note which clusters show, see AraSeen."""
    text = replace(text, "RWTexture2D<float> output_depth_mip4 : register(u7);\n", "RWTexture2D<float> output_depth_mip4 : register(u7);\nRWByteAddressBuffer ara_clusters : register(u8);\n", "visibility_resolveCS")
    return replace(text, "		prim.unpack(primitiveID);\n", """		prim.unpack(primitiveID);

		const uint ara_place = (primitiveID & 0x1FFFFFF) - 1 - ARA_CLUSTERS;
#ifdef PRIMITIVEID_UNIFORM
		if (ara_place < ARA_CLUSTER_ROOM && groupIndex == 0)
#else
		if (ara_place < ARA_CLUSTER_ROOM)
#endif
		{
			const uint at = ARA_CLUSTER_ROOM * 16 + (ara_place >> 5) * 4, bit = 1u << (ara_place & 31);
			if (!(ara_clusters.Load(at) & bit)) ara_clusters.InterlockedOr(at, bit);
		}
""", "visibility_resolveCS")


patches = {"raytracingHF.hlsli": ray_part, "objectHF.hlsli": lambda t: traced_first("objectHF", "	TiledLighting(surface, lighting, flat_tile_index, camera);\n", "ScreenCoord")(depth_of_clusters(object_shader(t))), "meshlet_prepareCS.hlsl": groups_of_the_rest, "visibility_resolveCS.hlsl": mark_clusters,
           "visibility_shadeCS.hlsl": traced_first("visibility_shadeCS", "	TiledLighting(surface, lighting, entity_flat_tile_index, camera);\n", "surface.screenUV"), "surfaceHF.hlsli": lambda t: matter_lean(shine(ray_surface(t))), "skyHF.hlsli": sky,
           "ShaderInterop_DDGI.h": probe_shells, "ddgi_rayallocationCS.hlsl": probe_pace, "ddgi_raytraceCS.hlsl": lambda t: "#define ARA_ONLY_LIGHT\n"+open_probes(probe_rays(t)), "ddgi_updateCS.hlsl": probes_settle, "rtaoCS.hlsl": occlusion_rays,
           "emittedparticle_emitCS.hlsl": emit, "emittedparticle_simulateCS.hlsl": simulate, "emittedparticleHF.hlsli": haze_input, "emittedparticleVS_shadow.hlsl": ball_shadow, "emittedparticlePS_shadow.hlsl": ball_depth,
           "emittedparticleVS.hlsl": lambda text: haze_corner(sheet_frame(text)), "emittedparticleMS.hlsl": lambda text: haze_corner(sheet_frame(text, "particle.life"), True),
           "emittedparticlePS_soft.hlsl": volume_sprites, "brdf.hlsli": volume_light, "screenspaceshadowCS.hlsl": shadow_backs, "rtshadow_upsampleCS.hlsl": contact_shadows,
           "luminancePass2CS.hlsl": adaptation, "bloomseparateCS.hlsl": bloom, "depthoffield_upsampleCS.hlsl": focus, "lightShaftsCS.hlsl": shafts, "tonemapCS.hlsl": lambda t: shown("tonemap")(film(dithering(t))), "sharpenCS.hlsl": sharpen, "volumetricCloud_reprojectCS.hlsl": clouds, "volumetricCloudsHF.hlsli": cloud_turns,
           "ssr_resolveCS.hlsl": lambda t: '#define ARA_MIX\n#include "araMirror.hlsli"\n', "ssr_temporalCS.hlsl": lambda t: '#define ARA_BLUR\n#include "araMirror.hlsli"\n',
           "fogHF.hlsli": lambda t: shown("fogHF")(open_fog(fog(t))), "lightingHF.hlsli": lambda t: shown("lightingHF")(soft_lamps(open_sky(lamp_size(mirrored_once(panel_power(far_lights(glow_in_gas(sky_light(panel_shadow(sun_shadow(t))))))))))), "ShaderInterop_Renderer.h": light_range, "shadowHF.hlsli": shadow_colours, "shadingHF.hlsli": lambda t: shared_lamps(open_bounce(figure_shade(t))), "globals.hlsli": lambda t: noise_in_time(seen_clusters(mirrored(t))), "volumetricLight_PointPS.hlsl": long_distances, "volumetricLight_SpotPS.hlsl": long_distances, "volumetriclight_rectanglePS.hlsl": long_distances, "skyAtmosphere.hlsli": sun_colour, "volumetricLight_DirectionalPS.hlsl": sun_haze, "skyPS_dynamic.hlsl": sky_detail, "envMap_skyPS_dynamic.hlsl": sky_detail, "rtreflectionCS.hlsl": lambda t: mirror_rays(probe_edge(sky_detail(emission_once(t)))), "ssr_raytraceCS.hlsl": picture_rays}
for name in ("envMapPS", "visibility_surfaceCS", "visibility_velocityCS", "ddgi_raytraceCS", "ddgi_raytraceCS_rtapi", "surfel_raytraceCS", "surfel_raytraceCS_rtapi", "rtreflectionCS", "raytraceCS", "raytraceCS_rtapi",
             "renderlightmapPS", "renderlightmapPS_rtapi"):
    patches[name+".hlsl"] = (lambda first: lambda text: every_surface(first(text) if first else text))(patches.get(name+".hlsl"))



def software_tree(text):
    """See software_rays in renderer.py. Parts are counted from the first of the mesh, as the versions that an object shows change while the tree stays."""
    text = replace(text, "load_geometry(inst.geometryOffset + prim.subsetIndex)", "load_geometry(inst.baseGeometryOffset + prim.subsetIndex)", "bvh_primitivesCS")
    text = replace(text, "	if (material.IsTransparent() || material.GetAlphaTest() > 0)\n	{\n		bvhprim.flags |= BVH_PRIMITIVE_FLAG_TRANSPARENT;\n	}\n", "", "bvh_primitivesCS")
    text = replace(text, "	primitiveBuffer.Store<BVHPrimitive>(primitiveID * sizeof(BVHPrimitive), bvhprim);\n	primitiveIDBuffer[primitiveID] = primitiveID;", "	primitiveBuffer.Store<BVHPrimitive>((push.base + primitiveID) * sizeof(BVHPrimitive), bvhprim);\n	primitiveIDBuffer[primitiveID] = push.base + primitiveID;", "bvh_primitivesCS")
    # Large triangles among small ones would make every branch as large as they are, so each of four sizes has a branch of its own. The camera is in the middle, and the curve is finest
    # there: with cells of the same size everywhere, those that reach far enough were half a metre wide, and all the triangles in one came in any order
    return replace(text, "const uint mortoncode = morton3D((centerAABB - GetScene().aabb_min) * GetScene().aabb_extents_rcp);", """const float ara_size = max3(maxAABB - minAABB);
	const float3 ara_off = centerAABB - GetScene().ddgi.grid_min, ara_cell = saturate(0.5 + sign(ara_off) * log2(1 + abs(ara_off) * 0.5) * (0.5 / log2(65.0)));
	const uint mortoncode = morton3D(ara_cell) >> 2 | (ara_size > 6 ? 3u : ara_size > 1.5 ? 2u : ara_size > 0.4 ? 1u : 0u) << 28;""", "bvh_primitivesCS")


def nearest_first(text):
    """The way through that tree: of four boxes the nearest first, and none twice. The renderer looked into all of them in the order of the tree, two at a time. See araTreeCS.hlsl."""
    text = replace(text, "// Returns the closest hit primitive if any (useful for generic trace)", """// Where a ray enters the four boxes of a knot, nearest first, with the number of the box in the two lowest bits. ~0 for those that it misses or enters behind something nearer
inline uint4 AraEnter(AraKnot knot, float3 origin, float3 rcpDirection, float best)
{
	const float3 per = asfloat((uint3(knot.steps, knot.steps >> 8, knot.steps >> 16) & 255) << 23) * rcpDirection, first = (knot.origin - origin) * rcpDirection;
	const uint4 each = uint4(0, 8, 16, 24);
	const float4 ax = float4((knot.low.xxxx >> each) & 255) * per.x + first.x, bx = float4((knot.high.xxxx >> each) & 255) * per.x + first.x;
	const float4 ay = float4((knot.low.yyyy >> each) & 255) * per.y + first.y, by = float4((knot.high.yyyy >> each) & 255) * per.y + first.y;
	const float4 az = float4((knot.low.zzzz >> each) & 255) * per.z + first.z, bz = float4((knot.high.zzzz >> each) & 255) * per.z + first.z;
	const float4 near = max(max(min(ax, bx), min(ay, by)), max(min(az, bz), 0)), far = min(min(max(ax, bx), max(ay, by)), min(max(az, bz), best));
	return select(and(near <= far, knot.child != ARA_NONE), (asuint(near) & ~3u) | uint4(0, 1, 2, 3), (uint4)~0u);
}
inline uint4 AraSorted(uint4 k)
{
	k = uint4(min(k.xz, k.yw), max(k.xz, k.yw));
	const uint a = max(k.x, k.y), b = min(k.z, k.w);
	return uint4(min(k.x, k.y), min(a, b), max(a, b), max(k.z, k.w));
}
// Returns the closest hit primitive if any (useful for generic trace)""", "raytracingHF")
    text = replace(text, "#define RAYTRACE_STACKSIZE 32\n", "#define RAYTRACE_STACKSIZE 40\n", "raytracingHF")
    # Nothing in the tree lets light through, see ChooseParts. The question whether a triangle does brought the code of every surface function into the innermost loop, three times over
    start = text.index("		if (prim.flags & BVH_PRIMITIVE_FLAG_TRANSPARENT)\n"); end = text.index("		else\n		{\n			bestHit = hit;\n		}\n", start)
    text = replace(text[:start], "		hit.primitiveID = prim.primitiveID();\n", "", "raytracingHF")+"		bestHit = hit;\n"+text[end+len("		else\n		{\n			bestHit = hit;\n		}\n"):]
    start = text.index("		if (prim.flags & BVH_PRIMITIVE_FLAG_TRANSPARENT)\n"); end = text.index("		return true;\n", start)
    text = text[:start]+text[end:]
    for name, found, limit in (("inline RayHit TraceRay_Closest(", "{\n				const float before = bestHit.distance;\n				IntersectTriangle(ray, bestHit, prim, rng);\n				if (bestHit.distance < before) met = at & ~ARA_LEAF;\n			}\n", "bestHit.distance"), ("inline bool TraceRay_Any(", "if (IntersectTriangleANY(ray, prim, rng)) return true;\n", "ray.TMax")):
        start = text.index(name); start = text.index("	const float3 rcpDirection = rcp(ray.Direction);\n", start)
        text = text[:start]+"	const float3 rcpDirection = rcp(select(abs(ray.Direction) < 0.0000001, 0.0000001, ray.Direction));\n"+text[text.index("\n", start)+1:]
        a = text.index("	const uint primitiveCount = ", start); b = text.index("	} while (", a); b = text.index("\n", b)+1
        text = text[:a]+"""	// Two trees, of what stands still and of what moves, see tree.inl
	const uint still = primitiveCounterBuffer[0], moves = primitiveCounterBuffer[1];
	uint at = still ? ARA_STILL : 0, met = ARA_NONE;
	if (still && moves) stack[stackpos++][groupIndex] = 0;
	[loop] while (still + moves > 0)
	{
		[branch] if (at & ARA_LEAF)
		{
			const BVHPrimitive prim = primitiveBuffer.Load<BVHPrimitive>((at & ~ARA_LEAF) * sizeof(BVHPrimitive));
			if (prim.flags & mask)
				"""+found+"""		}
		else
		{
			const AraKnot knot = bvhNodeBuffer.Load<AraKnot>(at * sizeof(AraKnot));
			const uint4 next = AraSorted(AraEnter(knot, ray.Origin, rcpDirection, """+limit+"""));
			[branch] if (next.x != ~0u)
			{
				if (next.w != ~0u && stackpos < RAYTRACE_STACKSIZE) stack[stackpos++][groupIndex] = knot.child[next.w & 3];
				if (next.z != ~0u && stackpos < RAYTRACE_STACKSIZE) stack[stackpos++][groupIndex] = knot.child[next.z & 3];
				if (next.y != ~0u && stackpos < RAYTRACE_STACKSIZE) stack[stackpos++][groupIndex] = knot.child[next.y & 3];
				at = knot.child[next.x & 3];
				continue;
			}
		}
		if (stackpos == 0) break;
		at = stack[--stackpos][groupIndex];
	}
"""+("	if (met != ARA_NONE) bestHit.primitiveID = primitiveBuffer.Load<BVHPrimitive>(met * sizeof(BVHPrimitive)).primitiveID();\n" if "Closest" in name else "")+text[b:]
    return text


def knots(text):
    """What a knot of that tree looks like, for the shaders: 64 bytes."""
    text = replace(text, "		prim.unpack2(packed_prim);\n", "		prim.unpack2(packed_prim);\n		const ShaderMeshInstance inst = load_instance(prim.instanceIndex);\n		prim.subsetIndex += inst.baseGeometryOffset - inst.geometryOffset;\n", "ShaderInterop_BVH")
    text = replace(text, "	uint primitiveOffset;\n", "	uint primitiveOffset;\n	uint base; // where this tree begins in the buffers that both share\n", "ShaderInterop_BVH")
    return replace(text, "#endif // WI_SHADERINTEROP_BVH_H", """// Four boxes: where they begin and end in steps from their common corner, one byte each, and what is in them: another knot or, with the highest bit, a triangle
struct AraKnot
{
	float3 origin;
	uint steps; // the powers of two of the three steps, as in a float
	uint4 child;
	uint3 low;
	uint3 high;
	uint2 spare;
};
// Not "static const": every shader would carry them, also those that never use them, and NVIDIA's compiler then made the materials take almost twice as long
#define ARA_NONE (~0u)
#define ARA_LEAF (1u << 31)
#define ARA_STILL 60000 // where the tree of what stands still begins: most_moving in tree.inl

#endif // WI_SHADERINTEROP_BVH_H""", "ShaderInterop_BVH")


def whole_tree(text):
    """Boxes go up the tree from its leaves, and of two children the later one makes the box of both. It took the other's before that had arrived, so in some runs a wall
    was missing for the light, and the day came in."""
    where = "bvh_propagateaabbCS"
    text = replace(text, "RWByteAddressBuffer bvhNodeBuffer : register(u0);\nRWStructuredBuffer<uint> bvhFlagBuffer", "globallycoherent RWByteAddressBuffer bvhNodeBuffer : register(u0);\ngloballycoherent RWStructuredBuffer<uint> bvhFlagBuffer", where)
    text = replace(text, "			uint flag_bucket_prev;\n", "			uint flag_bucket_prev;\n			DeviceMemoryBarrier();\n", where)
    return replace(text, "			// Arrived at parent node, load up", "			DeviceMemoryBarrier();\n			// Arrived at parent node, load up", where)


patches["bvh_primitivesCS.hlsl"] = software_tree
patches["bvh_propagateaabbCS.hlsl"] = whole_tree
patches["bvh_hierarchyCS.hlsl"] = lambda text: replace(text, "		bvhFlagBuffer[idx] = 0;\n", "		if (idx < (primitiveCount + 31) / 32) bvhFlagBuffer[idx] = 0; // one bit for each\n", "bvh_hierarchyCS")
patches["raytracingHF.hlsli"] = (lambda first: lambda text: nearest_first(first(text) if first else text))(patches.get("raytracingHF.hlsli"))
patches["ShaderInterop_BVH.h"] = knots


def through_trees(text, where):
    """The surroundings, and the rays of mirrors, on a card that cannot trace rays: they go through the trees of tree.inl."""
    text = replace(text, "#define RTAPI\n", "", where)
    text = replace(text, '#include "stochasticSSRHF.hlsli"\n', """// As much of a RayQuery as is asked for below. What lets light through is not in the tree
struct TreeQuery
{
	RayDesc ray; RayHit hit;
	void TraceRayInline(uint tree, uint flags, uint mask, RayDesc way) { ray = way; RNG rng; rng.init(uint2(0, 0), 0); hit = TraceRay_Closest(way, mask, rng); }
	bool Proceed() { return false; }
	uint CandidatePrimitiveIndex() { return 0; } uint CandidateInstanceID() { return 0; } uint CandidateGeometryIndex() { return 0; }
	float CandidateTriangleRayT() { return 0; } float2 CandidateTriangleBarycentrics() { return 0; } void CommitNonOpaqueTriangleHit() { }
	uint CommittedStatus() { return hit.distance < FLT_MAX - 1 ? COMMITTED_TRIANGLE_HIT : COMMITTED_NOTHING; }
	float CommittedRayT() { return hit.distance; } float2 CommittedTriangleBarycentrics() { return hit.bary; } bool CommittedTriangleFrontFace() { return !hit.is_backface; }
	uint CommittedPrimitiveIndex() { return hit.primitiveID.primitiveIndex; } uint CommittedInstanceID() { return hit.primitiveID.instanceIndex; } uint CommittedGeometryIndex() { return hit.primitiveID.subsetIndex; }
	float3 WorldRayOrigin() { return ray.Origin; } float3 WorldRayDirection() { return ray.Direction; }
};
#undef wiRayQuery
#define wiRayQuery TreeQuery
#undef scene_acceleration_structure
#define scene_acceleration_structure 0
#include "stochasticSSRHF.hlsli"
""", where)
    return replace(text, "AraRayPart(q.CommittedInstanceID(), q.CommittedGeometryIndex())", "q.CommittedGeometryIndex()", where, 2)


def mirror_tree(text):
    """The rays of mirrors on such a card. The trees end at a hundred metres. A ray that finds nothing in them may still find a mountain or the other shore in the last picture."""
    where = "araMirrorTreeCS"
    text = through_trees(text, where)
    text = replace(text, "		// miss:\n		[branch]\n		if (IsStaticSky())\n", """		// miss:
		half3 ara_far = 0;
		[branch] if (AraFar(ray.Origin + ray.Direction * 300, ara_far)) payload.data.xyz += ara_far;
		else if (IsStaticSky())
""", where)
    return replace(text, "struct RayPayload\n", """// What the last picture shows in this direction, if that is farther away than the trees reach
bool AraFar(float3 P, inout half3 light)
{
	const ShaderCamera camera = GetCamera();
	const float4 clip = mul(camera.previous_view_projection, float4(P, 1));
	const float2 uv = clipspace_to_uv(clip.xy / clip.w);
	if (camera.texture_refraction_index < 0 || clip.w <= 0 || any(uv <= 0.002) || any(uv >= 0.998)) return false;
	const float depth = texture_depth_history[uint2(uv * camera.internal_resolution)];
	if (depth <= 0) return false;
	const float4 seen = mul(camera.previous_inverse_view_projection, float4(clip.xy / clip.w, depth, 1));
	if (distance(seen.xyz / seen.w, camera.position) < 80) return false;
	light = bindless_textures_half4[descriptor_index(camera.texture_refraction_index)].SampleLevel(sampler_linear_clamp, uv, 0).rgb;
	return true;
}
struct RayPayload
""", where)


def mirror_steps(text):
    """The rays of mirrors in two steps, as those of gather_rays are. The first knows the sky and what the last picture shows. For all else it writes down where the ray ended, and the
    second (ARA_HITS) works out the light there. In one step every pixel would wait for the few that need the large part of this shader."""
    where = "mirror_steps"
    head, body = text[:text.index("[numthreads(8, 4, 1)]\n")], text[text.index("[numthreads(8, 4, 1)]\n"):]
    a, b = body.index("	const float depth = texture_depth[jitterPixel];\n"), body.index("	float4 additive_dist = ")
    start = body[a:b]
    c = body.index("		PrimitiveID prim;\n		prim.init();\n		prim.primitiveIndex = q.CommittedPrimitiveIndex();\n"); d = body.index("		}\n		if (!ara_again) payload.data.w = q.CommittedRayT();\n", c)
    lit = body[c:d]
    subset = re.search(r"		prim.subsetIndex = (.*);\n", lit)[1]
    lit = lit[lit.index("		Surface surface;\n"):]
    lit = replace(lit, "!q.CommittedTriangleFrontFace()", "place.part >> 31", where)
    lit = replace(lit, "q.CommittedTriangleBarycentrics()", "place.bary", where)
    lit = replace(lit, "			surface.P = q.WorldRayOrigin() + q.WorldRayDirection() * q.CommittedRayT();\n			surface.V = -q.WorldRayDirection();\n", "", where) # it is there already, and seen from the start of the ray
    lit = replace(lit, "				payload.data.w = q.CommittedRayT(); ara_again = true;\n", "", where)
    lit = replace(lit, "		surface.hit_depth = q.CommittedRayT();\n", "		surface.hit_depth = place.far;\n", where)
    x, y = start.index("	if (!NeedReflection("), start.index("	const float3 N = decode_normal(")
    again = start[:x]+start[y:]
    first = body[:c]+f"""		uint most, wide; met.GetDimensions(most, wide);
		const uint all = WaveActiveCountBits(true), own = WavePrefixCountBits(true); uint begin = 0, old;
		if (WaveIsFirstLane()) {{ many.InterlockedAdd(12, all, begin); many.InterlockedMax(0, (min(begin + all, most) + 31) / 32, old); }}
		const uint at = WaveReadLaneFirst(begin) + own;
		[branch] if (at >= most) {{ PDF = 0; R = 0; ara_sure = 0; }} // no room left: as if no ray had been sent
		else
		{{
			AraMet here = {{ ara_field.x | ara_field.y << 16, q.CommittedInstanceID(), q.CommittedPrimitiveIndex(), {subset}, q.CommittedTriangleBarycentrics(), q.CommittedRayT(), Pack_R11G11B10_FLOAT(payload.data.xyz) }};
			here.part |= (q.CommittedTriangleFrontFace() ? 0 : 1u << 31) | (ara_alone ? 1u << 30 : 0);
			met[at] = here;
		}}
"""+replace(body[d:], "if (!ara_again) ", "", where)
    first = replace(first, " bool ara_again = false;", "", where)
    for word in ("float3 R = GGX", "float PDF = GGX"):
        first = replace(first, "	const "+word, "	"+word, where)
    first = replace(first, "	const float ara_sure = ", "	float ara_sure = ", where)
    second = """[numthreads(32, 1, 1)]
void main(uint3 thread : SV_DispatchThreadID)
{
	uint most, wide; met.GetDimensions(most, wide);
	if (thread.x >= min(many.Load(12), most)) return;
	const AraMet place = met[thread.x]; const uint every = uint(rtreflection_downscalefactor);
	const uint2 ara_field = uint2(place.cell & 0xFFFF, place.cell >> 16), size = uint2(postprocess.resolution.xy), ara_apart = ara_field / size, cell = ara_field % size;
	const uint2 jitterPixel = cell * every + (AraTurn(uint(rtreflection_frame), every) ^ ara_apart); const bool alone = place.part >> 30 & 1; const uint2 DTid = alone ? jitterPixel : cell;
"""+again+"""	payload.data.xyz = Unpack_R11G11B10_FLOAT(place.glow);
	wiRayQuery q;
	{
		PrimitiveID prim;
		prim.init();
		prim.primitiveIndex = place.primitive;
		prim.instanceIndex = place.instance;
		prim.subsetIndex = place.part & 0xFFFFFF;

"""+lit+"""	}
	output_rayIndirectSpecular[ara_field] = float4(payload.data.xyz, alone && !any(ara_apart) ? 2 : 1);
}
"""
    head = replace(head, "#define RTAPI\n", """#define RTAPI
#ifndef ARA_HITS // of what lets light through, only the holes count
#define ARA_ONLY_LIGHT
#define ARA_LEAN
#endif
""", where) if "#define RTAPI\n" in head else "#ifndef ARA_HITS\n#define ARA_ONLY_LIGHT\n#define ARA_LEAN\n#endif\n"+head
    return head+"""struct AraMet { uint cell, instance, primitive, part; float2 bary; float far; uint glow; }; // part: with 1 << 31 for its back and 1 << 30 for a mirror that sends all of its rays. glow: of the flames before it
#ifdef ARA_HITS
StructuredBuffer<AraMet> met : register(t0);
ByteAddressBuffer many : register(t1); // the groups that the second step needs, and at 12 how many places there are
"""+second+"""#else
RWStructuredBuffer<AraMet> met : register(u3);
RWByteAddressBuffer many : register(u4);
"""+first+"#endif\n"


def gather_tree(text):
    """The light gathered for each pixel on a card that cannot trace rays: its rays go through the tree of software_rays."""
    where = "araGatherTreeCS"
    text = replace(text, "#define RTAPI\n", "", where)
    return replace(text, "		RayHit hit = TraceRay_Closest(ray, push.instanceInclusionMask, rng);\n", """		RayHit hit = CreateRayHit();
		[loop] for (uint ara_back = 0; ara_back < 4; ++ara_back)
		{
			hit = TraceRay_Closest(ray, push.instanceInclusionMask, rng);
			if (hit.distance >= FLT_MAX - 1 || !hit.is_backface || !AraOwnBack(hit.distance, hit.primitiveID.instanceIndex, ray)) break;
		}
""", where)


def kept_face(text):
    """The way each face looks goes into the last channel, as araMatterCS does it: the rays of araGather.hlsli start from it."""
    text = replace(text, "RWTexture2D<half3> output_normals_roughness", "[[vk::image_format(\"rgba16\")]] RWTexture2D<unorm float4> output_normals_roughness", "visibility_surfaceCS")
    text = replace(text, "	// Write out sampleable attributes for post processing into textures:\n", "	const uint2 ara_smooth = uint2(round(saturate(encode_normal(surface.facenormal)) * 255));\n	const float ara_face = (ara_smooth.x | ara_smooth.y << 8) / 65535.0;\n", "visibility_surfaceCS")
    for name in ("surface.clearcoat", "surface"):
        text = replace(text, f"= half3(encode_normal({name}.N), {name}.roughness);", f"= float4(encode_normal({name}.N), {name}.roughness, ara_face);", "visibility_surfaceCS")
    return text


patches["visibility_surfaceCS.hlsl"] = (lambda first: lambda text: kept_face(first(text)))(patches["visibility_surfaceCS.hlsl"])

patches["surfel_raytraceCS.hlsl"] = (lambda first: lambda text: lamp_chosen(light_through_glass(first(text))))(patches["surfel_raytraceCS.hlsl"])
for name in ("ddgi_raytraceCS", "raytraceCS", "rtaoCS", "rtreflectionCS", "screenspaceshadowCS", "surfel_raytraceCS", "renderlightmapPS"):
    patches[name+".hlsl"] = (lambda first: lambda text: ray_parts(first(text) if first else text))(patches.get(name+".hlsl"))
patches["rtaoCS.hlsl"] = (lambda first: lambda text: past_own_back(first(text), "	q.TraceRayInline(\n", "	shadow = q.CommittedStatus() == COMMITTED_TRIANGLE_HIT ? 0 : 1;\n", "rtaoCS"))(patches["rtaoCS.hlsl"])


def picture_corner(text):
    text = replace(text, "	Out.slice = data.x & 0xFFFFFF;\n", "	Out.slice = data.x & 0xFFF;\n	Out.turn = float((data.x >> 12u) & 0xFFF) / 4096.0 * 2 * PI;\n	Out.size = ara_size;\n", "impostorVS")
    text = replace(text, "	float3 pos3D = vb_pos[vertexID].xyz;\n", "	float3 pos3D = vb_pos[vertexID].xyz;\n	const float2 ara_share = float2(vb_pos[impostorID * 4u].w, vb_pos[impostorID * 4u + 3].w); // see araPicturesCS.hlsl\n	const float ara_size = length(vb_pos[impostorID * 4u + 3].xyz - vb_pos[impostorID * 4u].xyz) * 0.5 / length(ara_share);\n", "impostorVS")
    text = replace(text, "		const float radius = length(corner3 - corner0) * 0.35355339; // half diagonal / sqrt(2)\n", "		const float radius = ara_size;\n", "impostorVS")
    text = replace(text, "		const float2 corner = BILLBOARD[vertexID % 4u];\n", "		const float2 corner = BILLBOARD[vertexID % 4u] * ara_share;\n", "impostorVS")
    text = replace(text, "float2(BILLBOARD[vertexID % 4u] * float2(0.5f, -0.5f) + 0.5f)", "BILLBOARD[vertexID % 4u] * ara_share * float2(0.5, -0.5) + 0.5", "impostorVS")
    text = replace(text, '#include "globals.hlsli"\n', '#define ARA_PICTURE_CORNER\n#include "globals.hlsli"\n#include "shadingHF.hlsli"\n#include "araPicture.hlsli"\n', "impostorVS")
    # Asked for halfway to the corners: those lie in the air or in a slope
    return replace(text, "	PrimitiveID prim;\n", """	const float3 ara_right = (vb_pos[impostorID * 4u + 1].xyz - vb_pos[impostorID * 4u].xyz) * 0.5, ara_up = (vb_pos[impostorID * 4u + 2].xyz - vb_pos[impostorID * 4u].xyz) * 0.5, ara_middle = (vb_pos[impostorID * 4u].xyz + vb_pos[impostorID * 4u + 3].xyz) * 0.5;
	const float3 ara_way = ara_right * BILLBOARD[vertexID % 4u].x + ara_up * BILLBOARD[vertexID % 4u].y, ara_at = ara_middle + ara_way * 0.5, ara_view = normalize(camera.position - ara_at);
	const AraFar ara_far = AraFarLight(ara_at + GetSunDirection() * Out.size * 1.2, half3(normalize(ara_way / Out.size + ara_view)), ara_view);
	Out.sun = ara_far.sun; Out.bounce = ara_far.bounce; Out.sees = ara_far.sees;

	PrimitiveID prim;
""", "impostorVS")


def picture_light(text):
    """Flat pictures of far objects: they turn with the object, and leaves let light through as they do up close."""
    a, b = text.index("	half4 baseColor = "), text.index("	float3 V = input.GetViewVector();")
    text = text[:a]+"""	half4 baseColor = impostorTex.SampleBias(sampler_linear_clamp, uv_col, -1);
	half share = 1 / max(0.02, baseColor.a);
	baseColor.rgb *= share * unpack_rgba(input.instanceColor).rgb * 2;
	half3 N = normalize(impostorTex.SampleBias(sampler_linear_clamp, uv_nor, -1).rgb * share * 2 - 1);
	float ara_s, ara_c; sincos(input.turn, ara_s, ara_c);
	N = half3(N.x * ara_c + N.z * ara_s, N.y, -N.x * ara_s + N.z * ara_c);
	half4 surfaceparams = impostorTex.SampleBias(sampler_linear_clamp, uv_sur, -1) * share;
	half occlusion = surfaceparams.r, roughness = surfaceparams.g, metalness = 0, reflectance = lerp(0.04, 0.0015, saturate(surfaceparams.b * 4)); // bark and leaves

"""+text[b:]
    # The picture that casts the shadow faces the sun and cuts through this one. Ask for the shadow in front of both.
    text = replace(text, '#include "globals.hlsli"\n', '#define ARA_FAR_TREE\n#include "globals.hlsli"\n', "impostorPS")
    text = replace(text, "	surface.P = input.GetPos3D();\n", "	ara_far.sun = input.sun; ara_far.bounce = input.bounce; ara_far.sees = input.sees;\n	surface.P = input.GetPos3D() + GetSunDirection() * input.size * 1.2;\n", "impostorPS")
    text = replace(text, "ApplyAerialPerspective(ScreenCoord, surface.P, color);", "ApplyAerialPerspective(ScreenCoord, input.GetPos3D(), color);", "impostorPS")
    # A crown shades itself: a few steps towards the sun through the picture, which knows how near every leaf is
    text = replace(text, "	half4 color = 0;\n", """	const float3 ara_right = normalize(float3(-V.z, 0, V.x) + 1e-5), ara_up = cross(ara_right, V), ara_sun = float3(dot(GetSunDirection(), ara_right), dot(GetSunDirection(), ara_up), dot(GetSunDirection(), V));
	const float ara_near = surfaceparams.a * 2 - 1;
	float ara_through = 0; // so much of the crown lies between the leaf and the sun
	static const float ara_steps[] = { 0.05, 0.12, 0.26, 0.5 }, ara_long[] = { 0.05, 0.1, 0.19, 0.25 };
	for (uint ara_i = 0; ara_i < 4; ++ara_i)
	{
		const float ara_far_on = ara_steps[ara_i];
		const float3 ara_there = float3(input.uv.xy + ara_sun.xy * float2(0.5, -0.5) * ara_far_on, uv_sur.z);
		const float2 ara_leaf = float2(impostorTex.SampleLevel(sampler_linear_clamp, float3(ara_there.xy, uv_col.z), ara_i + 1).a, impostorTex.SampleLevel(sampler_linear_clamp, ara_there, ara_i + 1).a);
		ara_through += ara_leaf.x * saturate((ara_leaf.y / max(0.02, ara_leaf.x) * 2 - 1 - ara_near - ara_sun.z * ara_far_on) * 8 - 0.1) * ara_long[ara_i];
	}
	const float2 ara_around = float2(impostorTex.SampleLevel(sampler_linear_clamp, uv_col, 3).a, impostorTex.SampleLevel(sampler_linear_clamp, uv_sur, 3).a), ara_wide = float2(impostorTex.SampleLevel(sampler_linear_clamp, uv_col, 5).a, impostorTex.SampleLevel(sampler_linear_clamp, uv_sur, 5).a);
	const float ara_hole = saturate(ara_around.y / max(0.02, ara_around.x) * 2 - 1 - ara_near) + saturate(ara_wide.y / max(0.02, ara_wide.x) * 2 - 1 - ara_near); // how deep between its neighbours
	lighting.direct.diffuse *= lerp(1, 0.7 * exp(-ara_through * 8 - ara_hole * 4) * lerp(0.12, 1.1, smoothstep(-0.3, 0.95, dot(N, GetSunDirection()))), saturate(surfaceparams.b * 2));
	surface.occlusion *= lerp(1, 0.45 * exp(-ara_hole * 6), saturate(surfaceparams.b * 2));

	half4 color = 0;
""", "impostorPS")
    return replace(text, "	surface.pixel = input.pos.xy;\n", "	surface.pixel = input.pos.xy;\n	surface.sss = half4(0.8, 1, 0.24, 1) * surfaceparams.b; surface.sss_inv = 1 / sqr(1 + surface.sss);\n", "impostorPS")


def picture_hole(text):
    # Small ones cover part of a pixel. Showing them in that share of the frames adds up to a soft edge.
    # Near ones have more texels than pixels, and there an edge should be no wider than one pixel.
    text = replace(text, "	coverage = AlphaToCoverage(", "	alpha = lerp(alpha, saturate((alpha - 0.45) / max(fwidth(alpha), 0.004) + 0.5), saturate(-impostorTex.CalculateLevelOfDetailUnclamped(sampler_linear_clamp, input.uv)));\n	coverage = AlphaToCoverage(", "impostorPS_prepass")
    return text.replace("AlphaToCoverage(alpha, 0.75,", "AlphaToCoverage(alpha, 0.33,")


patches["captureImpostorPS.hlsl"] = lambda text: (here/"shaders/araPicturePS.hlsl").read_text()
patches["impostor_prepareCS.hlsl"] = lambda text: (here/"shaders/araPicturesCS.hlsl").read_text()
patches["impostorHF.hlsli"] = lambda text: replace(text, "	uint instanceColor				: COLOR;\n", "	uint instanceColor				: COLOR;\n	nointerpolation float turn		: TURN;\n	nointerpolation float size		: SIZE;\n	half4 sun						: SUN;\n	half4 bounce					: BOUNCE;\n	half3 sees						: SEES;\n", "impostorHF")
patches["impostorVS.hlsl"] = picture_corner
patches["impostorPS.hlsl"] = picture_light
patches["impostorPS_prepass.hlsl"] = patches["impostorPS_prepass_depthonly.hlsl"] = picture_hole
patches["impostorPS_shadow.hlsl"] = lambda text: replace(text, "clip(alpha - 0.75);", "clip(alpha - 0.4);", "impostorPS_shadow")



def sea_waves(text):
    """Leaves out the waves longer than the height of this sea allows and scales the rest, see true_sea in renderer.py."""
    text = replace(text, '#include "ShaderInterop_Ocean.h"\n', '#include "ShaderInterop_Ocean.h"\n#include "araSea.hlsli"\n', "oceanSimulatorCS")
    return replace(text, "	float rsqr_k = 0;\n", "	ht *= xOceanWaveAmplitude * exp(-0.625 * AraSeaPeak() * AraSeaPeak() / max(1, sqr_k));\n	float rsqr_k = 0;\n", "oceanSimulatorCS")


def sea_grid(text):
    """Waves stay high until the grid gets too coarse for them, not just for the first 160 m."""
    text = replace(text, '#include "oceanSurfaceHF.hlsli"\n', '#include "oceanSurfaceHF.hlsli"\n#include "araSea.hlsli"\n', "oceanSurfaceVS")
    return replace(text, "		const half gradient_fade = smoothstep(0.08, 0.8, saturate(dist * 0.005));\n", """		const float cell = dist * dist / max(1, abs(unprojNEAR.y - xOceanWaterHeight)) * abs(camera.inverse_projection[1][1]) * 2 * invdim.y * max(1, xOceanSurfaceDisplacementTolerance);
		const half gradient_fade = smoothstep(0.15, 0.6, max(cell, dist * 0.02) * max(1, AraSeaPeak()) * xOceanPatchSizeRecip);
""", "oceanSurfaceVS")


def under_water(text):
    """Below the surface light is lost by the metre and colour by colour, as it is seen from above, see araSeaPS.hlsl."""
    where = "underwaterCS"
    text = replace(text, "const float ray_dist = min(surface_dist, ocean_dist) * 0.1;", "const float ray_dist = min(surface_dist, ocean_dist);", where)
    text = replace(text, "		const float fog_distance = max(ray_dist, water_depth);\n", "", where)
    text = replace(text, "		float fogAmount = 1 - saturate(exp(-fog_distance * ocean.water_color.a));\n		float3 transmittance = saturate(exp(-fog_distance * ocean.extinction_color.rgb * ocean.water_color.a));\n		half3 fogColor = ocean.water_color.rgb;\n", """		const float3 fogAmount = 1 - exp(-ray_dist * ocean.extinction_color.rgb);
		const float3 transmittance = surface_dist < ocean_dist ? exp(-water_depth * ocean.extinction_color.rgb) : 1; // the light came down through it first
		half3 fogColor = 0;
""", where)
    text = replace(text, "			// Apply phase function solely for directionality:\n", "			fogColor = ocean.water_color.rgb * (GetAmbient(float3(0, 1, 0)) + inscatteringColor * saturate(L.y) / PI) * exp(-camera_depth * 0.5 * ocean.extinction_color.rgb);\n\n			// Apply phase function solely for directionality:\n", where)
    text = replace(text, "const float depth = texture_depth.SampleLevel(sampler_linear_clamp, uv, 0);", "const float depth = texture_depth.SampleLevel(sampler_point_clamp, uv, 0);", where)
    text = replace(text, "inscatteringColor *= 1 - godray;", "inscatteringColor *= 1 - godray * 0.6;", where)
    return replace(text, "(1 - ocean.extinction_color.rgb) * saturate(exp(-camera_depth * 0.25 * ocean.water_color.a));", "ocean.water_color.rgb / max(0.001, max3(ocean.water_color.rgb)) * exp(-camera_depth * 0.5 * ocean.extinction_color.rgb);", where)


def mirror_tiles(text):
    """Which tiles hold something that mirrors. Four pixels are read at once, and the rows take turns: every pixel is still seen, with a quarter of the reads."""
    a, b = text.index("	[loop]\n"), text.index("	tile_minmax_roughness_horizontal[DTid.xy]")
    return text[:a]+"""	[loop]
	for (uint i = 0; i < SSR_TILESIZE / 4; ++i)
	{
		const float2 uv = float2(tile_upperleft.x + i * 4 + (DTid.y & 1) * 2 + 1, DTid.y + 1) / dim;
		const float4 there = texture_depth.GatherRed(sampler_point_clamp, uv), rough = select(there == 0, 1, texture_normal_roughness.GatherBlue(sampler_point_clamp, uv));
		maxRoughness = max(maxRoughness, max(max(rough.x, rough.y), max(rough.z, rough.w)));
		minRoughness = min(minRoughness, min(min(rough.x, rough.y), min(rough.z, rough.w)));
	}

"""+text[b:]


patches["ssr_tileMaxRoughness_horizontalCS.hlsl"] = mirror_tiles
patches["underwaterCS.hlsl"] = under_water
patches["oceanSurfacePS.hlsl"] = lambda text: (here/"shaders/araSeaPS.hlsl").read_text()
patches["oceanUpdateGradientFoldingCS.hlsl"] = lambda text: (here/"shaders/araSeaFoldCS.hlsl").read_text()
patches["oceanSimulatorCS.hlsl"] = sea_waves
patches["oceanSurfaceVS.hlsl"] = sea_grid


def upscaler_input(text):
    """One endless or undefined pixel would spread through the whole picture and stay there."""
    return replace(text, "    return r_input_color_jittered[iPxPos].rgb / PreExposure();\n", "    FfxFloat32x3 c = r_input_color_jittered[iPxPos].rgb;\n    return any(isnan(c)) ? FfxFloat32x3(0, 0, 0) : clamp(c, 0, 8192) / PreExposure();\n", "ffx_fsr2_callbacks_hlsl")


patches["ffx-fsr2/ffx_fsr2_callbacks_hlsl.h"] = upscaler_input


def upscaler_locks(text):
    """It keeps bright dots where nothing changes. A shadow that slides over them changes little from one picture to the next, so compare with how bright the place was for a while,
    or dots of the sunlit floor stay behind in the shadow. What did change is new from there on: compared with how it was for a while longer it threw away every picture since, and after
    a cut the edges of trees were full of black dots for a second."""
    text = replace(text, "FfxFloat32(fShadingChangeLuma), FfxFloat32(0.5f));", "FfxFloat32(fShadingChangeLuma), FfxFloat32(0.08f));", "ffx_fsr2_postprocess_lock_status")
    return replace(text, "        KillLock(fLockStatus);\n    }\n\n    if (!state.NewLock", "        KillLock(fLockStatus); fLockStatus[LOCK_TEMPORAL_LUMA] = fShadingChangeLuma;\n    }\n\n    if (!state.NewLock", "ffx_fsr2_postprocess_lock_status")


patches["ffx-fsr2/ffx_fsr2_postprocess_lock_status.h"] = upscaler_locks
for name, step in (("temporal", "MIX"), ("spatial", "BLUR"), ("upsample", "WIDEN")):
    patches[f"rtdiffuse_{name}CS.hlsl"] = lambda text, step=step: f'#define ARA_{step}\n#include "araGather.hlsli"\n'
patches["temporalaaCS.hlsl"] = lambda text: (here/"shaders/araTemporalCS.hlsl").read_text()
def smoke_shadow(text): # what stands in the smoke of a Gas, seen from the sun
    text = replace(text, '#include "shadowHF.hlsli"\n', '#include "shadowHF.hlsli"\n#include "araSmokeShadow.hlsli"\n#ifdef ARA_GATHERED\nstatic half3 ara_sunny = 0; // what of the sun falls on the surface, see araShadeCS\n#endif\n', "lightingHF")
    return replace(text, "			light_color *= shadow_2D_volumetricclouds(surface.P);\n		}\n", "			light_color *= shadow_2D_volumetricclouds(surface.P);\n		}\n		light_color *= AraSmokeShadow(surface.P);\n", "lightingHF")
lit = patches["lightingHF.hlsli"]
patches["lightingHF.hlsli"] = lambda text: smoke_shadow(lit(text))


# Far things fade into the sky behind them, which is as bright as the weather says.
patches["aerialPerspectiveCS.hlsl"] = lambda text: replace(text, "		luminance *= 1.0 - fogAmount;\n", "		fogAmount = 1 - (1 - fogAmount) * AraOpenWay(rayOrigin, rayDirection, distance);\n		luminance *= (1.0 - fogAmount) * GetWeather().sky_exposure;\n", "aerialPerspectiveCS")
for name, line in {"objectHF.hlsli": "	half3 ambient = GetAmbient(surface.N);\n", "visibility_shadeCS.hlsl": "	if (!surface.IsGIApplied())\n	{\n		half3 ambient = GetAmbient(surface.N);\n",
                   "hairparticlePS.hlsl": "	lighting.create(0, 0, GetAmbient(surface.N), 0);\n", "impostorPS.hlsl": "	lighting.create(0, 0, GetAmbient(surface.N), 0);\n",
                   "rtreflectionCS.hlsl": "				float3 ambient = GetAmbient(surface.N);\n"}.items():
    patches[name] = (lambda first, at: lambda text: at(first(text) if first else text))(patches.get(name), open_place(name, line))
patches["rtreflectionCS.hlsl"] = (lambda first: lambda text: past_own_back(first(text), "	q.TraceRayInline(\n", "	if (additive_dist.w <= q.CommittedRayT())\n", "rtreflectionCS"))(patches["rtreflectionCS.hlsl"])
patches["impostorPS.hlsl"] = (lambda first: lambda text: replace(first(text), "ara_open = AraOpen(surface.P, surface.N, true);", "ara_open = ara_far.sun.a;", "impostorPS"))(patches["impostorPS.hlsl"])
patches["emittedparticlePS_soft.hlsl"] = (lambda first: lambda text: open_place("emittedparticlePS_soft", "		lighting.create(0, 0, GetAmbient(N), 0);\n", "pos3D, 0")(first(text)))(patches["emittedparticlePS_soft.hlsl"])


def functions(text):
    """A surface may define only some of its functions."""
    if "void Surface(" not in text:
        text += "\nvoid Surface(inout AraSurface s) {}\n"
    if "void Vertex(" not in text:
        text += "\nvoid Vertex(inout AraVertex v) {}\n"
    if "float4 Keep(" not in text:
        text += "\nfloat4 Keep(float3 way) { return 0; }\n"
    return text


def table(names, folder):
    """The engine's own surfaces. Shaders in core/Ara/App.cs writes the same table with a game's surfaces added."""
    code = [f"#define ARA_SURFACE_FUNCTIONS {len(names)}"]
    code += [f"namespace ara_{n}\n{{\n#include \"{folder}/{n}.hlsl\"\n}}" for n in names]
    for signature, call in (("AraCall(uint id, inout AraSurface s)", "Surface(s)"), ("AraCallVertex(uint id, inout AraVertex v)", "Vertex(v)")):
        code += [f"void {signature}\n{{\n\t[branch] switch (id)\n\t{{", *(f"\tcase {i+1}: ara_{n}::{call}; break;" for i, n in enumerate(names)), "\tdefault: break;\n\t}\n}"]
    return "\n".join(code)+"\n"


def write(target, data):
    """Write only real changes. Compiled shaders are rebuilt when a source is newer."""
    if not target.exists() or target.read_bytes() != data:
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
        return 1
    return 0


def forget(shaders, compiled, sources):
    """What an older version staged or compiled would otherwise stay for ever, and be shipped."""
    for p in shaders.rglob("*"):
        if p.is_file() and p not in sources:
            p.unlink()
    stems, surfaces = {p.stem for p in sources}, {p.stem for p in sources if p.parent.name == "surfaces"}
    for p in compiled.glob("*.*"):
        name, _, surface = p.name.partition(".")[0].partition("-")
        while name not in stems and "_" in name:
            name = name.rpartition("_")[0]  # the rest are switches it was compiled with
        if name not in stems or surface and surface not in surfaces:
            p.unlink()


def run(sdk, engine):
    source, target = sdk/"shaders", engine/"shaders"
    sources = set()

    def publish(at, data):
        sources.add(at)
        return write(at, data)
    changed = 0
    for p in source.rglob("*"):
        if p.is_file() and p.suffix in (".hlsl", ".hlsli", ".h"):
            name = p.relative_to(source)
            data = p.read_bytes()
            if name.name == "rtdiffuseCS.hlsl":
                data = b"#define RTAPI\n"+gather_rays(patches["ddgi_raytraceCS.hlsl"]((source/"ddgi_raytraceCS.hlsl").read_text())).encode()
            elif name.as_posix() in patches:
                data = patches[name.as_posix()](data.decode()).encode()
            changed += publish(target/name, data)
    for p in (here/"shaders").glob("*.*"):
        changed += publish(target/p.name, p.read_bytes())
    surroundings = room((target/"rtreflectionCS.hlsl").read_text())
    changed += publish(target/"araRoomCS.hlsl", surroundings.encode()) + publish(target/"araRoomTreeCS.hlsl", through_trees(surroundings, "araRoomTreeCS").encode())
    mirrors = (target/"rtreflectionCS.hlsl").read_text()
    for name, rays in (("araMirror", mirrors), ("araMirrorTree", mirror_tree(mirrors))):
        steps = mirror_steps(rays).encode()
        changed += publish(target/f"{name}CS.hlsl", steps) + publish(target/f"{name}HitsCS.hlsl", b"#define ARA_HITS\n"+steps)
    changed += publish(target/"araGatherTreeCS.hlsl", gather_tree((target/"rtdiffuseCS.hlsl").read_text()).encode())
    changed += sum(publish(target/f"{name}HitsCS.hlsl", b"#define ARA_HITS\n"+(target/f"{first}.hlsl").read_bytes()) for name, first in (("araGather", "rtdiffuseCS"), ("araGatherTree", "araGatherTreeCS")))
    names = sorted((p.stem for p in (here/"shaders/surfaces").glob("*.hlsl")), key=str.lower)
    for n in names:
        changed += publish(target/"surfaces"/f"{n}.hlsl", functions((here/f"shaders/surfaces/{n}.hlsl").read_text()).encode())
    changed += publish(target/"araGame.hlsli", table(names, "surfaces").encode())
    forget(target, engine/"spirv", sources)
    for name in ("libdxcompiler.so", "dxcompiler.dll"):
        if (sdk/name).exists() and not (engine/name).exists():
            shutil.copy2(sdk/name, engine/name)
    for p in (here/"effects").glob("*"):
        publish(engine/"assets/effects"/p.name, p.read_bytes())
    for folder in ("models", "sounds"):
        for p in (here/folder).glob("*"):
            publish(engine/"assets"/folder/p.name, p.read_bytes())
    for p in (here/"shaders/surfaces/previews").glob("*.png"):
        publish(engine/"assets/surfaces"/p.name, p.read_bytes())
    for p in (here/"brand").glob("*.png"):
        publish(engine/"assets/icons"/p.name, p.read_bytes())
    for p in (here/"fonts").glob("*.*"):
        publish(engine/"fonts"/p.name, p.read_bytes())
    import letters
    letters.run(engine)
    if changed:
        print(f"  staged {changed} shader files")

// Red ground: drifts of sand, ripples, darker gravel, ore stains from a map (slot 0) and the building grid.
void Surface(inout AraSurface s)
{
    float2 p = s.position.xz;
    float big = Fbm(p * 0.022, 4);
    float mid = Fbm(p * 0.11 + 7.3, 4);
    float3 sand = lerp(float3(0.30, 0.085, 0.032), float3(0.46, 0.165, 0.062), saturate(big * 1.8 - 0.4));
    float3 gravel = float3(0.135, 0.046, 0.028);
    float3 c = lerp(sand, gravel, saturate((mid - 0.56) * 4));
    float pebbles = Noise(p * 3.1);
    c *= 0.86 + 0.28 * Noise(p * 1.3) + (pebbles > 0.82 ? -0.3 : 0) * Detail(0.3);
    // wind ripples
    float2 q = p + (float2(Fbm(p * 0.07, 3), Fbm(p * 0.07 + 3.7, 3)) - 0.5) * 9;
    float wave = sin(dot(q, float2(0.93, 0.37)) * 3.6);
    float ripple = saturate(big * 2.2 - 0.9) * Detail(1.2);
    c *= 1 + wave * 0.09 * ripple;
    s.normal = normalize(s.normal + float3(0.93, 0, 0.37) * cos(dot(q, float2(0.93, 0.37)) * 3.6) * 0.22 * ripple);
    s.normal = NoiseNormal(s.normal, s.position, 1.7, 0.18 * Detail(0.5));
    // dunes: paler sand that catches the light along its crest, darker hollows at the foot
    float high = saturate(s.position.y / 2.4) * (1 - smoothstep(118, 130, max(abs(p.x), abs(p.y))));
    float combs = sin(dot(q, float2(0.93, 0.37)) * 7.0 + s.position.y * 9);
    c = lerp(c, float3(0.66, 0.30, 0.11) * (1 + combs * 0.12 * Detail(0.7)), saturate(high * 1.7));
    c *= 1 - 0.28 * step(0.02, s.position.y) * (1 - saturate(high * 6)) * step(0.001, high);
    // ore stains, from a map that covers the 256 m of buildable land
    float2 at = p / 256.0 + 0.5;
    if (all(at > 0) && all(at < 1))
    {
        AraUV u = MeshUV(); u.at = at; u.dx = float2(0.001, 0); u.dy = float2(0, 0.001);
        float4 ore = Tex(0, u);
        float blot = saturate(ore.a * 1.6 - 0.35 + (Fbm(p * 0.9, 3) - 0.5) * 0.9);
        float3 oc = ore.rgb * (0.55 + 0.9 * Noise(p * 2.3));
        c = lerp(c, oc, blot * 0.85);
        s.roughness = lerp(0.95, 0.6, blot);
        // grid, only while building
        float g = Global(0).x;
        if (g > 0.01)
        {
            float2 f = abs(frac(p / 2.0 + 0.5) - 0.5) * 2.0;
            float px = max(PixelSize(), 0.03);
            float lines = 1 - smoothstep(px * 0.8, px * 1.8, min(f.x, f.y));
            c = lerp(c, float3(1.0, 0.75, 0.5), lines * g * 0.07 * saturate(1.5 - s.distance / 170));
        }
    }
    else s.roughness = 0.96;
    s.color = c;
    s.porous = 0;
}

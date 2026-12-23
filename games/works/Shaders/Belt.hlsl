// A moving rubber belt: uv.y runs along it in metres, uv.x across from 0 to 1. Chevrons show which way it goes.
void Surface(inout AraSurface s)
{
    float along = s.uv.y - Time() * 3.0;
    float across = abs(s.uv.x - 0.5);
    float chevron = frac((along + across * 0.75) / 0.6667);
    float mark = smoothstep(0.0, 0.06, chevron) * (1 - smoothstep(0.26, 0.32, chevron)) * step(across, 0.36);
    float rib = 0.85 + 0.15 * step(frac(along / 0.1667), 0.75);
    s.color = lerp(float3(0.022, 0.022, 0.028) * rib, float3(0.30, 0.17, 0.035), mark * 0.6);
    s.roughness = 0.75;
    s.metalness = 0;
    s.porous = 0;
}

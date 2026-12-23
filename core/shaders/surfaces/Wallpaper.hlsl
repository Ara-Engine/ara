// Printed paper in lanes: stripes, with an ornament on every other one. Peels and yellows with age.
// Param 0: x width of a stripe in metres, y ornament 0..1, z wear 0..1, w shine of the print 0..1. Param 1: colour of the print
float Leaf(float2 p, float turn, float tall, float wide)
{
	float s, c; sincos(turn, s, c); p = float2(p.x * c + p.y * s, -p.x * s + p.y * c); float t = saturate(p.y / tall);
	return abs(p.x) - wide * sin(3.1416 * pow(t, 0.75)) * step(0, p.y) * step(p.y, tall) + 0.02 * (step(p.y, 0) + step(tall, p.y));
}
void Surface(inout AraSurface s)
{
	float width = Or(Param(0).x, 0.16), ornament = Or(Param(0).y, 1), wear = Or(Param(0).z, 0.15), shine = Or(Param(0).w, 0.35);
	float3 print = Param(1).w > 0 ? Param(1).rgb : s.color * 0.62;
	AraFace f = Face(s.local, s.local_up);
	float2 q = f.at / width; float lane = floor(q.x), odd = fmod(abs(lane), 2), blur = max(0.004, length(float2(PixelSize(), 0)) / width);
	float side = 0.5 - abs(frac(q.x) - 0.5), stripe = odd > 0.5 ? smoothstep(0, blur, side - 0.03) * 0.45 : 0;
	float line2 = 1 - smoothstep(0, blur, abs(side - 0.055) - 0.012); // a fine line along every lane
	float2 at = float2(frac(q.x) - 0.5, frac(q.y * 0.5 + odd * 0.25) * 2 - 1); at.x = abs(at.x);
	float d = 1;
	if (odd < 0.5)
	{
		d = min(d, Leaf(at - float2(0, -0.05), 0, 0.62, 0.10)); d = min(d, Leaf(at - float2(0, -0.12), 0.85, 0.42, 0.075));
		d = min(d, Leaf(at - float2(0, -0.20), 1.75, 0.34, 0.055)); d = min(d, Leaf(at * float2(1, -1) - float2(0, 0.22), 0, 0.42, 0.06)); d = min(d, length(at - float2(0, 0.72)) - 0.045);
	}
	float drawn = max(max(stripe, line2 * 0.7), (1 - smoothstep(-blur, blur, d)) * ornament);
	float3 p = s.local + ObjectRandom() * 30;
	float age = Fbm(p * 1.3 + 5, 4), tear = smoothstep(1.05 - wear * 0.42, 1.06 - wear * 0.42, Fbm(p * 1.7 + 21, 5) + (Noise(p * 0.6) - 0.5) * 0.3);
	float3 color = lerp(s.color, print, drawn) * lerp(1, float3(0.82, 0.72, 0.52), saturate(age * 1.6 - 0.5) * wear);
	color = lerp(color, float3(0.40, 0.35, 0.28) * (0.8 + 0.4 * Noise(p * 25)), tear);
	float seam = (1 - smoothstep(0.0006, max(0.0015, PixelSize()), abs(frac(f.at.x / 0.53) - 0.5) * 0.53)) * Detail(0.003) * 0.35; // one breadth of paper beside the next
	s.color = color * (1 - seam);
	s.roughness = lerp(lerp(0.85, 0.42, drawn * shine), 0.95, tear);
	s.reflectance = 0.035;
	s.normal = ToWorld(Bump(s.local_up, FbmD(p, 2.5, 3).xyz * 0.003 + (s.secondary ? 0 : FbmD(p, 240, 2).xyz * 0.0002 * Detail(0.004))));
	s.porous = 0.9;
}

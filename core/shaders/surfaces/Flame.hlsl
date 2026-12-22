// A burning jet or flame with real depth: rockets, thrusters, exhausts, torches. Put it on the mesh Fx.Jet makes, a tube along local +Z.
// Param 0: x length, y radius at the nozzle, z radius at the end, w turbulence 0..1. Param 1: rgb colour of the hottest part, w brightness
// Param 2: x speed in metres per second, y shock diamonds 0..1, z flicker 0..1
void Surface(inout AraSurface s)
{
	float far = Or(Param(0).x, 1), r0 = Or(Param(0).y, 0.1), r1 = Or(Param(0).z, 0.02), rough = Or(Param(0).w, 0.5);
	float speed = Or(Param(2).x, 14), diamonds = Param(2).y;
	float3 hue = any(Param(1).rgb) ? Param(1).rgb : float3(1, 0.55, 0.2);
	float3 eye = -normalize(ToLocal(s.view));
	float wide = max(r0, r1) * 1.6;
	// Where the ray leaves the tube
	float a = dot(eye.xy, eye.xy), b = dot(s.local.xy, eye.xy), c = dot(s.local.xy, s.local.xy) - wide * wide;
	float leave = a > 1e-5 ? (-b + sqrt(max(0, b * b - a * c))) / a : far;
	if (abs(eye.z) > 1e-4) leave = min(leave, max(((eye.z > 0 ? far : 0) - s.local.z) / eye.z, 0));
	int steps = s.secondary ? 6 : 20;
	float size = leave / steps, t = Time() + ObjectRandom() * 50;
	float start = Hash(s.position.xy * 731 + s.position.z * 97 + frac(Time()) * 13);
	float3 sum = 0;
	float flicker = 1 - Param(2).z * 0.5 * Noise(float2(t * 17, 3));
	for (int i = 0; i < steps; ++i)
	{
		float3 p = s.local + eye * (i + start) * size;
		float z = saturate(p.z / (far * flicker));
		float3 q = float3(p.xy / max(r0, 0.01) * 0.8, (p.z - t * speed) / max(r0, 0.01) * 0.28);
		float swirl = Fbm(q, 3) - 0.5;
		float edge = lerp(r0, r1, z) * (1 + swirl * rough * 2.2 * (0.3 + z));
		float d = length(p.xy) / max(edge, 1e-3);
		float body = exp(-d * d * 2.2) * saturate(1 - z) * saturate(1 - z + swirl * rough * 2 * z);
		float core = exp(-d * d * 9) * exp(-z * 5);
		float beat = sin(p.z / (r0 * 2.6) * 3.14159);
		core += diamonds * exp(-d * d * 14) * exp(-z * 3) * pow(abs(beat), 6) * 1.5;
		float heat = saturate(body + core);
		sum += (pow(max(hue, 0.02), lerp(2.4, 0.7, heat)) * heat * heat + core * core * 0.6) * size / r0;
	}
	s.color = 0; s.roughness = 1; s.reflectance = 0; s.metalness = 0; s.porous = 0; s.shelter = 1;
	s.emissive = sum * Or(Param(1).w, 20);
	s.alpha = 1;
}

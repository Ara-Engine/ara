// Clothes in another colour, folds and wear and all. ModelView.Dye puts it on. Param 0: colour, w how much of it. Param 1: x 1 leaves skin as it is, for one picture that has clothes and hands
void Surface(inout AraSurface s)
{
	float3 c = s.color;
	float light = dot(c, float3(0.2126, 0.7152, 0.0722)), amount = Or(Param(0).w, 1);
	float2 lean = float2(c.r, c.g) / max(float2(c.g, c.b), 1e-3); // how much redder than green, and greener than blue
	float skin = Param(1).x * smoothstep(1.55, 1.8, lean.x) * smoothstep(1.1, 1.3, lean.y) * smoothstep(2.1, 1.75, lean.y) * smoothstep(0.03, 0.09, light);
	s.color = lerp(c, Param(0).rgb * (0.22 + 1.25 * sqrt(light)), amount * (1 - skin));
}

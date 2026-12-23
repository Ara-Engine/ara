#ifndef ARA_LAMPS_HLSLI
#define ARA_LAMPS_HLSLI
// Which lamp a ray of bounced light asks for its shadow. One picked blindly out of twenty is mostly one that does not reach the place, and what little the
// rays find then flickers. Here a lamp's chance grows with the light it would bring without anything in between.
// share: what to multiply the light by, to make up for the lamps that were not asked. 0 if none reaches the place.
uint ara_lamp(float3 P, float3 N, inout RNG rng, out float share)
{
	const uint first = lights().first_item(), count = lights().item_count(), looks = min(count, 24);
	const uint start = count > looks ? rng.next_uint(count) : 0;
	uint chosen = first;
	float total = 0, own = 0;
	for (uint i = 0; i < looks; ++i)
	{
		const uint index = first + (start + i) % count;
		ShaderEntity light = load_entity(index);
		float power = dot(light.GetColor().rgb, float3(0.299, 0.587, 0.114));
		if (light.GetType() == ENTITY_TYPE_DIRECTIONALLIGHT)
			power *= saturate(dot(light.GetDirection().xyz, N) + light.GetRadius());
		else
		{
			const float3 way = light.position - P;
			const float far2 = dot(way, way), range = light.GetRange();
			if (far2 >= range * range)
				continue;
			const float3 L = way * rsqrt(max(0.0001, far2));
			const float size = light.GetRadius() + light.GetLength();
			power *= attenuation_pointlight(far2, range, light.GetRange2Rcp()) * saturate(dot(L, N) + size * rsqrt(max(0.0001, far2)));
			if (light.GetType() == ENTITY_TYPE_SPOTLIGHT && dot(L, light.GetDirection()) <= light.GetConeAngleCos())
				power = 0;
			if (light.GetType() == ENTITY_TYPE_RECTLIGHT)
				power *= saturate(dot(L, rotate_vector(float3(0, 0, 1), light.GetQuaternion())) + size * rsqrt(max(0.0001, far2)));
		}
		if (power <= 0)
			continue;
		power = sqrt(power); // a strong one may well be hidden, so leave the weak ones their chance
		total += power;
		if (rng.next_float() * total < power)
		{
			chosen = index;
			own = power;
		}
	}
	share = own > 0 ? total / own * count / looks : 0;
	return chosen;
}
#endif

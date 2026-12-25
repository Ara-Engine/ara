#ifndef ARA_ONCE_HLSLI
#define ARA_ONCE_HLSLI
// The picture is made in two steps, see once.cpp. araMatterCS works out what every pixel is made of, with the surface function of its material, and araShadeCS lights
// them all alike. Each happens once per pixel, no matter how small the triangles are. What is kept in between:
//	normal and roughness	the normal of the top layer in two numbers, its roughness, the smooth normal in two times eight bits. Reflections and shadows on the screen read it too
//	colour					the square root of the light it scatters, and how much it hides in its own corners
//	shine					the square root of what it mirrors straight on, and what kind it is
//	under					only with clear coat: the normal and roughness below it, and how thick it is
//	light					the picture itself holds what glows until the light is added, where there is any
// Every material has a list of its pixels, in groups of two by two: so all lanes of the card have work, they share what they fetch of the material, and the detail of textures
// is known from the neighbours. A group that holds two materials is in both lists.
struct AraOncePush
{
	uint tiles;		// how many squares of 8x8 pixels the picture has: so long is each list of them
	uint list;		// which list
	uint lists;		// how many lists of materials there are
	uint material;	// the one that is worked out
	float front;	// the share of the depth that belongs to things right before the eye, 0 if there are none. For the light: how far things cast shadows that no map has, in metres
};
static const uint ARA_KIND_COAT = 1, ARA_KIND_PLAIN = 2, ARA_KIND_GLOWS = 4;	// plain: seen as it is, no light falls on it
static const uint ARA_LISTS = 256, ARA_COATED = 1 << 8, ARA_LATER = 1 << 9;	// what is known of a material: its list, whether it has clear coat, and whether another pass lights it
// In the buffer of counts: how many groups each dispatch has, three numbers for each list, at first for the materials and then for the light. How many entries are in a list, and where it begins.
static const uint ARA_AT_LIGHT = ARA_LISTS * 12, ARA_AT_COUNT = ARA_AT_LIGHT + 24, ARA_AT_START = ARA_AT_COUNT + ARA_LISTS * 4;

// Of the pixels with the same list in a group of four, only the first speaks for it
inline bool AraSpeaks(uint lane, uint list)
{
	const uint x = QuadReadAcrossX(list), y = QuadReadAcrossY(list), d = QuadReadAcrossDiagonal(list);
	return list != 0 && !((lane & 1) && x == list) && !((lane & 2) && (y == list || d == list));
}
#endif

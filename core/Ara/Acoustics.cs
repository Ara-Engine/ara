namespace Ara;

/// <summary>Listens to the walls. A few rays each picture find out how far they are and what they are made of, and Sabine's old formula says how long such a room rings.</summary>
static class Acoustics
{
    const int Ways = 32; const float Far = 45;
    static readonly Vector3[] ways = [.. Enumerable.Range(0, Ways).Select(i => { float y = 1 - (i + .5f) * 2 / Ways, r = MathF.Sqrt(1 - y * y), a = i * 2.399963f; return new Vector3(MathF.Cos(a) * r, y, MathF.Sin(a) * r); })];
    static readonly float[] far = new float[Ways], eats = new float[Ways]; static int next; static Vector3 last = new(float.NaN); static float ringing, size, dark, wet;
    /// <summary>0 under the open sky, 1 between walls and under a roof.</summary>
    public static float Enclosed { get; private set; }
    /// <summary>1 deep below the land.</summary>
    public static float Cave { get; private set; }
    public static void Reset() { last = new(float.NaN); Enclosed = Cave = 0; ringing = 0; }

    // How much of a sound a wall swallows
    static float Swallows(Stuff s) => s switch { Stuff.Stone => .13f, Stuff.Metal => .12f, Stuff.Glass => .12f, Stuff.Wood => .22f, Stuff.Water => .05f, Stuff.Soft => .6f, Stuff.Snow => .8f, Stuff.Grass => .65f, _ => .45f };
    static void Look(int i)
    {
        bool hit = Physics.Ray(Audio.Ears, ways[i], out var h, Far, Layers.Only(Layers.World)); far[i] = hit ? h.Distance : Far; eats[i] = hit ? Swallows(Foley.Of(h.Node, h.Point)) : 1;
    }
    public static void Update()
    {
        if (Camera.Main == null || !World.Playing) return;
        bool cut = !(Vector3.DistanceSquared(last, Audio.Ears) < 64); last = Audio.Ears; // the first time and after a jump, look everywhere at once
        if (cut) for (int i = 0; i < Ways; ++i) Look(i); else { Look(next); Look((next + 13) % Ways); next = (next + 1) % Ways; }
        float shut = 0, sky = 0, way = 0, hits = 0, eaten = 0;
        for (int i = 0; i < Ways; ++i)
        {
            bool hit = far[i] < Far; eaten += eats[i] / Ways; if (hit) { way += far[i]; ++hits; }
            if (ways[i].Y > -.1f) { float w = .5f + ways[i].Y; sky += w; if (hit) shut += w; }
        }
        float closed = Maths.Smooth(.5f, .93f, shut / sky), k = cut ? 1 : 1 - MathF.Exp(-App.FrameStep * 5); Enclosed += (closed - Enclosed) * k;
        way = hits > 0 ? MathF.Max(.8f, way / hits) : Far;
        // Volume over surface is a quarter of the way between two walls. Outdoors only a thin answer from far away is left.
        float rings = Math.Clamp(.053f * way / -MathF.Log(1 - MathF.Min(.95f, eaten)), .15f, 5), surface = 9 * way * way * eaten, answer = MathF.Min(.45f, .36f * MathF.Sqrt(50 / surface));
        float open = 1 - Maths.Smooth(.25f, .8f, shut / sky);
        ringing += (Maths.Lerp(rings, 1.2f, open) - ringing) * k; size += (Maths.Lerp(Maths.Clamp01(MathF.Log(way / 1.6f) / 3), .8f, open) - size) * k; wet += (Maths.Lerp(answer, .035f, open) - wet) * k; dark += (Maths.Lerp(Maths.Clamp01(.25f + eaten * .9f), .8f, open) - dark) * k;
        float below = Terrain.Main is { } land && land.Covers(last.X, last.Z) ? Maths.Smooth(1.5f, 5, land.Height(last.X, last.Z) - last.Y) : 0; Cave += (below * Enclosed - Cave) * k;
        if (!Audio.RoomByItself) return;
        float own = AmbienceZone.Ringing; if (own >= 0) Native.ara_reverb(own, Maths.Clamp01(.2f + own * .16f), dark, Maths.Clamp01(own * .5f) * .4f); else Native.ara_reverb(ringing, size, dark, wet);
        Mix.Indoors.Blend(Enclosed > .02f ? Enclosed : 0, 0);
    }
}

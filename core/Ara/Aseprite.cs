using System.IO.Compression;
using System.Text;
namespace Ara;

/// <summary>Reads .aseprite and .ase files: layers with all their blend modes, groups, linked and tiled cels, palettes, frames, tags, slices and notes.</summary>
sealed class Aseprite
{
    public sealed record Tag(string Name, int From, int To, int Way, int Times);
    public sealed record Slice(string Name, int From, int X, int Y, int W, int H, Vector4? Middle, Vector2? Pivot);
    sealed record Layer(string Name, int Blend, float Opacity, bool Shown, int Tiles, char Kind);
    sealed record Cel(int Layer, int X, int Y, float Opacity, int Z, int W, int H, uint[] Pixels);
    sealed record Set(int W, int H, uint[] Pixels);

    public int Width, Height;
    /// <summary>Whole pictures, one per frame. The layers called normal and glow come apart from the rest.</summary>
    public readonly List<uint[]> Color = [], Normal = [], Glow = [];
    public readonly List<float> Seconds = [];
    public readonly List<string?> Notes = [];
    public readonly List<Tag> Tags = [];
    public readonly List<Slice> Slices = [];

    readonly List<Layer> layers = [];
    readonly List<List<Cel>> cels = [];
    readonly Dictionary<int, Set> sets = [];
    readonly uint[] palette = new uint[256];
    int depth, clear;

    public Aseprite(byte[] file)
    {
        using var r = new BinaryReader(new MemoryStream(file));
        string Text() => Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()));
        r.ReadUInt32(); if (r.ReadUInt16() != 0xA5E0) throw new InvalidDataException("not an Aseprite file");
        int frames = r.ReadUInt16(); Width = r.ReadUInt16(); Height = r.ReadUInt16(); depth = r.ReadUInt16() / 8; uint flags = r.ReadUInt32();
        r.BaseStream.Position = 28; clear = r.ReadByte(); r.BaseStream.Position = 128;
        var parents = new List<(int level, bool shown, float opacity)>();
        for (int f = 0; f < frames; ++f)
        {
            long start = r.BaseStream.Position; uint bytes = r.ReadUInt32(); r.ReadUInt16(); int old = r.ReadUInt16(); Seconds.Add(r.ReadUInt16() / 1000f); r.ReadUInt16(); uint many = r.ReadUInt32(); if (many == 0) many = (uint)old;
            cels.Add([]); Notes.Add(null); bool onCel = false;
            for (uint c = 0; c < many; ++c)
            {
                long at = r.BaseStream.Position; uint size = r.ReadUInt32(); int type = r.ReadUInt16();
                if (type is not 0x2020 and not 0x2006) onCel = false;
                switch (type)
                {
                    case 0x2004:
                    {
                        int flag = r.ReadUInt16(), kind = r.ReadUInt16(), level = r.ReadUInt16(); r.ReadUInt32(); int blend = r.ReadUInt16(); float opacity = (flags & 1) != 0 ? r.ReadByte() / 255f : 1; if ((flags & 1) == 0) r.ReadByte(); r.ReadBytes(3);
                        var name = Text(); int tiles = kind == 2 ? (int)r.ReadUInt32() : -1; bool shown = (flag & 1) != 0 && (flag & 64) == 0;
                        if (kind == 1 && (flags & 2) == 0) opacity = 1;
                        while (parents.Count > level) parents.RemoveAt(parents.Count - 1);
                        if (parents.Count > 0) { shown &= parents[^1].shown; opacity *= parents[^1].opacity; }
                        parents.Add((level, shown, opacity));
                        var what = name.ToLowerInvariant() switch { "normal" or "normals" => 'n', "glow" or "light" or "emission" => 'g', _ => 'c' };
                        layers.Add(new(name, blend, opacity, shown && kind != 1, tiles, what)); break;
                    }
                    case 0x2005: if (ReadCel(r, at + size, f) is { } cel) cels[f].Add(cel); onCel = true; break;
                    case 0x2019:
                    {
                        r.ReadUInt32(); uint first = r.ReadUInt32(), last = r.ReadUInt32(); r.ReadBytes(8);
                        for (uint i = first; i <= last; ++i) { int named = r.ReadUInt16(); uint v = r.ReadUInt32(); if (i < 256) palette[i] = v; if ((named & 1) != 0) Text(); }
                        break;
                    }
                    case 0x0004:
                        if (palette[0] != 0 || palette[1] != 0) break;
                        for (int p = r.ReadUInt16(), i = 0; p > 0; --p) { i += r.ReadByte(); int n = r.ReadByte(); if (n == 0) n = 256; for (; n > 0; --n) { uint red = r.ReadByte(), green = r.ReadByte(), blue = r.ReadByte(); if (i < 256) palette[i++] = red | green << 8 | blue << 16 | 0xff000000; } }
                        break;
                    case 0x2018:
                        { int n = r.ReadUInt16(); r.ReadBytes(8); while (n-- > 0) { int from = r.ReadUInt16(), to = r.ReadUInt16(), way = r.ReadByte(), times = r.ReadUInt16(); r.ReadBytes(10); Tags.Add(new(Text(), from, to, way, times)); } }
                        break;
                    case 0x2020: { uint has = r.ReadUInt32(); if ((has & 1) != 0 && onCel) Notes[f] = Text(); onCel = false; break; }
                    case 0x2022:
                    {
                        uint keys = r.ReadUInt32(), has = r.ReadUInt32(); r.ReadUInt32(); var name = Text(); if (keys == 0) break;
                        for (uint k = 0; k < keys; ++k)
                        {
                            int from = (int)r.ReadUInt32(), x = r.ReadInt32(), y = r.ReadInt32(), w = r.ReadInt32(), h = r.ReadInt32(); Vector4? middle = null; Vector2? pivot = null;
                            if ((has & 1) != 0) { int mx = r.ReadInt32(), my = r.ReadInt32(), mw = r.ReadInt32(), mh = r.ReadInt32(); middle = new(mx, my, w - mx - mw, h - my - mh); }
                            if ((has & 2) != 0) pivot = new(r.ReadInt32(), r.ReadInt32());
                            Slices.Add(new(name, from, x, y, w, h, middle, pivot));
                        }
                        break;
                    }
                    case 0x2023:
                    {
                        int id = r.ReadInt32(); uint has = r.ReadUInt32(), n = r.ReadUInt32(); int w = r.ReadUInt16(), h = r.ReadUInt16(); r.ReadBytes(16); Text(); if ((has & 1) != 0) r.ReadBytes(8);
                        if ((has & 2) != 0) { int length = r.ReadInt32(); sets[id] = new(w, h, Pixels(Inflate(r.ReadBytes(length)), w * h * (int)n)); }
                        break;
                    }
                }
                r.BaseStream.Position = at + size;
            }
            r.BaseStream.Position = start + bytes;
        }
        for (int f = 0; f < frames; ++f)
        {
            uint[] color = new uint[Width * Height]; uint[]? normal = null, glow = null;
            foreach (var cel in cels[f].OrderBy(c => c.Layer + c.Z).ThenBy(c => c.Z))
            {
                if (cel.Layer >= layers.Count || !layers[cel.Layer].Shown) continue; var layer = layers[cel.Layer];
                Put(layer.Kind == 'n' ? normal ??= new uint[color.Length] : layer.Kind == 'g' ? glow ??= new uint[color.Length] : color, cel, layer.Blend, layer.Opacity * cel.Opacity);
            }
            Color.Add(color); if (normal != null || Normal.Count > 0) { while (Normal.Count < f) Normal.Add(new uint[color.Length]); Normal.Add(normal ?? new uint[color.Length]); }
            if (glow != null || Glow.Count > 0) { while (Glow.Count < f) Glow.Add(new uint[color.Length]); Glow.Add(glow ?? new uint[color.Length]); }
        }
    }

    static byte[] Inflate(byte[] packed) { using var z = new ZLibStream(new MemoryStream(packed), CompressionMode.Decompress); var o = new MemoryStream(); z.CopyTo(o); return o.ToArray(); }
    uint[] Pixels(byte[] raw, int count)
    {
        var p = new uint[count];
        for (int i = 0; i < count && (i + 1) * depth <= raw.Length; ++i)
            p[i] = depth switch { 4 => BitConverter.ToUInt32(raw, i * 4), 2 => raw[i * 2] * 0x010101u | (uint)raw[i * 2 + 1] << 24, _ => raw[i] == clear ? 0 : palette[raw[i]] };
        return p;
    }
    Cel? ReadCel(BinaryReader r, long end, int frame)
    {
        int layer = r.ReadUInt16(), x = r.ReadInt16(), y = r.ReadInt16(); float opacity = r.ReadByte() / 255f; int type = r.ReadUInt16(), z = r.ReadInt16(); r.ReadBytes(5);
        if (type == 1) { int from = r.ReadUInt16(); return from < frame && cels[from].Find(c => c.Layer == layer) is { } same ? same with { X = x, Y = y, Opacity = opacity, Z = z } : null; }
        int w = r.ReadUInt16(), h = r.ReadUInt16();
        if (type != 3) { var raw = r.ReadBytes((int)(end - r.BaseStream.Position)); return new(layer, x, y, opacity, z, w, h, Pixels(type == 2 ? Inflate(raw) : raw, w * h)); }
        int bits = r.ReadUInt16(); uint id = r.ReadUInt32(), flipX = r.ReadUInt32(), flipY = r.ReadUInt32(), turn = r.ReadUInt32(); r.ReadBytes(10);
        var tiles = Inflate(r.ReadBytes((int)(end - r.BaseStream.Position))); if (layer >= layers.Count || !sets.TryGetValue(layers[layer].Tiles, out var set)) return null;
        var p = new uint[w * set.W * h * set.H];
        for (int ty = 0; ty < h; ++ty) for (int tx = 0; tx < w; ++tx)
        {
            uint v = BitConverter.ToUInt32(tiles, (ty * w + tx) * (bits / 8)); int tile = (int)(v & id);
            for (int j = 0; j < set.H; ++j) for (int i = 0; i < set.W; ++i)
            {
                int u = (v & turn) != 0 ? j : i, t = (v & turn) != 0 ? i : j; if ((v & flipX) != 0) u = set.W - 1 - u; if ((v & flipY) != 0) t = set.H - 1 - t;
                int from = tile * set.W * set.H + t * set.W + u; p[(ty * set.H + j) * w * set.W + tx * set.W + i] = from >= 0 && from < set.Pixels.Length ? set.Pixels[from] : 0;
            }
        }
        return new(layer, x, y, opacity, z, w * set.W, h * set.H, p);
    }

    void Put(uint[] onto, Cel c, int blend, float opacity)
    {
        for (int j = Math.Max(0, -c.Y); j < Math.Min(c.H, Height - c.Y); ++j) for (int i = Math.Max(0, -c.X); i < Math.Min(c.W, Width - c.X); ++i)
        {
            uint s = c.Pixels[j * c.W + i]; if (s >> 24 == 0) continue; ref uint d = ref onto[(j + c.Y) * Width + i + c.X];
            if (blend == 0 && s >> 24 == 255 && opacity >= 1) { d = s; continue; }
            Vector4 a = Of(d), b = Of(s); float bs = b.W * opacity, all = bs + a.W - bs * a.W; if (all <= 0) continue;
            Vector3 under = new(a.X, a.Y, a.Z), over = new(b.X, b.Y, b.Z), mixed = blend == 0 ? over : Vector3.Lerp(over, Mix(blend, under, over), a.W), o = Vector3.Lerp(under, mixed, bs / all);
            d = Byte(o.X) | Byte(o.Y) << 8 | Byte(o.Z) << 16 | Byte(all) << 24;
        }
    }
    static Vector4 Of(uint c) => new Vector4(c & 255, c >> 8 & 255, c >> 16 & 255, c >> 24) / 255;
    static uint Byte(float v) => (uint)(Math.Clamp(v, 0, 1) * 255 + .5f);
    static Vector3 Mix(int mode, Vector3 b, Vector3 s)
    {
        static float Lum(Vector3 c) => c.X * .3f + c.Y * .59f + c.Z * .11f;
        static float Sat(Vector3 c) => MathF.Max(c.X, MathF.Max(c.Y, c.Z)) - MathF.Min(c.X, MathF.Min(c.Y, c.Z));
        static Vector3 WithLum(Vector3 c, float l)
        {
            c += new Vector3(l - Lum(c)); float low = MathF.Min(c.X, MathF.Min(c.Y, c.Z)), high = MathF.Max(c.X, MathF.Max(c.Y, c.Z)); var g = new Vector3(l);
            if (low < 0) c = g + (c - g) * l / (l - low); if (high > 1) c = g + (c - g) * (1 - l) / (high - l); return c;
        }
        static Vector3 WithSat(Vector3 c, float s) { float low = MathF.Min(c.X, MathF.Min(c.Y, c.Z)), wide = Sat(c); return wide <= 0 ? default : (c - new Vector3(low)) * s / wide; }
        switch (mode) { case 12: return WithLum(WithSat(s, Sat(b)), Lum(b)); case 13: return WithLum(WithSat(b, Sat(s)), Lum(b)); case 14: return WithLum(s, Lum(b)); case 15: return WithLum(b, Lum(s)); }
        float One(float b, float s) => mode switch
        {
            1 => b * s, 2 => b + s - b * s, 3 => Hard(s, b), 4 => MathF.Min(b, s), 5 => MathF.Max(b, s),
            6 => b <= 0 ? 0 : b >= 1 - s ? 1 : b / (1 - s), 7 => b >= 1 ? 1 : 1 - b >= s ? 0 : 1 - (1 - b) / s, 8 => Hard(b, s),
            9 => s <= .5f ? b - (1 - 2 * s) * b * (1 - b) : b + (2 * s - 1) * ((b <= .25f ? ((16 * b - 12) * b + 4) * b : MathF.Sqrt(b)) - b),
            10 => MathF.Abs(b - s), 11 => b + s - 2 * b * s, 16 => MathF.Min(1, b + s), 17 => MathF.Max(0, b - s), 18 => b <= 0 ? 0 : b >= s ? 1 : b / s, _ => s
        };
        static float Hard(float b, float s) => s <= .5f ? b * 2 * s : b + (2 * s - 1) - b * (2 * s - 1);
        return new(One(b.X, s.X), One(b.Y, s.Y), One(b.Z, s.Z));
    }
}

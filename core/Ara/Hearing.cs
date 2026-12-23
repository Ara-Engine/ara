namespace Ara;

/// <summary>What a game sounds like, for those who cannot listen: "ara hear GAME out.wav" writes the sound, a picture of it, and says what was played when and how loud.</summary>
static class Hearing
{
    sealed class Part { public required string Name; public required Bus Bus; public bool Loop; public readonly List<Beat> Times = []; }
    sealed record Beat(float From, float Gain, float? Away, float Side, uint Voice) { public float To, Loudest = Gain; }
    static List<Part>? parts; static float Now => (float)Time.Now;

    /// <summary>A voice begins.</summary>
    internal static void Saw(in AraVoice v, uint voice)
    {
        if (parts == null || v.gain <= 0 && v.loop == 0) return; uint id = v.sound; var name = Sound.NameOf(id); var bus = (Bus)v.bus; bool loop = v.loop != 0;
        var part = parts.Find(p => p.Name == name && p.Bus == bus && p.Loop == loop); if (part == null) parts.Add(part = new() { Name = name, Bus = bus, Loop = loop });
        float length = Native.ara_sound_length(id) / MathF.Max(.05f, v.pitch); float? away = null; float side = 0;
        if (v.spatial != 0) { var d = Vector3.Transform(v.position - Audio.Ears, Quaternion.Conjugate(Camera.Eye.turn)); away = d.Length(); side = d.Length() < .5f ? 0 : d.X / d.Length(); }
        part.Times.Add(new(Now, v.gain, away, side, voice) { To = loop ? float.MaxValue : Now + length });
    }

    /// <summary>The game turns a voice up or down.</summary>
    internal static void Turned(uint voice, float gain)
    {
        if (parts == null) return;
        foreach (var p in parts) foreach (var t in p.Times) if (t.Voice == voice) t.Loudest = MathF.Max(t.Loudest, gain);
    }

    /// <summary>Let the game go on for some seconds without drawing it, and listen.</summary>
    internal static int Run(string path, float seconds)
    {
        path = Path.GetFullPath(path); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        const int rate = 48000; int ticks = (int)MathF.Round(seconds / Time.Step); var mix = new List<float>(ticks * rate / 30); var groups = Enum.GetValues<Bus>(); var loud = groups.Select(_ => new float[ticks]).ToArray(); float held = 0; int most = 0, silent = 0;
        float began = Now; void Ended() { foreach (var p in parts!) if (p.Loop) foreach (var t in p.Times) if (t.To == float.MaxValue && Native.ara_voice_active(t.Voice) == 0) t.To = Now; }
        Ended(); foreach (var p in parts!) p.Times.RemoveAll(t => t.To <= began); parts.RemoveAll(p => p.Times.Count == 0);
        for (int i = 0; i < ticks && !App.Ended; ++i)
        {
            App.Simulate(Time.Step); if (i % 6 == 0) Ended(); mix.AddRange(Audio.Render(Time.Step));
            foreach (var b in groups) loud[(int)b][i] = Audio.Level(b).Now; var all = Audio.Level(); held = MathF.Max(held, all.Limited); most = Math.Max(most, all.Voices); silent = Math.Max(silent, all.Voices - all.Heard);
        }
        float whole = Audio.Level().LufsWhole, peak = 0; int top = 0; for (int i = 0; i < mix.Count; ++i) if (MathF.Abs(mix[i]) > peak) { peak = MathF.Abs(mix[i]); top = i; }
        var pcm = new short[mix.Count]; for (int i = 0; i < pcm.Length; ++i) pcm[i] = (short)(Math.Clamp(mix[i], -1, 1) * 32767); Audio.WriteWav(path, pcm, 2, rate);

        // ---- in words
        string Db(float v) => v < -90 ? "silent" : $"{v:0} dB"; float length = mix.Count / 2f / rate; var log = new System.Text.StringBuilder();
        log.Append($"{length:0.0} s of sound. {(peak < 1e-4f ? "It is silent" : $"Loudness {whole:0.0} LUFS (games aim at -23 to -16), loudest {20 * MathF.Log10(peak):0.0} dB at {began + top / 2f / rate:0.00} s")}, {(held > 6 ? $"the limiter held back up to {held:0} dB: something is too loud" : held > 1 ? $"the limiter took {held:0} dB off the loudest moments" : "nothing too loud")}. Up to {most} voices{(silent > 0 ? $", {silent} of them too far or too quiet to hear" : "")}\n");
        log.Append("Groups, average and loudest:"); foreach (var b in groups) if (b != Bus.Master && loud[(int)b].Any(v => v > -90)) log.Append($"  {b} {Db(Mean(loud[(int)b]))}, {Db(loud[(int)b].Max())}"); log.Append('\n');
        foreach (var (a, b) in Quiet(loud[0])) log.Append($"Silence from {began + a:0.0} to {began + b:0.0} s\n");
        foreach (var p in parts!.OrderBy(p => p.Times[0].From))
        {
            var t = p.Times; var first = t[0]; string where = first.Away is { } m ? $", {m:0} m {(MathF.Abs(first.Side) < .3f ? "away" : first.Side < 0 ? "to the left" : "to the right")}" : "";
            log.Append($"  {(p.Loop ? (first.From < began ? "all the time, a loop" : $"from {first.From:0.00}, a loop") + (t.Max(b => b.To) is var last && last < Now ? $" until {last:0.00}" : "") + (t.Count > 1 ? $", {t.Count} of them" : "") : t.Count == 1 ? $"{first.From:0.00}" : $"{string.Join(' ', t.Take(8).Select(x => $"{x.From:0.00}"))}{(t.Count > 8 ? $" … {t[^1].From:0.00}, {t.Count} times" : "")}")}  {p.Name}  ({p.Bus}, {(t.Max(b => b.Loudest) is var top2 && top2 <= first.Gain * 1.05f ? first.Gain == 0 ? "never turned up" : $"gain {first.Gain:0.##}" : first.Gain == 0 ? $"fades in, up to gain {top2:0.##}" : $"gain {first.Gain:0.##}, up to {top2:0.##}")}{where})\n");
        }
        if (parts!.Count == 0) log.Append("  No sound was started\n"); Log.Info(log.ToString().TrimEnd());

        // ---- as a picture
        var picture = Path.ChangeExtension(path, ".png"); var page = new Page { Title = $"{Path.GetFileNameWithoutExtension(path)}   {length:0.0} s   {(peak < 1e-4f ? "silent" : $"{whole:0.0} LUFS")}", Parts = [.. parts.OrderBy(p => p.Bus).ThenBy(p => p.Times[0].From)], Loud = loud, Tones = Tones(mix, length), Length = length, Began = began }; parts = null;
        World.Clear(); Subtitles.Clear(); Audio.StopAll(); Ui.Theme = new(); var n = World.Spawn("Sound"); n.Add<Camera>(c => c.Priority = int.MaxValue); n.Add(page); Dialogue.Fresh(); World.StartPending(); Time.Scale = 1; App.Simulate(Time.Step * 3, true);
        if (!App.Save(picture)) return 1; Log.Info($"Saved {path} and {picture}"); return 0;
    }
    internal static void Listen() => parts = [];
    static float Mean(float[] db) { double sum = 0; int n = 0; foreach (float v in db) if (v > -90) { sum += Math.Pow(10, v / 10); ++n; } return n == 0 ? -100 : 10 * MathF.Log10((float)(sum / db.Length)); }
    static IEnumerable<(float, float)> Quiet(float[] db)
    {
        int from = -1; for (int i = 0; i <= db.Length; ++i) if (i < db.Length && db[i] < -66) { if (from < 0) from = i; } else { if (from >= 0 && i - from > 60) yield return (from * Time.Step, i * Time.Step); from = -1; }
    }

    // ---- which tones when
    const int Columns = 1200, Rows = 256;
    /// <summary>Time to the right, low tones at the bottom, bright is loud.</summary>
    static Texture Tones(List<float> mix, float length)
    {
        const int n = 4096; var data = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(mix); var window = new float[n]; for (int i = 0; i < n; ++i) window[i] = .5f - .5f * MathF.Cos(MathF.Tau * i / n);
        var pixels = new uint[Columns * Rows]; var re = new float[n]; var im = new float[n]; int frames = data.Length / 2;
        for (int x = 0; x < Columns; ++x)
        {
            int at = (int)((long)frames * x / Columns) - n / 2; for (int i = 0; i < n; ++i) { int k = at + i; re[i] = k >= 0 && k < frames ? (data[k * 2] + data[k * 2 + 1]) * .5f * window[i] : 0; im[i] = 0; } Fourier(re, im);
            for (int y = 0; y < Rows; ++y)
            {
                float lo = Hz((Rows - 1 - y) / (float)Rows) * n / 48000, hi = MathF.Max(lo + 1, Hz((Rows - y) / (float)Rows) * n / 48000), top = 0; for (int b = (int)lo; b < hi && b < n / 2; ++b) top = MathF.Max(top, re[b] * re[b] + im[b] * im[b]);
                float v = Maths.Clamp01((10 * MathF.Log10(top / (n * n / 16f) + 1e-12f) + 90) / 80); // -90 dB is black, -10 white
                var c = v < .5f ? Color.Mix("#0b0c10", "#7a2f6f", v * 2) : Color.Mix("#7a2f6f", "#ffe9a8", v * 2 - 1); pixels[y * Columns + x] = 0xff000000 | (uint)(c.B * 255) << 16 | (uint)(c.G * 255) << 8 | (uint)(c.R * 255);
            }
        }
        return Texture.Create(Columns, Rows, pixels, mips: false);
    }
    /// <summary>40 Hz at the bottom, 16 kHz at the top.</summary>
    static float Hz(float up) => 40 * MathF.Pow(400, up);
    static void Fourier(float[] re, float[] im)
    {
        int n = re.Length; for (int i = 1, j = 0; i < n; ++i) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); } }
        for (int len = 2; len <= n; len <<= 1)
        {
            float a = -MathF.Tau / len, cr = MathF.Cos(a), ci = MathF.Sin(a);
            for (int i = 0; i < n; i += len)
            {
                float wr = 1, wi = 0; for (int k = i, m = i + len / 2; k < i + len / 2; ++k, ++m)
                {
                    float r = re[m] * wr - im[m] * wi, q = re[m] * wi + im[m] * wr; re[m] = re[k] - r; im[m] = im[k] - q; re[k] += r; im[k] += q; (wr, wi) = (wr * cr - wi * ci, wr * ci + wi * cr);
                }
            }
        }
    }

    sealed class Page : Component
    {
        public string Title = ""; public List<Part> Parts = []; public float[][] Loud = []; public Texture Tones = null!; public float Length, Began;
        static readonly Color[] inks = ["#ffffff", "#ffb13d", "#b08cff", "#5fd38d", "#4fb4e8", "#e8e2a0", "#ff7a6b"];
        public override void Draw()
        {
            var all = Ui.Screen; Ui.Box(all, "#14151a"); all = all.Shrink(28, 20); Ui.Text(Title, all.CutTop(44), 28, "#ffffff", font: Font.Strong);
            const float side = 330; var plot = all; plot.CutLeft(side); float X(float t) => plot.X + plot.W * Maths.Clamp01((t - Began) / Length);
            // which tones
            var top = all.CutTop(300, 12); var tones = top; tones.CutLeft(side); Ui.Image(tones, Tones); foreach (var hz in (ReadOnlySpan<int>)[100, 1000, 10000]) { float y = tones.Bottom - tones.H * MathF.Log(hz / 40f) / MathF.Log(400); Ui.Text(hz < 1000 ? $"{hz} Hz" : $"{hz / 1000} kHz", tones.X - 10, y - 10, 16, "#9aa0ab", Align.Right); Ui.Box(new(tones.X - 6, y - .5f, 6, 1), "#9aa0ab"); }
            Ui.Text("Tones", top.X, top.Y, 20, "#9aa0ab");
            // how loud each group is, -60 to 0 dB
            var mid = all.CutTop(170, 12); var chart = mid; chart.CutLeft(side); Ui.Box(chart, "#0b0c10"); Ui.Text("Loudness", mid.X, mid.Y, 20, "#9aa0ab"); int row = 0;
            foreach (int db in (ReadOnlySpan<int>)[-20, -40]) { float y = chart.Y - chart.H * db / 60f; Ui.Box(new(chart.X, y, chart.W, 1), "#2a2c34"); Ui.Text($"{db} dB", chart.X - 10, y - 10, 16, "#9aa0ab", Align.Right); }
            for (int b = Loud.Length - 1; b >= 0; --b)
            {
                if (!Loud[b].Any(v => v > -60)) continue; Ui.Text(b == 0 ? "All" : ((Bus)b).ToString(), mid.X, mid.Y + 28 + row++ * 20, 16, inks[b], font: Font.Medium); var line = new List<Vector2>(); int step = Math.Max(1, Loud[b].Length / 500);
                for (int i = 0; i + step <= Loud[b].Length; i += step) { float v = 0; for (int k = 0; k < 6; ++k) v += Loud[b][Math.Max(0, i - k * step / 2)] / 6; line.Add(new(X(Began + i * Time.Step), chart.Y + chart.H * Maths.Clamp01(-v / 60))); } Ui.Lines(line, inks[b], b == 0 ? 1.5f : 2.5f);
            }
            // what was played
            var low = all.CutTop(all.H - 34); float high = Math.Clamp(low.H / Math.Max(1, Parts.Count), 13, 26); int fits = (int)(low.H / high); using (Ui.Clip(low)) for (int i = 0; i < Parts.Count && i < fits; ++i)
            {
                var p = Parts[i]; var ink = inks[(int)p.Bus]; float y = low.Y + i * high; if (i == fits - 1 && Parts.Count > fits) { Ui.Text($"and {Parts.Count - fits + 1} more", low.X, y, high * .62f, "#9aa0ab"); break; }
                Ui.Text((p.Times.Count > 1 ? $"{p.Times.Count} × " : "") + p.Name, new Rect(low.X, y, side - 14, high), high * .62f, "#d8dbe2"); Ui.Box(new(plot.X, y + high - 1, plot.W, 1), "#1e2027");
                foreach (var t in p.Times) { float a = X(t.From), b = X(MathF.Min(t.To, Began + Length)); Ui.Box(new(a, y + 3, MathF.Max(3, b - a), high - 7), ink.Fade(.35f), 3); Ui.Box(new(a, y + 2, 3, high - 5), ink, 1); }
            }
            var ruler = all.CutTop(34); float every = Length <= 6 ? .5f : Length <= 14 ? 1 : Length <= 40 ? 5 : 10; for (float t = MathF.Ceiling(Began / every) * every; t <= Began + Length + .01f; t += every) { Ui.Box(new(X(t), ruler.Y + 2, 1, 7), "#9aa0ab"); Ui.Text($"{t:0.#}", X(t), ruler.Y + 10, 16, "#9aa0ab", Align.Center); }
        }
    }
}

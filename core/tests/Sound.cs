using System.Numerics;
using Ara;

/// <summary>Nobody listens while tests run, so they measure: how strong a tone is, when something begins, how long a room rings.</summary>
static class Hear
{
    public const int Rate = 48000;
    public static float Db(double x) => 20 * MathF.Log10(MathF.Max(1e-7f, (float)x));
    /// <summary>Strength of one tone in one ear, in dB. A sine from -1 to 1 is 0.</summary>
    public static float Tone(float[] mix, float hz, float from = 0, float to = 1e9f, int ear = 0)
    {
        int a = (int)(from * Rate), n = (int)Math.Min(mix.Length / 2 - a, (to - from) * Rate); double re = 0, im = 0, sum = 0;
        for (int i = 0; i < n; ++i) { double w = .5 - .5 * Math.Cos(Math.Tau * i / n), p = Math.Tau * hz * i / Rate; re += mix[(a + i) * 2 + ear] * w * Math.Cos(p); im += mix[(a + i) * 2 + ear] * w * Math.Sin(p); sum += w; }
        return Db(2 * Math.Sqrt(re * re + im * im) / sum);
    }
    public static float Rms(float[] mix, float from = 0, float to = 1e9f)
    {
        int a = (int)(from * Rate) * 2, b = (int)Math.Min(mix.Length, to * Rate * 2); double sum = 0; for (int i = a; i < b; ++i) sum += mix[i] * mix[i]; return Db(Math.Sqrt(sum / Math.Max(1, b - a)));
    }
    public static float Peak(float[] mix) => mix.Max(MathF.Abs);
    /// <summary>Loudest jump between two samples in a row: a click, when nothing else is that sharp.</summary>
    public static float Click(float[] mix) { float top = 0; for (int i = 2; i < mix.Length; ++i) top = MathF.Max(top, MathF.Abs(mix[i] - mix[i - 2])); return top; }
    /// <summary>The sample at which something is first louder than this.</summary>
    public static int Begins(float[] mix, float over = .01f) { for (int i = 0; i < mix.Length; ++i) if (MathF.Abs(mix[i]) > over) return i / 2; return -1; }
    public static Sound Sine(float hz, float loud = .25f, float seconds = 1) => Sound.Make(seconds, t => MathF.Sin(MathF.Tau * hz * t) * loud);
    /// <summary>Several tones at once in a loop, so that one measurement shows the whole curve of a filter.</summary>
    public static Sound Tones(float loud, params float[] hz) => Sound.Make(1, t => hz.Sum(f => MathF.Sin(MathF.Tau * f * t + f)) * loud);
    /// <summary>No room and nobody who turns things down: just what is under test.</summary>
    public static void Bare() { Audio.Room(0, 0); Audio.Comfort = Comfort.Full; Audio.Render(.6f); while (Audio.Level().Lowered > .01f) Audio.Render(1); }
    public static void Say(string what) => Console.WriteLine("        " + what);
}

static class AudioTests
{
    static float[] Through(Effects e, Sound s, float seconds = 1.5f)
    {
        var v = s.Play(1, 1, Bus.Effects, true); v.Effects = e; Audio.Render(.5f); var mix = Audio.Render(seconds); v.Stop(.01f); Audio.Render(.3f); return mix;
    }
    [Test] static void FiltersTakeAwayWhatTheySay()
    {
        Hear.Bare(); float[] tones = [60, 220, 1000, 4000, 12000]; var s = Hear.Tones(.08f, tones); var flat = Through(new(), s); float[] Curve(Effects e) { var m = Through(e, s); return [.. tones.Select(f => Hear.Tone(m, f, 0, 1) - Hear.Tone(flat, f, 0, 1))]; }
        string Show(float[] c) => string.Join(" ", c.Select(x => $"{x,6:0.0}"));
        float[] low = Curve(new() { LowPass = 1000 }), high = Curve(new() { HighPass = 1000 }), bass = Curve(new() { Bass = 9 }), middle = Curve(new() { Middle = -9 }), treble = Curve(new() { Treble = 9 });
        Hear.Say($"Hz          60    220   1000   4000  12000"); Hear.Say($"low pass  {Show(low)}"); Hear.Say($"high pass {Show(high)}"); Hear.Say($"bass +9   {Show(bass)}"); Hear.Say($"middle -9 {Show(middle)}"); Hear.Say($"treble +9 {Show(treble)}");
        Check.That(MathF.Abs(low[2] + 3) < .3f && low[3] is > -27 and < -23 && low[4] < -40 && MathF.Abs(low[0]) < .2f, $"Low pass at 1000 Hz: {Show(low)} dB");
        Check.That(MathF.Abs(high[2] + 3) < .3f && high[1] is > -29 and < -24 && MathF.Abs(high[4]) < .3f, $"High pass at 1000 Hz: {Show(high)} dB");
        Check.That(MathF.Abs(bass[0] - 9) < 1 && MathF.Abs(bass[4]) < .3f && MathF.Abs(middle[2] + 9) < .6f && MathF.Abs(middle[4]) < .8f && MathF.Abs(treble[4] - 9) < 1 && MathF.Abs(treble[0]) < .3f, "The equalizer changes its own band and leaves the others");
    }
    [Test] static void SqueezeBringsLoudAndQuietTogether()
    {
        Hear.Bare(); float Out(float loud) => Hear.Tone(Through(new() { Squeeze = 1 }, Hear.Sine(440, loud)), 440);
        float quiet = Out(.01f), loud = Out(.8f); Hear.Say($"38 dB apart go in, {loud - quiet:0.0} dB apart come out");
        Check.That(loud - quiet is > 10 and < 26, $"Quiet {quiet:0.0} dB, loud {loud:0.0} dB");
    }
    [Test] static void DriveAddsOddOvertonesAndNoFalseTones()
    {
        Hear.Bare(); var m = Through(new() { Drive = .5f }, Hear.Sine(5000, .5f)); float own = Hear.Tone(m, 5000), third = Hear.Tone(m, 15000), folded = Hear.Tone(m, 48000 - 35000); // the seventh overtone would fold back to 13 kHz
        Hear.Say($"5 kHz {own:0.0} dB, its third overtone {third:0.0} dB, the seventh folded to 13 kHz {folded:0.0} dB"); Check.That(third > own - 24 && folded < own - 32, "Distortion must be warm, not harsh");
    }
    [Test] static void PitchMovesAndKeepsTheLength()
    {
        Hear.Bare(); var up = Through(new() { Pitch = 12 }, Hear.Sine(440)); var down = Through(new() { Pitch = -5 }, Hear.Sine(440)); float low = 440 * MathF.Pow(2, -5 / 12f);
        Hear.Say($"+12: 880 Hz {Hear.Tone(up, 880):0.0} dB, 440 Hz {Hear.Tone(up, 440):0.0} dB; -5: {low:0} Hz {Hear.Tone(down, low):0.0} dB, 440 Hz {Hear.Tone(down, 440):0.0} dB; sharpest step {Hear.Click(down):0.000}");
        Check.That(Hear.Tone(up, 880) > -14 && Hear.Tone(up, 440) < -45 && Hear.Tone(down, low) > -14 && Hear.Tone(down, 440) < -40, "An octave up and a fourth down"); Check.That(Hear.Click(down) < .02f, "No clicks where it splices");
    }
    [Test] static void EchoRepeatsOnTime()
    {
        Hear.Bare(); var v = Sound.Make(.004f, t => MathF.Sin(MathF.Tau * 1000 * t) * .5f).Play(1, 1, Bus.Effects); v.Effects = new() { Echo = .5f, EchoTime = .25f, EchoRepeat = .5f }; var m = Audio.Render(1.2f);
        float[] at = [.25f, .5f, .75f]; var heard = at.Select(t => Hear.Peak(m[((int)(t * 48000) * 2)..((int)((t + .008f) * 48000) * 2)])).ToArray(); float between = Hear.Peak(m[((int)(.3f * 48000) * 2)..((int)(.49f * 48000) * 2)]);
        Hear.Say($"Repeats at .25 .5 .75 s: {string.Join(" ", heard.Select(h => $"{Hear.Db(h):0.0}"))} dB, between them {Hear.Db(between):0.0} dB"); Check.That(heard[0] > .1f && heard[1] < heard[0] && heard[2] < heard[1] && heard[2] > .005f && between < .001f, "Three repeats, each quieter");
    }
    [Test] static void RoomsRingAsLongAsTheyShould()
    {
        Audio.Comfort = Comfort.Full; var click = Sound.Make(.05f, t => (Random.Shared.NextSingle() * 2 - 1) * .5f);
        foreach (var (size, name) in ((float, string)[])[(.25f, "room"), (.6f, "hall"), (.9f, "cathedral")])
        {
            Audio.Room(size, 1, .3f); float should = .35f * MathF.Exp(2.9f * size); Audio.Render(1); var from = new Vector3(0, 0, 1); click.Play(from, 1, 1, 60); var m = Audio.Render(should * .9f + .4f);
            // Schroeder: the energy that is still to come, backwards. From -5 to -35 dB, doubled.
            var left = new double[m.Length / 2 + 1]; for (int i = m.Length / 2 - 1; i >= 0; --i) left[i] = left[i + 1] + m[i * 2] * m[i * 2] + m[i * 2 + 1] * m[i * 2 + 1]; int start = (int)(.06f * 48000); double whole = left[start]; float At(float db) { for (int i = start; i < left.Length; ++i) if (left[i] < whole * Math.Pow(10, db / 10)) return i / 48000f; return 99; }
            float rings = (At(-25) - At(-5)) * 3, both = 0, l = 0, r = 0; for (int i = start; i < m.Length / 2; ++i) { both += m[i * 2] * m[i * 2 + 1]; l += m[i * 2] * m[i * 2]; r += m[i * 2 + 1] * m[i * 2 + 1]; }
            Hear.Say($"{name}: asked for {should:0.00} s, rings {rings:0.00} s, the ears share {both / MathF.Sqrt(l * r):0.00}, answer {Hear.Rms(m, .06f, .5f):0.0} dB after a click of {Hear.Rms(m, 0, .05f):0.0} dB");
            Check.That(rings > should * .7f && rings < should * 1.25f, $"The {name} rings {rings:0.00} s instead of {should:0.00} s"); Check.That(MathF.Abs(both / MathF.Sqrt(l * r)) < .35f, "It must surround the listener");
        }
    }
    [Test] static void NothingClipsAndLongLoudnessIsTurnedDown()
    {
        Hear.Bare(); var noise = Sound.Make(1, t => MathF.Sin(MathF.Tau * 90 * t) * .6f + MathF.Sin(MathF.Tau * 2500 * t) * .4f); for (int i = 0; i < 12; ++i) noise.Play(1, 1, Bus.Effects, true);
        var full = Audio.Render(1); Hear.Say($"Twelve full tones at once: peak {Hear.Db(Hear.Peak(full)):0.00} dB, turned down by {Audio.Level().Limited:0.0} dB"); Check.That(Hear.Peak(full) <= .892f, "Nothing may pass the ceiling");
        Audio.Comfort = Comfort.Comfortable; Audio.Render(8); var level = Audio.Level(); Hear.Say($"After 8 s: {level.LufsRecent:0.0} LUFS, {level.Lowered:0.0} dB taken off"); Check.That(level.LufsRecent < -13, $"It must not stay at {level.LufsRecent:0.0} LUFS"); Audio.StopAll(.01f);
    }
    [Test] static void MusicMakesRoomForVoices()
    {
        Hear.Bare(); World.Camera(new(0, 1, -5), default); App.Simulate(.05f); var music = Hear.Sine(300, .2f).Play(1, 1, Bus.Music, true); Audio.Render(1); float before = Hear.Tone(Audio.Render(.5f), 300);
        var word = Hear.Sine(1100, .25f).Play(1, 1, Bus.Voices, true); Audio.Render(.5f); float under = Hear.Tone(Audio.Render(.5f), 300); word.Stop(); Audio.Render(3); float after = Hear.Tone(Audio.Render(.5f), 300); music.Stop();
        Hear.Say($"Music {before:0.0} dB, under a voice {under:0.0} dB, afterwards {after:0.0} dB"); Check.That(before - under is > 7 and < 10 && MathF.Abs(after - before) < .3f, "Down by 9 dB and back");
    }
    [Test] static void WallsMuffle()
    {
        World.Camera(new(0, 1.6f, 0), new(0, 1.6f, 10)); World.Ground(60, Surfaces.Concrete()); var s = Hear.Tones(.1f, 200, 4000); App.Simulate(.1f); Hear.Bare();
        (float low, float high, float behind) Heard() { var v = s.Play(new Vector3(0, 1.6f, 8), 1, 1, 80, Bus.Effects, 4); App.Simulate(.3f); Audio.Render(.3f); App.Simulate(.1f); var m = Audio.Render(.5f); float b = v.Behind; v.Stop(); Audio.Render(.2f); return (Hear.Tone(m, 200), Hear.Tone(m, 4000), b); }
        var open = Heard(); var wall = World.Box(new(0, 5, 4), new(30, 20, .4f), Surfaces.Concrete()); App.Simulate(.1f); var shut = Heard(); wall.Destroy(); World.Box(new(0, 1.5f, 4), new(1.4f, 3, .4f), Surfaces.Concrete()); App.Simulate(.1f); var post = Heard();
        Hear.Say($"200 Hz and 4 kHz: open {open.low:0.0} {open.high:0.0} dB, behind a wall {shut.low:0.0} {shut.high:0.0} dB, behind a pillar {post.low:0.0} {post.high:0.0} dB");
        Check.That(open.behind == 0 && shut.behind > .6f && post.behind > 0 && post.behind < shut.behind * .6f, $"In the way: {open.behind:0.00}, {shut.behind:0.00}, {post.behind:0.00}"); Check.That(open.high - shut.high > 12 && open.low - shut.low is > 2 and < 9, "A wall takes more of the treble than of the bass");
    }
    [Test] static void CavesRingAndFieldsDoNot()
    {
        World.Ground(200, Surfaces.Ground()); World.Camera(new(0, 1.6f, 0), new(0, 1.6f, 10)); App.Simulate(1); float field = Audio.Enclosed;
        var rock = Surfaces.Rock(); foreach (var (at, size) in ((Vector3, Vector3)[])[(new(0, 11, 0), new(26, 1, 26)), (new(0, -.4f, 0), new(26, 1, 26)), (new(12, 5, 0), new(1, 12, 26)), (new(-12, 5, 0), new(1, 12, 26)), (new(0, 5, 12), new(26, 12, 1)), (new(0, 5, -12), new(26, 12, 1))]) World.Box(at, size, rock);
        App.Simulate(2); float cave = Audio.Enclosed; Audio.Render(.8f); Hear.Sine(700, .5f, .1f).Play(new Vector3(0, 1.6f, 3), 1, 1, 80); var m = Audio.Render(1.5f); float ring = Hear.Rms(m, .4f, .6f), start = Hear.Rms(m, 0, .1f);
        Hear.Say($"Enclosed: field {field:0.00}, cave {cave:0.00}. Half a second after a call: {ring - start:0.0} dB"); Check.That(field < .05f && cave > .95f && ring - start > -34, "A cave answers");
    }
    [Test] static void UnderWaterItIsDull()
    {
        var sea = Weather.Clear; sea.Ocean = true; sea.SeaLevel = 0; sea.WaveHeight = .1f; sea.Sounds = 0; World.Weather = sea; var eye = World.Camera(new(0, 3, 0), new(0, 3, 10)); var s = Hear.Tones(.1f, 150, 5000); App.Simulate(.1f); Hear.Bare(); var v = s.Play(1, 1, Bus.Effects, true);
        App.Simulate(.4f); Audio.Render(.3f); var above = Audio.Render(.4f); eye.Node.Position = new(0, -4, 0); App.Simulate(.6f); Audio.Render(.3f); var under = Audio.Render(.4f); float weight = Mix.Underwater.Weight; eye.Node.Position = new(0, 3, 0); App.Simulate(.6f); Audio.Render(.3f); var back = Audio.Render(.4f); v.Stop();
        Hear.Say($"150 Hz and 5 kHz: above {Hear.Tone(above, 150):0.0} {Hear.Tone(above, 5000):0.0} dB, below {Hear.Tone(under, 150):0.0} {Hear.Tone(under, 5000):0.0} dB"); Check.That(weight == 1 && Hear.Tone(above, 5000) - Hear.Tone(under, 5000) > 30 && Hear.Tone(above, 150) - Hear.Tone(under, 150) < 6, "Only the bass gets through"); Check.That(MathF.Abs(Hear.Tone(back, 5000) - Hear.Tone(above, 5000)) < .5f, "Clear again above");
    }
    [Test] static void PausingHoldsVoicesWhereTheyAre()
    {
        Hear.Bare(); World.Camera(new(0, 1, -5), default); App.Simulate(.05f); var v = Sound.Make(1, t => MathF.Sin(MathF.Tau * (300 + 700 * t) * t) * .3f).Play(1, 1, Bus.Effects); Audio.Render(.3f);
        Mix.Paused.Blend(1, .1f); App.Simulate(.3f); Audio.Render(.1f); float quiet = Hear.Rms(Audio.Render(3)); bool held = v.Playing; Mix.Paused.Blend(0, .1f); App.Simulate(.3f); Audio.Render(.1f); float loud = Hear.Rms(Audio.Render(.3f)); Audio.Render(.6f);
        Hear.Say($"Paused for 3 s: {quiet:0.0} dB, going on: {loud:0.0} dB"); Check.That(held && quiet < -80 && loud > -25 && !v.Playing, "It waits, goes on and ends");
    }
    [Test] static void ManyOfOneSoundStayWithinItsLimit()
    {
        Hear.Bare(); var s = Hear.Sine(500, .1f); s.Copies = 4; var all = Enumerable.Range(0, 20).Select(i => s.Play(.5f + i * .01f, 1, Bus.Effects)).ToArray(); Audio.Render(.1f); int playing = all.Count(v => v.Playing); Check.That(playing == 4, $"{playing} of 20 play, 4 may");
        Check.That(all[^1].Playing, "The loudest stay"); Audio.StopAll(.01f); Audio.Render(.1f); var word = Hear.Sine(700, .02f).Play(1, 1, Bus.Voices, true); for (int i = 0; i < 600; ++i) Hear.Sine(200, .001f, .3f).Play(1, 1, Bus.Effects, true); Audio.Render(.1f); Check.That(word.Playing && Audio.Level().Heard <= 128, "A quiet word survives 600 loud loops");
    }
}

static class SongTests
{
    static string Beep(string name, float hz, int bars)
    {
        // A short tone on every beat at 120 a minute
        var data = new short[48000 / 2 * 4 * bars]; for (int i = 0; i < data.Length; ++i) { int k = i % 24000; if (k < 2400) data[i] = (short)(MathF.Sin(MathF.Tau * hz * k / 48000) * 9000); }
        var path = Path.Combine(App.DataRoot, name + ".wav"); Audio.WriteWav(path, data, 1, 48000); return path;
    }
    static float[] Play(float seconds) { var all = new List<float>(); for (float t = 0; t < seconds; t += .05f) { App.Simulate(.05f); all.AddRange(Audio.Render(.05f)); } return [.. all]; }
    [Test] static void SectionsChangeOnTheBarAndLayersStayInStep()
    {
        World.Camera(new(0, 1, -5), default); App.Simulate(.05f); Hear.Bare(); Audio.Duck(Bus.Music, Bus.Effects, 0);
        var song = new Song(120) { ["calm"] = [Beep("a", 400, 2)], ["fight"] = [Beep("a", 400, 2), Beep("b", 1700, 2)] }; song.Gain = 1; int beats = 0; song.Beats += _ => ++beats;
        song.Play("calm", 0); var first = Play(3.1f); int began = Hear.Begins(first); song.Go("fight"); var next = Play(3); song.Stop(.01f);
        // The bar is 2 seconds long, so the new layer has to come in at 4 seconds, to the sample.
        int at = -1; for (int i = 480; i < next.Length / 2 - 480; i += 1) if (MathF.Abs(next[i * 2] - 2 * MathF.Cos(MathF.Tau * 1700 / 48000) * next[(i - 1) * 2] + next[(i - 2) * 2]) > .02f) { at = i; break; }
        float bar = (first.Length / 2 + at - began) / 48000f; Hear.Say($"Asked at 3.1 s, came in {bar:0.0000} s after the start"); Check.That(MathF.Abs(bar - 4) < .0005f, $"The new layer came in at {bar:0.0000} s instead of 4"); Check.That(beats is >= 11 and <= 13, $"{beats} beats in 6 seconds");
    }
    [Test] static void IntensityBringsInTheLayersOfTheEngineSong()
    {
        World.Camera(new(0, 1, -5), default); App.Simulate(.05f); Hear.Bare(); var song = new Song(100) { ["quest"] = ["quest_pads", "quest_harp", "quest_strings", "quest_drums"] }; song.Intensity = 0; song.Play("quest", 0);
        var calm = Play(5); song.Intensity = 1; Play(3); var full = Play(5); song.Stop(.01f); Hear.Say($"Pads alone {Hear.Rms(calm):0.0} dB, all layers {Hear.Rms(full):0.0} dB"); Check.That(Hear.Rms(calm) > -50 && Hear.Rms(full) > Hear.Rms(calm) + 3, "More layers, more music");
    }
    [Test] static void ZonesCrossfade()
    {
        World.Camera(new(0, 1, 0), new(0, 1, 5)); AmbienceZone Zone(float x, float hz) => World.Spawn<AmbienceZone>(new(x, 0, 0), z => { z.Size = new(10, 10, 10); z.Blend = 10; z.Gain = 1; z.Sound = Hear.Sine(hz, .1f); }); var a = Zone(0, 300); var b = Zone(20, 900); App.Simulate(1); Hear.Bare();
        string Walk(float x, out float low, out float high) { Camera.Main!.Node.Position = new(x, 1, 0); App.Simulate(1.5f); Audio.Render(.5f); var m = Audio.Render(.3f); low = Hear.Tone(m, 300); high = Hear.Tone(m, 900); return $"{low:0} {high:0}"; }
        var here = Walk(0, out var l0, out var h0); var between = Walk(10, out var l1, out var h1); var there = Walk(20, out var l2, out var h2); Hear.Say($"First and second zone in dB: inside {here}, between {between}, in the other {there}"); Check.That(l0 > -24 && h0 < -60 && h2 > -24 && l2 < -60 && MathF.Abs(l1 - h1) < 6 && l1 is > -34 and < -20, "They cross over");
    }
}

static class SoundListTests
{
    [Test] static void EverySoundOfTheEngineIsInTheList()
    {
        var there = Assets.Files("engine/sounds", "*.ogg").Select(f => System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(f), @"_\d+$", "")).Distinct().Order(StringComparer.Ordinal);
        var told = File.ReadLines(Assets.Full("engine/sounds/sounds.txt")).Select(l => l.Split(" | ")[0]).Order(StringComparer.Ordinal); Check.That(there.SequenceEqual(told), $"core/sounds/sounds.txt does not say what these are, or they are gone: {string.Join(", ", there.Except(told).Concat(told.Except(there)))}");
    }
}

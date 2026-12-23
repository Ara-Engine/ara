using System.Numerics;
using Ara;

/// <summary>films/count.mp4 is made for this: four seconds with 25 pictures each. Seven fields at the top show the bits of the picture's number, and every second has a tone of its own.</summary>
static class FilmTests
{
    const string file = "films/count.mp4";
    /// <summary>The number in the picture on the window, which the film fills from left to right.</summary>
    static int Number()
    {
        var p = App.Pixels(out int w, out int h); float wide = MathF.Min(w, h * 224 / 126f), high = wide * 126 / 224; int n = 0;
        for (int b = 0; b < 7; ++b) { var c = p[(int)((h - high) / 2 + high * 45 / 126) * w + (int)((w - wide) / 2 + wide * (b * 32 + 16) / 224)]; if ((c >> 8 & 255) > 128) n |= 1 << b; }
        return n;
    }
    /// <summary>Run with the sound, as a device would pull it. draw: as a player has it, so the game can stand still.</summary>
    static float[] Run(float seconds, bool draw = false) { var all = new List<float>(); for (int i = 0; i < seconds * 60 - .01f; ++i) { App.Simulate(Time.Step, draw); all.AddRange(Audio.Render(Time.Step)); } return [.. all]; }

    [Test] static void AFilmFillsTheWindowPictureBySoundAndThenTheGameGoesOn()
    {
        World.Camera(new(0, 1, 0), new(0, 1, 5)); Hear.Bare(); int over = 0, ticks = 0; World.Spawn<Counting>(default, c => c.Each = () => ticks++); var film = Film.Show(file, () => over++);
        var mix = Run(1.5f, true); App.Simulate(Time.Step, true); int n = Number(); Hear.Say($"After {film.Time:0.000} s picture {n}"); Check.That(n == (int)(film.Time * 25 + .001f), $"At {film.Time:0.000} s it shows picture {n}");
        int change = Enumerable.Range(0, 1100).MinBy(i => MathF.Abs(Hear.Tone(mix, 400, .3f + i * .001f, .32f + i * .001f) - Hear.Tone(mix, 800, .3f + i * .001f, .32f + i * .001f))); float at = .31f + change * .001f;
        Hear.Say($"The tone changes at {at:0.000} s, {Hear.Tone(mix, 400, .2f, .9f):0.0} dB before"); Check.Near(at, 1, .03f, "The tone of the second second, in time,");
        Check.That(ticks == 0 && Film.Showing && over == 0, "The game waits while a film runs"); film.Time = 3.8f; Run(.8f, true); Check.That(over == 1 && !Film.Showing, "It ends once"); Check.That(ticks > 10, "Then the game goes on"); Check.That(!film.Alive, "And the film is gone");
        Film.Show("films/none.mp4", () => over++); App.Simulate(.1f, true); Check.That(over == 2 && !Film.Showing, "A missing film does not stop the game");
        Film.Show(file, () => over++); App.Simulate(.2f, true); Input.Script("Space@0, Space@.5"); App.Simulate(.3f, true); Check.That(over == 2, "One key only asks"); App.Simulate(.4f, true); Check.That(over == 3, "The second one skips");
    }
    [Test] static void AFilmOnAScreenLoopsJumpsAndWaits()
    {
        World.Camera(new(0, 1, 0), new(0, 1, 5)); Hear.Bare(); int ends = 0; var film = World.Spawn<Film>(new(0, 1, 3), f => { f.File = file; f.Loop = true; f.Range = 0; }); film.Ended += () => ends++; var show = World.Spawn<Whole>(default, w => w.Film = film);
        void At(float time) { App.Simulate(Time.Step, true); int n = Number(); Check.That(n == (int)(film.Time * 25 + .001f), $"At {film.Time:0.000} s of the film it shows picture {n}"); Check.Near(film.Time, time, .06f, "The film"); }
        Check.Near(film.Length, 4, .03f, "Its length"); Check.Near(film.Aspect, 224 / 126f, .01f, "Its shape"); At(0); film.Time = 3.2f; At(3.2f); var mix = Run(1.6f); At(.8f); Check.That(ends == 0, "A film that loops never ends");
        Check.That(Hear.Tone(mix, 1600, .1f, .6f) > -20 && Hear.Tone(mix, 400, 1, 1.5f) > -20 && Hear.Tone(mix, 1600, 1, 1.5f) < -60, "The sound goes around with it"); Hear.Say($"Loudest step at the seam {Hear.Click(mix):0.000}");
        film.Playing = false; mix = Run(.5f); At(film.Time); Check.That(Hear.Rms(mix, .2f) < -90, "It is silent while it waits"); film.Playing = true; float from = film.Time; mix = Run(.5f); Check.Near(film.Time, from + .5f, .03f, "Where it goes on"); Check.That(Hear.Rms(mix, .1f) > -20, "And it is heard again");
    }

    public class Counting : Component { public Action Each = () => { }; public override void Tick() => Each(); }
    public class Whole : Component { public Film Film = null!; public override void Draw() => Ui.Image(new(0, (Ui.Height - Ui.Width * 126 / 224) / 2, Ui.Width, Ui.Width * 126 / 224), Film.Image); }
}

// Red Works: build a factory on a red planet and launch a rocket before the dust season closes the sky.
using Ara;
using System;
using System.Numerics;

return App.Run(args, "Red Works", () => Works.Make());

public enum Mode { Title, Playing, Over }

/// <summary>The one place that knows which factory is running and what screen we are on.</summary>
public sealed class Works : Component
{
    public Factory F = null!;
    public Mode Mode;
    public FactoryView View = null!;
    public Skies Sky = null!;
    public Player Hand = null!;
    public Interface Face = null!;
    public PauseMenu Menu = null!;
    public static Terrain Land = null!;
    /// <summary>Factory ticks per engine tick: 1 or 3.</summary>
    public int Speed = 1;
    /// <summary>Real seconds since the launch began.</summary>
    public float Launching;
    /// <summary>The flame under the rocket while it lifts off; it lives in the scene and goes with it.</summary>
    Node? flame;
    public bool Ended;
    public const string Slot = "factory";
    float saved, ended; int goal; Voice? hum, wind; int stormWarned;

    static readonly Song Theme = new(100) { Gain = .55f, ["calm"] = ["engine/sounds/quest_pads", "engine/sounds/quest_harp"], ["storm"] = ["engine/sounds/quest_pads", "engine/sounds/quest_bass", "engine/sounds/quest_drums"], ["won"] = ["engine/sounds/quest_pads", "engine/sounds/quest_harp", "engine/sounds/quest_strings", "engine/sounds/quest_brass"] };

    public static Works Make()
    {
        Land = Scenery.Make();
        var node = World.Spawn("Game");
        var w = node.Add<Works>();
        w.Sky = node.Add<Skies>(); w.View = node.Add<FactoryView>(); w.Hand = node.Add<Player>(); w.Face = node.Add<Interface>();
        w.Menu = node.Add<PauseMenu>(p =>
        {
            p.Title = "Paused";
            p.Restart = () => w.NewGame(w.F.Calm);
            p.Entries.Add(("Save", () => { w.Store(); w.Face.Toast("Saved"); p.Show(false); }));
            p.Entries.Add(("Main menu", () => { p.Show(false); w.ToTitle(); }));
        });
        // Opening the menu is also the last chance before somebody closes the window.
        w.Menu.Switched += open => { if (open) w.Store(); };
        World.Ready(w); World.Ready(w.Sky); World.Ready(w.View); World.Ready(w.Hand); World.Ready(w.Face); World.Ready(w.Menu);
        w.ToTitle();
        Theme.Play("calm", 3);
        hummed = null;
        return w;
    }
    static Sound? hummed;

    public override void Start()
    {
        hummed ??= Sound.Make(2, t => .25f * MathF.Sin(t * MathF.Tau * 55) + .14f * MathF.Sin(t * MathF.Tau * 110.5f) + .06f * MathF.Sin(t * MathF.Tau * 221) * (1 + MathF.Sin(t * MathF.Tau * 6)));
        hum = hummed.Play(0, 1, Bus.Effects, true);
        wind = Sound.Load("engine/sounds/wind.ogg")?.Play(.15f, .8f, Bus.Ambience, true);
    }

    void Show(Factory factory)
    {
        F = factory; View.Use(F); Sky.Use(F); Hand.Reset(); Face.Clear(); Speed = 1; Ended = false; flame?.Destroy(); flame = null; Launching = 0; ended = 0; saved = 0; goal = F.GoalIndex; stormWarned = 0;
        Sky.Storm = F.Dust / 1000f;
    }

    public void ToTitle()
    {
        if (Mode == Mode.Playing) Store();
        var demo = MapGen.New(calm: true);
        Blueprint.Build(demo, finished: false);
        for (int i = 0; i < 60 * 60; ++i) demo.Tick();
        Mode = Mode.Title; Show(demo);
        Hand.TitleView();
        Menu.Allowed = false; Ui.Navigation = true;
        Theme.Go("calm");
        Face.FocusMenu = true;
    }

    public void NewGame(bool calm)
    {
        Save.Delete(Slot);
        Mode = Mode.Playing; Show(MapGen.New(calm));
        Hand.GameView(); Menu.Allowed = true; Ui.Navigation = false;
        Theme.Go("calm");
        Sound.Play("engine/sounds/go", .5f);
    }

    public bool Continue()
    {
        if (!Save.Exists(Slot)) return false;
        var data = Save.Read<SaveData>(Slot);
        if (data.Stock.Length < 16) return false;
        var f = new Factory();
        MapGen.Make(f); f.Restore(data);
        Mode = Mode.Playing; Show(f);
        Hand.GameView(); Menu.Allowed = true; Ui.Navigation = false;
        return true;
    }

    public void Store()
    {
        if (Mode == Mode.Playing && F.Outcome == Outcome.Playing) Save.Write(Slot, F.Store());
    }

    /// <summary>Put a factory on screen as the running game, for tests and pictures.</summary>
    public void Adopt(Factory f)
    {
        Mode = Mode.Playing; Show(f); Hand.GameView(); Menu.Allowed = true; Ui.Navigation = false;
    }

    public override void Tick()
    {
        if (Mode == Mode.Over) return;
        var outcome = F.Outcome;
        for (int i = 0; i < Speed; ++i) F.Tick();
        View.Speed = Speed; View.Sync();
        if (Mode != Mode.Playing) return;
        if (!F.Calm && F.Time == Factory.Deadline - 5 * 3600) { Face.Toast("Five minutes until the season closes"); Sound.Play("engine/sounds/alarm", .5f); }
        if (F.GoalIndex > goal) { goal = F.GoalIndex; Face.GoalDone(Rules.Goals[goal - 1]); Sound.Play("engine/sounds/success", .7f); }
        saved += Time.Delta;
        if (saved > 30) { saved = 0; Store(); }
        int next = F.NextStorm;
        if (next is > 0 and <= 30 * 60 && stormWarned != F.Time + next) { stormWarned = F.Time + next; Face.Toast("Dust storm in 30 seconds: solar panels will starve"); Sound.Play("engine/sounds/alarm", .35f); }
        // A rocket that left without its own show, or a season that ran out: straight to the end screen.
        if ((F.Outcome == Outcome.Stranded || F.Outcome == Outcome.Launched && Launching == 0) && !Ended) End();
    }

    /// <summary>Lights the engines. The rocket climbs for some seconds, then the end screen comes.</summary>
    public void Launch()
    {
        if (!F.Launch()) return;
        Save.Delete(Slot);
        Sound.Play("engine/sounds/thruster", 1, .6f); Sound.Play("engine/sounds/boom_far", .9f);
        Theme.Go("won");
        Hand.Drop(); Menu.Allowed = false; Launching = .001f;
    }

    void End()
    {
        Ended = true; Mode = Mode.Over; Hand.Drop(); Menu.Allowed = false; Ui.Navigation = true; Face.FocusMenu = true;
        Save.Delete(Slot);
        Sound.Play(F.Outcome == Outcome.Launched ? "engine/sounds/success" : "engine/sounds/fail", .8f);
    }

    public override void Frame()
    {
        float working = 0;
        if (Mode == Mode.Playing) foreach (var m in F.Machines) if (m.Busy) ++working;
        if (hum != null) hum.Gain = MathF.Min(.22f, working * .006f) * (F.Satisfaction / 1000f);
        if (wind != null) { wind.Gain = .1f + .8f * Sky.Storm; wind.Pitch = .8f + .3f * Sky.Storm; }
        Theme.Intensity = Mode == Mode.Playing ? Maths.Clamp01(.3f + F.GoalIndex * .08f) : 1;
        if (Mode == Mode.Playing) Theme.Go(Ended || Launching > 0 ? "won" : Sky.Storm > .3f ? "storm" : "calm");

        if (Launching > 0 && Mode == Mode.Playing)
        {
            Launching += Time.Delta;
            float t = Launching;
            View.Lift = MathF.Pow(MathF.Max(0, t - 1.5f), 2) * 2.2f;
            foreach (var m in F.Machines)
                if (m.Kind == Kind.Pad)
                {
                    var at = FactoryView.Center(m);
                    if (flame == null)
                    {
                        flame = World.Spawn("Flame", at);
                        flame.LocalRotation = Maths.Look(-Vector3.UnitY, Vector3.UnitZ);
                        Fx.Jet(flame, default, 16, 1.5f, "#ffb060", 34);
                        Fx.Explosion(at + new Vector3(0, .5f, 0), 2.5f, debris: false);
                    }
                    flame.Position = at + new Vector3(0, View.Lift + 1.2f, 0);
                    if (Time.Frame % 3 == 0) Fx.Smoke(at + new Vector3(Rng.Game.Range(-4f, 4f), .5f, Rng.Game.Range(-4f, 4f)), 2.2f);
                    Camera.Shake(.1f * Maths.Clamp01(4 - t));
                    Hand.Watch(at + new Vector3(0, MathF.Min(View.Lift, 60) * .8f + 6, 0));
                }
            if (t > 8.5f) End();
        }
    }
}

/// <summary>The land: flat where one builds, dunes and rocks where one cannot, hills around.</summary>
public static class Scenery
{
    public static Terrain Make()
    {
        var f = MapGen.New();
        float Height(float x, float z)
        {
            float h = 0;
            foreach (var (kind, cx, cz, w, d) in MapGen.Obstacles)
            {
                if (kind != 2) continue;
                float dx = (x - cx * 2 - 1) / (w * 2 + 1), dz = (z - cz * 2 - 1) / (d * 2 + 1);
                float r = 1 - dx * dx - dz * dz;
                if (r > 0) h = MathF.Max(h, MathF.Sqrt(r) * 2.6f * MathF.Min(1, r * 2.5f));
            }
            float out_ = Maths.Smooth(128, 185, MathF.Max(MathF.Abs(x), MathF.Abs(z)));
            if (out_ > 0) h += out_ * (Noise.Fbm(x / 70, z / 70, 4) * 7 + Noise.Ridged(x / 190, z / 190, 5) * 34 * Maths.Smooth(160, 300, MathF.Max(MathF.Abs(x), MathF.Abs(z))) + 2);
            return h;
        }
        const int n = Factory.N;
        var stain = new uint[n * n];
        for (int c = 0; c < n * n; ++c)
        {
            var color = f.Ore[c] switch { Item.IronOre => new Color(.20f, .34f, .62f), Item.CopperOre => new Color(.24f, .52f, .42f), Item.Ice => new Color(.78f, .9f, 1f), _ => new Color(.5f, .3f, .2f, 0) };
            stain[c] = color.Bytes;
        }
        var ground = new Material(Color.White, .95f) { Surface = "Mars", Stuff = Stuff.Sand }.Bind(0, Texture.Create(n, n, stain, color: true, mips: false));
        var land = World.Terrain(768, 384, Height, ground);

        var rock = Surfaces.Rock(Scan.Rock, 1.2f, color: new Color(.42f, .22f, .15f));
        var stones = new Mesh[6];
        for (int i = 0; i < stones.Length; ++i) stones[i] = Mesh.Rock(2.4f, 40 + i, .55f + i * .07f, 14);
        var rng = new Rng(77);
        void Stone(float x, float z, float size)
        {
            var node = World.Show(stones[rng.Range(0, stones.Length)], rock, new Vector3(x, land.Height(x, z) + size * .18f, z), Maths.Yaw(rng.Range(0f, 360f)), name: "Stone");
            node.LocalScale = new(size, size * rng.Range(.6f, 1.2f), size);
        }
        foreach (var (kind, cx, cz, w, d) in MapGen.Obstacles)
        {
            int count = kind == 1 ? w * d * 2 : w + d;
            for (int i = 0; i < count; ++i)
            {
                var p = rng.InCircle;
                float x = cx * 2 + 1 + p.X * w * 1.8f, z = cz * 2 + 1 + p.Y * d * 1.8f;
                Stone(x, z, kind == 1 ? (i < 3 ? rng.Range(1.4f, 2.4f) : rng.Range(.5f, 1.2f)) : rng.Range(.2f, .5f));
            }
        }
        for (int i = 0; i < 260; ++i)
        {
            float a = rng.Range(0f, MathF.Tau), r = rng.Range(135f, 330f);
            Stone(MathF.Cos(a) * r, MathF.Sin(a) * r, i % 9 == 0 ? rng.Range(5f, 11f) : rng.Range(.8f, 3.5f));
        }
        for (int i = 0; i < 700; ++i)
        {
            float x = rng.Range(-126f, 126f), z = rng.Range(-126f, 126f);
            int cell = Factory.Index((int)(x / 2 + n / 2), (int)(z / 2 + n / 2));
            if (f.Ore[cell] != Item.None || MathF.Abs(x) < 8 && MathF.Abs(z) < 8) continue;
            var node = World.Show(stones[i % 6], rock, new Vector3(x, land.Height(x, z), z), rng.Rotation, name: "Pebble");
            node.LocalScale = new(rng.Range(.05f, .16f));
        }
        return land;
    }
}

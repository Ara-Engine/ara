namespace Ara;

/// <summary>
/// Smoke, fire and steam that move by themselves: they rise, whirl, burn, find their way around everything solid, gather under a ceiling and pour out of a door. It lives in a box, whose floor has its middle at the node.
/// Nothing is in it at the start: a Vent streams all the time, Puff and Burst let some in at once. Its fire is a lamp, and sun and lamps shine through its smoke. The quickest way to one is Fx.Blaze or Fx.Plume.
/// It costs by how much of the box is full. For fires far away or by the dozen use Fx.Fire, which plays films.
/// </summary>
[Menu("Effects", "flame")]
public sealed unsafe class Gas : Component
{
    /// <summary>Metres of the box it lives in: across, up and along. What leaves it is gone, so leave some room above.</summary>
    public Vector3 Size { get; set; } = new(4, 6, 4);
    /// <summary>Metres of one cell of its grid. Half the cell gives finer whirls and costs eight times as much.</summary>
    [Range(.02f, .5f)] public float Cell { get; set; } = .08f;
    /// <summary>The box is a room: it has walls and a ceiling of its own.</summary>
    public bool Closed { get; set { field = value; Changed(); } }
    /// <summary>Of the smoke.</summary>
    public Color Color { get; set { field = value; Changed(); } } = new(.5f, .48f, .46f);
    /// <summary>How much light a metre of thick smoke takes away.</summary>
    public float Thick { get; set { field = value; Changed(); } } = 14;
    /// <summary>The colour of its flames where they are neither dark nor white.</summary>
    public Color Flame { get; set { field = value; Changed(); } } = new(1, .62f, .32f);
    /// <summary>How brightly it burns.</summary>
    public float Bright { get; set { field = value; Changed(); } } = 30;
    /// <summary>How hard what is as hot as a flame is pulled up, in m/s².</summary>
    public float Rise { get; set { field = value; Changed(); } } = 14;
    /// <summary>How hard thick smoke is pulled down, as a share of Rise. Above 0 it creeps along the floor once it is cold.</summary>
    [Range(-1, 1)] public float Weight { get; set { field = value; Changed(); } }
    /// <summary>How fast it gets cold. Less makes taller flames.</summary>
    public float Cool { get; set { field = value; Changed(); } } = 1.6f;
    /// <summary>The share of the smoke that vanishes in a second.</summary>
    [Range(0, 4)] public float Fade { get; set { field = value; Changed(); } } = .25f;
    /// <summary>How fast fuel burns.</summary>
    public float Burn { get; set { field = value; Changed(); } } = 3;
    /// <summary>How much smoke that makes.</summary>
    [Range(0, 2)] public float Soot { get; set { field = value; Changed(); } } = .35f;
    /// <summary>How much burning swells it. A lot makes balls of fire.</summary>
    public float Swell { get; set { field = value; Changed(); } } = 1;
    /// <summary>How much it whirls.</summary>
    [Range(0, 20)] public float Curl { get; set { field = value; Changed(); } } = 6;
    /// <summary>The share of the wind of World.Weather that gets to it. 0 indoors.</summary>
    [Range(0, 1)] public float Windy { get; set { field = value; Changed(); } } = .2f;
    /// <summary>Its fire lights what is around it.</summary>
    public bool Shines { get; set; } = true;

    internal static readonly List<Gas> All = [];
    uint id; Vector3 origin, wind; int nx, ny, nz, key, age; float waits; bool looked; Light? lamp; Vector4 fire; readonly List<AraVent> once = []; readonly List<AraBlocker> blasts = [];
    const int MostVents = 32, MostSolids = 64;

    /// <summary>Make it burn in long flames with little smoke. It wants a Vent with Fuel.</summary>
    public Gas Fire() { Cool = 3; Rise = 14; Burn = 5; Soot = .1f; Curl = 8; return this; }
    /// <summary>Make it thick and slow to vanish. Darker colours make it smoke of oil or tyres.</summary>
    public Gas Smoke() { Color = new(.66f, .64f, .62f); Thick = 14; Rise = 14; Cool = .35f; Fade = .12f; Curl = 5; return this; }
    /// <summary>Make it swell while it burns and leave black smoke behind, for Burst.</summary>
    public Gas Fireball() { Color = new(.42f, .39f, .36f); Thick = 16; Rise = 9; Cool = 2.2f; Fade = .35f; Burn = 5; Soot = .55f; Swell = 5; Curl = 9; return this; }
    /// <summary>Make it white and quick to vanish.</summary>
    public Gas Steam() { Color = new(.93f, .94f, .96f); Thick = 8; Rise = 14; Cool = .8f; Fade = .55f; Curl = 5; return this; }
    /// <summary>Make it white and heavy, so that it creeps along the floor and down stairs.</summary>
    public Gas Mist() { Color = new(.9f, .93f, .97f); Thick = 7; Rise = 3; Weight = .8f; Cool = .5f; Fade = .1f; Curl = 2; return this; }
    /// <summary>Make it green and heavy.</summary>
    public Gas Poison() { Mist(); Color = new(.42f, .78f, .12f); Thick = 10; return this; }

    public override void Start()
    {
        All.Add(this); origin = Position - new Vector3(Size.X / 2, 0, Size.Z / 2); float cell = Cell; int Cells(float metres) => Math.Max(8, (int)MathF.Ceiling(metres / cell - .01f));
        for (; Cells(Size.X) > 256 || Cells(Size.Y) > 256 || Cells(Size.Z) > 256 || (long)Cells(Size.X) * Cells(Size.Y) * Cells(Size.Z) > 6_000_000; cell *= 1.1f) { }
        if (cell > Cell * 1.05f) Log.Warn($"{Node.Path}: a box of {Size.X:0.#} x {Size.Y:0.#} x {Size.Z:0.#} m is too large for cells of {Cell:0.##} m, so they are {cell:0.##} m. Make the box smaller, or Cell larger");
        Cell = cell; var set = Set(); set.nx = Cells(Size.X); set.ny = Cells(Size.Y); set.nz = Cells(Size.Z); id = Native.ara_gas_create(&set); int x, y, z; Native.ara_gas_size(id, &x, &y, &z); (nx, ny, nz) = (x, y, z);
    }
    public override void Stop() { All.Remove(this); Native.ara_gas_remove(id); id = 0; }
    protected override void Apply() { if (id == 0) return; var set = Set(); Native.ara_gas_set(id, &set); }
    public override void Guide() => Sketch.Box(new(0, Size.Y / 2, 0), Size, System.Numerics.Matrix4x4.CreateTranslation(Position), new(1, .6f, .3f));
    AraGas Set()
    {
        var down = Physics.Gravity; var up = down.LengthSquared() > .01f ? -down.Unit() * Rise : default;
        return new() { origin = origin, cell = Cell, up = up, wind = wind = World.Weather.Wind * Windy, weight = Weight, cool = Cool, fade = Fade, burn = Burn, soot = Soot, curl = Curl, swell = Swell, color = Color.Linear3, thick = Thick, flame = Flame.Linear3, bright = Bright, flags = Closed ? 1u : 0, lamp = fire.AsVector3() };
    }
    internal bool Holds(Vector3 p) => new Bounds(origin, origin + new Vector3(nx, ny, nz) * Cell).Contains(p);
    /// <summary>The middle of its flames, and how strong a lamp of the same light would be there. Nothing while it does not burn.</summary>
    public (Vector3 at, float power)? Fires => fire.W > .01f ? (fire.AsVector3(), fire.W) : null;

    /// <summary>Let a ball of it in at once: smoke and heat from 0 to about 1, fuel burns to both.</summary>
    public void Puff(Vector3 at, float radius, float smoke = 1, float heat = .3f, float fuel = 0, Vector3 speed = default) { if (once.Count < MostVents / 2) once.Add(new() { at = at, radius = radius, smoke = smoke, heat = heat, fuel = fuel, speed = speed }); }
    /// <summary>A ball of fire that rolls up into smoke. Fireball sets it up for that, and the box wants some ten times the radius upwards. Fx.Fireball does it all.</summary>
    public void Burst(Vector3 at, float radius) { Puff(at, radius, .1f, 1.3f, 3, Vector3.UnitY * radius); Push(at, radius * 1.6f, 4 + radius * 6); }
    /// <summary>Blow everything within a radius away from a place, at up to this speed in m/s. Explosive.Blast does it to every Gas by itself.</summary>
    public void Push(Vector3 at, float radius, float speed) { if (blasts.Count < 8) blasts.Add(new() { at = at, radius = radius, push = speed, kind = 3 }); }
    internal static void Blast(Vector3 at, float radius) { foreach (var g in All) g.Push(at, radius, 6 + radius * 2); }

    /// <summary>Look again at what stands in the box. It does that by itself about once a second when something came or went.</summary>
    public void Look() { fixed (ushort* a = Liquid.Walls(origin, Cell, nx, ny, nz)) Native.ara_gas_walls(id, a); key = Key(); looked = true; }
    int Key() => Native.ara_solid_key(origin, origin + new Vector3(nx, ny, nz) * Cell, Layers.Solid);

    public override void LateTick()
    {
        if (id == 0) return;
        if (!looked) Look(); else if (++age % 50 == 0) { if (Key() != key) Look(); if (wind != World.Weather.Wind * Windy) Apply(); }
        // From far away it takes fewer and larger steps
        float away = Camera.Eyes.Count > 0 ? float.MaxValue : 0; foreach (var eye in Camera.Eyes) away = MathF.Min(away, Vector3.Distance(eye, origin + Size with { X = 0, Z = 0 } / 2) / MathF.Max(1, Size.Length())); waits += Time.Step;
        if (waits < Time.Step * (away > 14 ? 5.5f : away > 7 ? 2.5f : .5f)) return;
        var solids = stackalloc AraBlocker[MostSolids]; int n = 0; foreach (var b in blasts) solids[n++] = b; blasts.Clear(); n += Native.ara_blockers(origin, origin + new Vector3(nx, ny, nz) * Cell, Layers.Solid, solids + n, MostSolids - n);
        var vents = stackalloc AraVent[MostVents]; int holes = 0; foreach (var v in once) vents[holes++] = v; once.Clear(); foreach (var v in Vent.All) if (holes < MostVents && v.Node.ActiveInWorld && Holds(v.Position)) vents[holes++] = v.Now;
        Native.ara_gas_step(id, solids, n, vents, holes, waits); waits = 0; Shine();
    }
    void Shine()
    {
        Vector4 now; bool burns = Native.ara_gas_look(id, &now) != 0; float power = burns ? now.W : 0;
        if (burns) fire = new(fire.W > .01f ? Vector3.Lerp(fire.AsVector3(), now.AsVector3(), .2f) : now.AsVector3(), float.Lerp(fire.W, power, .5f)); else fire.W *= .7f;
        if (fire.W <= .01f || !Shines) { if (lamp is { } l) l.Power = 0; return; }
        lamp ??= Node.Spawn("Glow").Add<Light>(l => { l.Shadows = true; l.Radius = .15f; }); 
        lamp.Node.Position = fire.AsVector3(); lamp.Color = Color.FromLinear(new(Flame.Linear3 * new Vector3(1, .6f, .28f), 1)); lamp.Power = fire.W; lamp.Range = Math.Clamp(MathF.Sqrt(fire.W) * 4, 4, 120); Apply();
    }
}

/// <summary>Lets smoke, heat or fuel stream into the Gas around it, along the blue axis of its node: a hearth, a chimney, a burning wreck, a broken pipe.</summary>
[Menu("Effects", "flame-kindling")]
public sealed class Vent : Component
{
    /// <summary>What burns. Up to 1 it is a camp fire, 3 a furnace.</summary>
    public float Fuel { get; set; } = 1;
    /// <summary>How thick the smoke is that comes out by itself. Fire makes its own.</summary>
    [Range(0, 2)] public float Smoke { get; set; }
    /// <summary>How hot it is, 1 being a flame. Only what is hot rises.</summary>
    [Range(0, 2)] public float Heat { get; set; } = .6f;
    /// <summary>Metres per second at which it comes out.</summary>
    public float Speed { get; set; } = 1;
    /// <summary>Metres of the opening.</summary>
    public float Radius { get; set; } = .2f;
    internal static readonly List<Vent> All = [];
    public override void Start() => All.Add(this);
    public override void Stop() => All.Remove(this);
    internal AraVent Now => new() { at = Position, radius = Radius, speed = Node.Forward * Speed, smoke = Smoke, heat = Heat, fuel = Fuel };
    public override void Guide() { Sketch.Ball(Position, Radius, new(1, .6f, .3f)); Sketch.Line(Position, Position + Node.Forward * (Radius + Speed * .3f), new(1, .6f, .3f)); }
}

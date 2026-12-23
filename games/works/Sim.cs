// The whole factory as plain integers: no floats, no engine types, so the same actions always give the same world.
using System;
using System.Collections.Generic;

public enum Item : byte { None, IronOre, CopperOre, Ice, IronPlate, CopperPlate, Steel, Gear, Wire, Circuit, Fuel, Hull, Engine, Computer }
public enum Kind : byte { None, Belt, Splitter, Crossing, Miner, Smelter, Assembler, Solar, Turbine, Battery, Lander, Pad }
/// <summary>OutputBlocked is a full belt, which is normal; NoBelt is a building with nowhere to put things.</summary>
public enum Status : byte { Working, NoPower, NoInput, OutputBlocked, NoBelt, NoOre, Idle }
public enum Outcome : byte { Playing, Launched, Stranded }

/// <summary>What one kind of building is: size in cells, price in items and power in kW.</summary>
public sealed record Def(Kind Kind, string Name, int Size, int Power, string Hint, (Item Item, int Count)[] Cost);
/// <summary>A thing an assembler or smelter makes from up to two ingredients.</summary>
public sealed record Recipe(Item Out, int Count, int Ticks, (Item Item, int Count)[] In);
/// <summary>A goal of the campaign and what it gives when done.</summary>
public sealed record Goal(string Title, string Hint, Func<Factory, (int Have, int Need)> Progress, (Item Item, int Count)[] Reward);

public static class Rules
{
    public static readonly Def[] Defs =
    [
        new(Kind.None, "", 1, 0, "", []),
        new(Kind.Belt, "Belt", 1, 0, "Carries items. Drag to lay a whole line.", [(Item.IronPlate, 1)]),
        new(Kind.Splitter, "Splitter", 1, 0, "Shares items ahead, left and right. Can feed machines beside it.", [(Item.IronPlate, 4)]),
        new(Kind.Crossing, "Crossing", 1, 0, "Lets two belts cross without mixing.", [(Item.IronPlate, 4)]),
        new(Kind.Miner, "Miner", 2, 20, "Digs ore. Place it on an ore field with a belt beside it.", [(Item.IronPlate, 10)]),
        new(Kind.Smelter, "Smelter", 2, 25, "Ore to plates, iron plates to steel. Lead a belt into it.", [(Item.IronPlate, 10)]),
        new(Kind.Assembler, "Assembler", 3, 40, "Makes parts. Choose the recipe, lead belts into it.", [(Item.IronPlate, 15), (Item.CopperPlate, 5)]),
        new(Kind.Solar, "Solar panel", 2, -100, "Power by day. Dust storms cover it.", [(Item.IronPlate, 5), (Item.CopperPlate, 2)]),
        new(Kind.Turbine, "Wind turbine", 2, -60, "Power day and night. Storms make it spin faster.", [(Item.IronPlate, 15), (Item.CopperPlate, 5)]),
        new(Kind.Battery, "Battery", 2, 0, "Stores spare power for the night.", [(Item.IronPlate, 8), (Item.CopperPlate, 8)]),
        new(Kind.Lander, "Lander", 3, 0, "Your stock. Belts that lead in here fill it.", []),
        new(Kind.Pad, "Launch pad", 5, 60, "Holds the rocket. Feed it parts, or let it take them from the Lander.", [(Item.Steel, 60), (Item.Circuit, 30), (Item.Gear, 30)]),
    ];
    public static Def Of(Kind k) => Defs[(int)k];

    public static readonly Recipe[] Smelting =
    [
        new(Item.IronPlate, 1, 90, [(Item.IronOre, 1)]),
        new(Item.CopperPlate, 1, 90, [(Item.CopperOre, 1)]),
        new(Item.Steel, 1, 150, [(Item.IronPlate, 2)]),
    ];
    public static readonly Recipe[] Assembling =
    [
        new(Item.Gear, 1, 60, [(Item.IronPlate, 2)]),
        new(Item.Wire, 2, 60, [(Item.CopperPlate, 1)]),
        new(Item.Circuit, 1, 100, [(Item.IronPlate, 1), (Item.Wire, 3)]),
        new(Item.Fuel, 1, 90, [(Item.Ice, 2)]),
        new(Item.Hull, 1, 150, [(Item.Steel, 3)]),
        new(Item.Engine, 1, 180, [(Item.Steel, 2), (Item.Gear, 3)]),
        new(Item.Computer, 1, 180, [(Item.Circuit, 3), (Item.Steel, 1)]),
    ];

    /// <summary>What the rocket needs before it can leave.</summary>
    public static readonly (Item Item, int Count)[] Rocket = [(Item.Hull, 80), (Item.Engine, 40), (Item.Computer, 40), (Item.Fuel, 200)];

    public static string Name(Item i) => i switch
    {
        Item.IronOre => "Iron ore", Item.CopperOre => "Copper ore", Item.IronPlate => "Iron plate", Item.CopperPlate => "Copper plate",
        Item.Hull => "Hull section", Item.Engine => "Engine", Item.Computer => "Flight computer", _ => i.ToString()
    };

    static (int, int) Count(int have, int need) => (Math.Min(have, need), need);
    static (Item, int)[] Give(params (Item, int)[] x) => x;

    public static readonly Goal[] Goals =
    [
        new("Mine iron", "Press 2 and put a Miner on the blue-grey iron field.", f => Count(f.CountOf(Kind.Miner), 1), Give((Item.IronPlate, 30))),
        new("Smelt it", "Press 3 for a Smelter. Press 1 and drag a belt from the Miner into it.", f => Count(f.Made[(int)Item.IronPlate], 1), Give((Item.IronPlate, 40))),
        new("Fill the Lander", "Drag a belt from the Smelter into the Lander. Plates are what you build with.", f => Count(f.Delivered[(int)Item.IronPlate], 25), Give((Item.IronPlate, 80), (Item.CopperPlate, 30))),
        new("Light for the night", "Build 4 Solar panels (5) and 1 Wind turbine (6) before dark.", f => Count(Math.Min(f.CountOf(Kind.Solar), 4) + Math.Min(f.CountOf(Kind.Turbine), 1), 5), Give((Item.IronPlate, 80), (Item.CopperPlate, 30))),
        new("Copper", "Mine the orange-green copper field, smelt it, send 20 plates to the Lander.", f => Count(f.Delivered[(int)Item.CopperPlate], 20), Give((Item.IronPlate, 100), (Item.CopperPlate, 40))),
        new("Gears", "An Assembler (4) set to Gear: send 20 gears home. Drag off a belt to branch it.", f => Count(f.Delivered[(int)Item.Gear], 20), Give((Item.IronPlate, 150), (Item.CopperPlate, 50))),
        new("Circuits", "One Assembler makes Wire from copper, another Circuits from wire and iron. Send 20.", f => Count(f.Delivered[(int)Item.Circuit], 20), Give((Item.IronPlate, 150), (Item.CopperPlate, 60))),
        new("Steel", "A Smelter fed with iron plates makes steel. Send 40 to the Lander.", f => Count(f.Delivered[(int)Item.Steel], 40), Give((Item.IronPlate, 150), (Item.Steel, 30), (Item.Circuit, 15), (Item.Gear, 20))),
        new("The launch pad", "Press 0 and build the pad near the Lander.", f => Count(f.CountOf(Kind.Pad), 1), Give((Item.IronPlate, 200), (Item.CopperPlate, 80))),
        new("Load the rocket", "Hulls, engines, computers and fuel (from the ice field) go to the pad or the Lander.", f => (f.PadTotal, f.PadNeed), Give()),
        new("Launch", "Click the rocket button before the season closes!", f => (f.Outcome == Outcome.Launched ? 1 : 0, 1), Give()),
    ];
}

/// <summary>A building that is not a belt.</summary>
public sealed class Machine
{
    public int Id; public Kind Kind; public int X, Z, Dir;
    /// <summary>Index into the recipes of its kind: the chosen one for assemblers, the running one for smelters.</summary>
    public int Recipe;
    public int Progress, Emit, OutCount; public Item OutItem, InItem;
    public int InA, InB;
    public bool Crafting;
    /// <summary>Set for the tick in which it has all it needs, so it draws power.</summary>
    public bool Busy;
    public Status Status;
    /// <summary>For a miner: what lies under it, and how many of its four cells have it.</summary>
    public Item Ore; public int Rich;
    public int Size => Rules.Of(Kind).Size;
}

/// <summary>One thing done or taken back, for undo.</summary>
public readonly record struct Change(bool Placed, Kind Kind, int X, int Z, int Dir, int Recipe);

/// <summary>The factory and its rules. Advance it with Tick, change it with Place and Remove.</summary>
public sealed class Factory
{
    public const int N = 128, Cell = N * N, Unit = 240, Speed = 6, Gap = 60, Slots = 4;
    public const int TicksPerSol = 8 * 60 * 60, Deadline = 40 * 60 * 60, BatteryCap = 4000 * 60;
    static readonly int[] DX = [0, 1, 0, -1], DZ = [1, 0, -1, 0];

    public readonly Kind[] At = new Kind[Cell];
    public readonly byte[] Dir = new byte[Cell];
    public readonly Item[] Ore = new Item[Cell];
    public readonly bool[] Blocked = new bool[Cell];
    readonly int[] owner = new int[Cell];
    public readonly byte[] Count = new byte[Cell];
    public readonly Item[] Items = new Item[Cell * Slots];
    public readonly short[] Pos = new short[Cell * Slots];
    public readonly byte[] In = new byte[Cell * Slots], Out = new byte[Cell * Slots], Moved = new byte[Cell * Slots];
    readonly int[] stamp = new int[Cell * Slots];
    readonly byte[] turn = new byte[Cell];
    public readonly List<Machine> Machines = [];
    readonly Dictionary<int, Machine> byId = [];
    int nextId = 1;

    public readonly int[] Stock = new int[16], Made = new int[16], Delivered = new int[16], Loaded = new int[16];
    public int Time, GoalIndex, Battery;
    public int Supply, Demand, Satisfaction = 1000;
    public Outcome Outcome;
    /// <summary>No dust season that ends the game.</summary>
    public bool Calm;
    public int ItemCount;
    /// <summary>Counts changes to what is built, so views know when to rebuild.</summary>
    public int Layout = 1;
    int ordered = 0; readonly List<int> order = [];
    List<Change>? edit; public readonly List<List<Change>> History = [];

    public Factory()
    {
        Stock[(int)Item.IronPlate] = 150; Stock[(int)Item.CopperPlate] = 40;
    }

    public static int Index(int x, int z) => z * N + x;
    public static bool Inside(int x, int z) => x >= 0 && z >= 0 && x < N && z < N;
    public static int StepX(int dir) => DX[dir & 3];
    public static int StepZ(int dir) => DZ[dir & 3];
    static int Neighbor(int c, int dir)
    {
        int x = c % N + DX[dir], z = c / N + DZ[dir];
        return Inside(x, z) ? Index(x, z) : -1;
    }
    public static bool IsBelt(Kind k) => k is Kind.Belt or Kind.Splitter or Kind.Crossing;
    public Machine? MachineAt(int c) => c >= 0 && owner[c] != 0 ? byId[owner[c]] : null;
    public int CountOf(Kind k) { int n = 0; foreach (var m in Machines) if (m.Kind == k) ++n; if (IsBelt(k)) for (int i = 0; i < Cell; ++i) if (At[i] == k) ++n; return n; }
    public int PadNeed { get { int n = 0; foreach (var r in Rules.Rocket) n += r.Count; return n; } }
    public int PadTotal { get { int n = 0; foreach (var r in Rules.Rocket) n += Loaded[(int)r.Item]; return n; } }
    public bool Ready => PadTotal >= PadNeed && CountOf(Kind.Pad) > 0;

    // ---------------------------------------------------------------- weather and light, all from the tick

    /// <summary>Time of day in minutes, 0..1439. The game begins at 7:00.</summary>
    public int Minute => (int)((7 * 60 + (long)Time * 1440 / TicksPerSol) % 1440);
    public int Sol => (int)((7 * 60 + (long)Time * 1440 / TicksPerSol) / 1440) + 1;
    /// <summary>How much the sun gives, in thousandths: full from 8:00 to 16:00, none from 19:00 to 5:00.</summary>
    public int Sun { get { int m = Minute; return Math.Clamp(Math.Min(m - 5 * 60, 19 * 60 - m) * 1000 / (3 * 60), 0, 1000); } }
    /// <summary>Starts and lengths of the storms in ticks.</summary>
    public static readonly (int At, int Long)[] Storms = [(8 * 3600, 3600), (15 * 3600, 4200), (22 * 3600, 4200), (29 * 3600, 5400), (35 * 3600, 6000)];
    /// <summary>How thick the dust is, in thousandths.</summary>
    public int Dust
    {
        get
        {
            const int ramp = 600;
            if (!Calm && Time > Deadline - 60 * 60) return Math.Clamp((Time - (Deadline - 60 * 60)) * 1000 / (60 * 60), 0, 1000);
            foreach (var (at, len) in Storms)
                if (Time >= at && Time < at + len) return Math.Clamp(Math.Min(Time - at, at + len - Time) * 1000 / ramp, 0, 1000);
            return 0;
        }
    }
    /// <summary>Ticks until the next storm begins, or -1.</summary>
    public int NextStorm { get { foreach (var (at, len) in Storms) if (Time < at) return at - Time; return -1; } }

    // ---------------------------------------------------------------- building

    public int Price(Kind k, Item i) { foreach (var (item, n) in Rules.Of(k).Cost) if (item == i) return n; return 0; }
    public bool CanPay(Kind k) { foreach (var (item, n) in Rules.Of(k).Cost) if (Stock[(int)item] < n) return false; return true; }
    /// <summary>Why a building cannot stand here, or null. A belt on a belt only turns it.</summary>
    public string? Forbidden(Kind k, int x, int z)
    {
        var d = Rules.Of(k);
        for (int j = 0; j < d.Size; ++j)
            for (int i = 0; i < d.Size; ++i)
            {
                if (!Inside(x + i, z + j)) return "Outside the land";
                int c = Index(x + i, z + j);
                if (Blocked[c]) return "Rocks and dunes";
                if (At[c] != Kind.None && !(IsBelt(k) && IsBelt(At[c]))) return "Something is in the way";
            }
        if (k == Kind.Miner && OreUnder(x, z).Rich == 0) return "Needs ore under it";
        if (k == Kind.Pad && CountOf(Kind.Pad) > 0) return "One pad is enough";
        if (k == Kind.Lander && CountOf(Kind.Lander) > 0) return "There is one Lander";
        if (!CanPay(k)) return "Not enough " + Missing(k);
        return null;
    }
    string Missing(Kind k) { foreach (var (item, n) in Rules.Of(k).Cost) if (Stock[(int)item] < n) return $"{Rules.Name(item).ToLowerInvariant()}s ({Stock[(int)item]}/{n})"; return ""; }
    public (Item Item, int Rich) OreUnder(int x, int z)
    {
        Span<int> seen = stackalloc int[4];
        for (int j = 0; j < 2; ++j) for (int i = 0; i < 2; ++i) if (Inside(x + i, z + j)) ++seen[(int)Ore[Index(x + i, z + j)]];
        var best = Item.None; int most = 0;
        for (int o = 1; o < 4; ++o) if (seen[o] > most) { most = seen[o]; best = (Item)o; }
        return (best, most);
    }

    public void Begin() => edit = [];
    public void End() { if (edit is { Count: > 0 }) { History.Add(edit); if (History.Count > 200) History.RemoveAt(0); } edit = null; }

    /// <summary>Puts a building down and pays for it. A belt over a belt turns it in place.</summary>
    public bool Place(Kind k, int x, int z, int dir, int recipe = 0)
    {
        if (!Inside(x, z)) return false;
        int c = Index(x, z);
        if (IsBelt(k) && IsBelt(At[c]))
        {
            if (At[c] == k && Dir[c] == dir) return false;
            var was = At[c];
            if (was != k && !CanPay(k)) return false;
            Remove(x, z);
        }
        if (Forbidden(k, x, z) != null) return false;
        foreach (var (item, n) in Rules.Of(k).Cost) Stock[(int)item] -= n;
        Set(k, x, z, dir, recipe);
        edit?.Add(new(true, k, x, z, dir, recipe));
        return true;
    }

    /// <summary>Puts a building down for nothing: the Lander at the start, and what a save holds.</summary>
    public Machine? Set(Kind k, int x, int z, int dir, int recipe)
    {
        ++Layout;
        int c = Index(x, z);
        if (IsBelt(k)) { At[c] = k; Dir[c] = (byte)dir; Count[c] = 0; turn[c] = 0; return null; }
        var m = new Machine { Id = nextId++, Kind = k, X = x, Z = z, Dir = dir, Recipe = recipe };
        if (k == Kind.Miner) (m.Ore, m.Rich) = OreUnder(x, z);
        Machines.Add(m); byId[m.Id] = m;
        for (int j = 0; j < m.Size; ++j) for (int i = 0; i < m.Size; ++i) { int o = Index(x + i, z + j); At[o] = k; owner[o] = m.Id; Dir[o] = (byte)dir; }
        return m;
    }

    /// <summary>Takes away whatever stands on this cell and gives its price back, with what lay on or in it.</summary>
    public bool Remove(int x, int z)
    {
        if (!Inside(x, z)) return false;
        int c = Index(x, z); var k = At[c];
        if (k is Kind.None or Kind.Lander) return false;
        ++Layout;
        foreach (var (item, n) in Rules.Of(k).Cost) Stock[(int)item] += n;
        if (IsBelt(k))
        {
            edit?.Add(new(false, k, x, z, Dir[c], 0));
            for (int i = 0; i < Count[c]; ++i) ++Stock[(int)Items[c * Slots + i]];
            ItemCount -= Count[c]; Count[c] = 0; At[c] = Kind.None;
            return true;
        }
        var m = byId[owner[c]];
        edit?.Add(new(false, k, m.X, m.Z, m.Dir, m.Recipe));
        Refund(m);
        for (int j = 0; j < m.Size; ++j) for (int i = 0; i < m.Size; ++i) { int o = Index(m.X + i, m.Z + j); At[o] = Kind.None; owner[o] = 0; }
        Machines.Remove(m); byId.Remove(m.Id);
        return true;
    }

    void Refund(Machine m)
    {
        if (m.OutCount > 0) Stock[(int)m.OutItem] += m.OutCount;
        if (RecipeOf(m) is { } r)
        {
            int a = m.InA + (m.Crafting ? r.In[0].Count : 0);
            Stock[(int)r.In[0].Item] += a;
            if (r.In.Length > 1) Stock[(int)r.In[1].Item] += m.InB + (m.Crafting ? r.In[1].Count : 0);
        }
        m.OutCount = m.InA = m.InB = 0; m.Crafting = false; m.Progress = 0;
    }

    /// <summary>Takes back the last thing built or removed.</summary>
    public bool Undo()
    {
        if (History.Count == 0) return false;
        var last = History[^1]; History.RemoveAt(History.Count - 1);
        edit = null;
        for (int i = last.Count - 1; i >= 0; --i)
        {
            var ch = last[i];
            if (ch.Placed) Remove(ch.X, ch.Z); else Place(ch.Kind, ch.X, ch.Z, ch.Dir, ch.Recipe);
        }
        return true;
    }

    public void SetRecipe(Machine m, int recipe)
    {
        if (m.Recipe == recipe) return;
        Refund(m); m.Recipe = recipe; ++Layout;
    }

    /// <summary>
    /// The pieces that lay a belt along these neighbouring cells: each points to the next; buildings at
    /// either end are left out, a belt crossed straight gets a Crossing, a line begun on a belt branches off
    /// it with a Splitter, and a line ending on a belt runs into its side.
    /// </summary>
    public List<(int X, int Z, int Dir, Kind Kind)> PlanBelt(IReadOnlyList<(int X, int Z)> cells, int dir)
    {
        var plan = new List<(int, int, int, Kind)>();
        var dirs = new int[cells.Count];
        for (int i = 0; i < cells.Count; ++i)
            dirs[i] = i + 1 < cells.Count ? Toward(cells[i], cells[i + 1]) : i > 0 ? dirs[i - 1] : dir;
        bool Building((int X, int Z) c) => Inside(c.X, c.Z) && MachineAt(Index(c.X, c.Z)) != null;
        int first = 0, last = cells.Count - 1;
        while (first < last && Building(cells[first])) ++first;
        while (last > first && Building(cells[last])) --last;
        for (int i = first; i <= last; ++i)
        {
            var c = cells[i]; int d = dirs[i];
            var kind = Kind.Belt;
            if (Inside(c.X, c.Z) && cells.Count > 1)
            {
                int n = Index(c.X, c.Z);
                bool across = At[n] == Kind.Belt && (Dir[n] & 1) != (d & 1);
                if (across && i == first) { kind = Kind.Splitter; d = Dir[n]; }
                else if (across && i == last && i > first) continue;
                else if (across && i > 0 && dirs[i - 1] == d) kind = Kind.Crossing;
                else if (At[n] is Kind.Crossing or Kind.Splitter) continue;
            }
            plan.Add((c.X, c.Z, d, kind));
        }
        return plan;
    }
    static int Toward((int X, int Z) a, (int X, int Z) b) => b.Z > a.Z ? 0 : b.X > a.X ? 1 : b.Z < a.Z ? 2 : 3;

    /// <summary>The cells from point to point, one axis at a time.</summary>
    public static List<(int X, int Z)> Cells(params (int X, int Z)[] points)
    {
        var cells = new List<(int X, int Z)> { points[0] };
        var p = points[0];
        foreach (var to in points.AsSpan(1))
            while (p != to) { p = p.X != to.X ? (p.X + Math.Sign(to.X - p.X), p.Z) : (p.X, p.Z + Math.Sign(to.Z - p.Z)); cells.Add(p); }
        return cells;
    }

    // ---------------------------------------------------------------- the tick

    public void Tick()
    {
        if (Outcome != Outcome.Playing) return;
        ++Time;
        if (ordered != Layout) Order();
        Power();
        foreach (var m in Machines) Work(m);
        foreach (int c in order) Carry(c);
        Goals();
        if (!Calm && Time >= Deadline) Outcome = Outcome.Stranded;
    }

    void Goals()
    {
        while (GoalIndex < Rules.Goals.Length)
        {
            var g = Rules.Goals[GoalIndex]; var (have, need) = g.Progress(this);
            if (have < need) break;
            foreach (var (item, n) in g.Reward) Stock[(int)item] += n;
            ++GoalIndex;
        }
    }

    public bool Launch()
    {
        if (!Ready || Outcome != Outcome.Playing) return false;
        Outcome = Outcome.Launched; Goals(); return true;
    }

    public Recipe? RecipeOf(Machine m) => m.Kind switch
    {
        Kind.Assembler => Rules.Assembling[m.Recipe],
        Kind.Smelter => m.InItem == Item.None ? null : Rules.Smelting[m.Recipe],
        _ => null
    };

    /// <summary>True when the machine has what it needs and somewhere to put it.</summary>
    bool CanWork(Machine m)
    {
        switch (m.Kind)
        {
            case Kind.Miner:
                if (m.Rich == 0) { m.Status = Status.NoOre; return false; }
                if (m.OutCount >= 6) { m.Status = Stuck(m); return false; }
                return true;
            case Kind.Smelter or Kind.Assembler:
                var r = RecipeOf(m);
                if (m.Crafting) return true;
                if (r == null) { m.Status = Status.NoInput; return false; }
                if (m.OutCount >= 6) { m.Status = Stuck(m); return false; }
                if (m.InA < r.In[0].Count || (r.In.Length > 1 && m.InB < r.In[1].Count)) { m.Status = m.OutCount >= 3 ? Stuck(m) : Status.NoInput; return false; }
                return true;
            case Kind.Pad: return PadTotal < PadNeed;
            default: return false;
        }
    }

    void Power()
    {
        int sun = Sun, dust = Dust;
        int supply = 200, demand = 0, batteries = 0;
        foreach (var m in Machines)
        {
            if (m.Kind == Kind.Solar) { int p = (int)(100L * sun * (1000 - dust * 850 / 1000) / 1_000_000); supply += p; m.Status = p > 0 ? Status.Working : Status.Idle; }
            else if (m.Kind == Kind.Turbine) { supply += 60 + 60 * dust / 1000; m.Status = Status.Working; }
            else if (m.Kind == Kind.Battery) { ++batteries; m.Status = Status.Working; }
            else if (m.Busy = CanWork(m)) demand += Rules.Of(m.Kind).Power;
        }
        Demand = demand; Supply = supply;
        int cap = batteries * BatteryCap, balance = supply - demand;
        Battery = Math.Min(Battery, cap);
        if (balance >= 0) Battery = Math.Min(cap, Battery + Math.Min(balance, batteries * 120));
        else
        {
            int draw = Math.Min(Math.Min(-balance, batteries * 120), Battery);
            Battery -= draw; supply += draw;
        }
        Satisfaction = demand == 0 || supply >= demand ? 1000 : supply * 1000 / demand;
    }

    void Work(Machine m)
    {
        if (m.Kind is Kind.Solar or Kind.Turbine or Kind.Battery) return;
        if (m.Kind == Kind.Pad)
        {
            // The pad fetches parts from the Lander, a few a second.
            if (Time % 12 == 0 && Satisfaction > 300)
                foreach (var (item, need) in Rules.Rocket)
                    if (Stock[(int)item] > 0 && Loaded[(int)item] < need) { --Stock[(int)item]; ++Loaded[(int)item]; }
            m.Status = PadTotal >= PadNeed ? Status.Idle : Satisfaction < 1000 ? Status.NoPower : Status.Working;
            return;
        }
        if (m.Kind == Kind.Lander) return;
        if (m.Busy)
        {
            var r = RecipeOf(m);
            if (m.Kind != Kind.Miner && !m.Crafting)
            {
                m.InA -= r!.In[0].Count; if (r.In.Length > 1) m.InB -= r.In[1].Count;
                m.Crafting = true; m.Progress = 0;
            }
            int need = 1000 * (m.Kind == Kind.Miner ? (m.Rich >= 3 ? 90 : 150) : r!.Ticks);
            m.Progress += Satisfaction;
            m.Status = Satisfaction < 1000 ? Status.NoPower : Status.Working;
            if (m.Progress >= need)
            {
                m.Progress -= need;
                if (m.Kind == Kind.Miner) { m.OutItem = m.Ore; ++m.OutCount; ++Made[(int)m.Ore]; }
                else { m.Crafting = false; m.OutItem = r!.Out; m.OutCount += r.Count; Made[(int)r.Out] += r.Count; m.Progress = 0; }
            }
        }
        if (m.OutCount > 0 && Emit(m, m.OutItem)) --m.OutCount;
    }

    Status Stuck(Machine m)
    {
        int s = m.Size;
        for (int k = 0; k < 4 * s; ++k)
            if (Beside(m, k) is var c && c >= 0 && At[c] == Kind.Belt && Dir[c] != ((k / s + 2) & 3) && (m.Kind == Kind.Miner || Dir[c] == k / s)) return Status.OutputBlocked;
        return Status.NoBelt;
    }
    /// <summary>The k-th cell around a machine, side by side clockwise from the north, or -1 off the land.</summary>
    static int Beside(Machine m, int k)
    {
        int s = m.Size, side = k / s, along = k % s;
        int x = side == 1 ? m.X + s : side == 3 ? m.X - 1 : m.X + along;
        int z = side == 0 ? m.Z + s : side == 2 ? m.Z - 1 : m.Z + along;
        return Inside(x, z) ? Index(x, z) : -1;
    }

    /// <summary>Puts one item on a belt beside the machine. It must lead away; a miner also drops onto belts passing by.</summary>
    bool Emit(Machine m, Item item)
    {
        int s = m.Size, around = 4 * s;
        for (int pass = 0; pass < (m.Kind == Kind.Miner ? 2 : 1); ++pass)
            for (int i = 0; i < around; ++i)
            {
                int k = (m.Emit + i) % around, side = k / s, c = Beside(m, k);
                if (c < 0) continue;
                // Never into a splitter: that is how a machine is fed, and it would take its own output back.
                if (At[c] != Kind.Belt || Dir[c] == ((side + 2) & 3)) continue;
                bool away = Dir[c] == side;
                if (pass == 0 && !away) continue;
                int at = away ? 0 : Unit / 2;
                if (Insert(c, item, side, Dir[c], at)) { m.Emit = (k + 1) % around; return true; }
            }
        return false;
    }

    /// <summary>Puts as many of an item on a belt cell as fit. For setting up loads to measure.</summary>
    public int Fill(int c, Item item, int most = Slots)
    {
        int n = 0;
        if (IsBelt(At[c])) for (int pos = Unit - 1; pos >= 0 && n < most; pos -= Gap) if (Insert(c, item, Dir[c], Dir[c], pos)) ++n;
        return n;
    }

    bool Insert(int c, Item item, int inDir, int outDir, int pos)
    {
        int n = Count[c]; if (n >= Slots) return false;
        bool cross = At[c] == Kind.Crossing;
        int at = 0, b = c * Slots;
        // A crossing holds two of each way, so that a jam one way never stops the other.
        if (cross) { int same = 0; for (int i = 0; i < n; ++i) if ((In[b + i] & 1) == (inDir & 1)) ++same; if (same >= 2) return false; }
        for (int i = 0; i < n; ++i)
        {
            if (Pos[b + i] >= pos) at = i + 1;
            if ((!cross || (In[b + i] & 1) == (inDir & 1)) && Math.Abs(Pos[b + i] - pos) < Gap) return false;
        }
        for (int i = n; i > at; --i) Shift(b + i - 1, b + i);
        Items[b + at] = item; Pos[b + at] = (short)pos; In[b + at] = (byte)inDir; Out[b + at] = (byte)outDir; Moved[b + at] = 0; stamp[b + at] = Time;
        Count[c]++; ++ItemCount;
        return true;
    }
    void Shift(int from, int to) { Items[to] = Items[from]; Pos[to] = Pos[from]; In[to] = In[from]; Out[to] = Out[from]; Moved[to] = Moved[from]; stamp[to] = stamp[from]; }
    void Drop(int c, int i)
    {
        int b = c * Slots;
        for (int k = i; k < Count[c] - 1; ++k) Shift(b + k + 1, b + k);
        Count[c]--; --ItemCount;
    }

    /// <summary>True when a straight belt behind this cell runs into it: others then join from the side, in the middle.</summary>
    public bool FedFromBehind(int c)
    {
        int b = Neighbor(c, (Dir[c] + 2) & 3);
        return b >= 0 && At[b] != Kind.None && IsBelt(At[b]) && Dir[b] == Dir[c];
    }

    /// <summary>The leading item of cell c wants to leave towards dir. Returns true when it is gone.</summary>
    bool HandOver(int c, int i, int dir, int over, out int limit)
    {
        limit = Unit;
        int n = Neighbor(c, dir); if (n < 0) return false;
        var k = At[n]; var item = Items[c * Slots + i];
        if (IsBelt(k))
        {
            if (k == Kind.Belt)
            {
                if (Dir[n] == ((dir + 2) & 3)) return false;
                bool side = Dir[n] != dir && FedFromBehind(n);
                if (side)
                {
                    if (over < 0) { limit = Unit; return false; }
                    if (!Insert(n, item, dir, Dir[n], Unit / 2)) return false;
                    Drop(c, i); return true;
                }
            }
            else if (k == Kind.Splitter && Dir[n] == ((dir + 2) & 3)) return false;
            // How far into the next cell it may go: up to one gap behind the last item there.
            int last = int.MaxValue;
            for (int j = 0; j < Count[n]; ++j)
                if (k != Kind.Crossing || (In[n * Slots + j] & 1) == (dir & 1)) last = Math.Min(last, Pos[n * Slots + j]);
            limit = last == int.MaxValue ? Unit * 2 : Unit + last - Gap;
            if (over < 0) return false;
            if (Math.Min(over, limit - Unit) < 0) return false;
            if (!Insert(n, item, dir, k == Kind.Belt ? Dir[n] : dir, Math.Min(over, limit - Unit))) return false;
            Drop(c, i); return true;
        }
        if (over >= 0 && owner[n] != 0 && Accept(byId[owner[n]], item)) { Drop(c, i); return true; }
        return false;
    }

    void Carry(int c)
    {
        int b = c * Slots;
        bool splitter = At[c] == Kind.Splitter, cross = At[c] == Kind.Crossing;
        for (int i = 0; i < Count[c]; ++i)
        {
            if (stamp[b + i] == Time) continue;
            stamp[b + i] = Time;
            int lead = -1;
            for (int j = i - 1; j >= 0; --j) if (!cross || (In[b + j] & 1) == (In[b + i] & 1)) { lead = j; break; }
            int pos = Pos[b + i], want = pos + Speed;
            if (lead >= 0)
            {
                int to = Math.Max(pos, Math.Min(want, Pos[b + lead] - Gap));
                Moved[b + i] = (byte)(to - pos); Pos[b + i] = (short)to;
                continue;
            }
            int dir = Out[b + i], next;
            if (splitter)
            {
                // Takes turns between the ways that have room right now.
                if (want >= Unit)
                {
                    bool gone = false;
                    for (int t = 0; t < 3 && !gone; ++t)
                    {
                        int k = (turn[c] + t) % 3, other = Outputs(c, k);
                        if (other == ((In[b + i] + 2) & 3)) continue;
                        Moved[b + i] = (byte)(Unit - pos); Out[b + i] = (byte)other;
                        if (HandOver(c, i, other, want - Unit, out _)) { turn[c] = (byte)((k + 1) % 3); gone = true; }
                        else Out[b + i] = (byte)dir;
                    }
                    if (gone) { --i; continue; }
                }
                else if (pos <= Unit / 2 && want > Unit / 2) Out[b + i] = (byte)Choose(c, b + i);
                next = Math.Min(want, Unit);
            }
            else
            {
                HandOver(c, i, dir, -1, out int limit);
                next = Math.Max(pos, Math.Min(want, limit));
                if (next >= Unit)
                {
                    Moved[b + i] = (byte)Math.Max(0, next - pos);
                    if (HandOver(c, i, dir, next - Unit, out _)) { --i; continue; }
                    next = Unit;
                }
            }
            Moved[b + i] = (byte)Math.Max(0, next - pos); Pos[b + i] = (short)next;
        }
    }

    int Outputs(int c, int t) => (Dir[c] + (t == 0 ? 0 : t == 1 ? 3 : 1)) & 3;
    /// <summary>The output of a splitter that the item will likely take, for how it is drawn.</summary>
    int Choose(int c, int slot)
    {
        for (int t = 0; t < 3; ++t)
        {
            int k = (turn[c] + t) % 3, dir = Outputs(c, k), n = Neighbor(c, dir);
            if (n < 0 || dir == ((In[slot] + 2) & 3)) continue;
            bool leads = IsBelt(At[n]) ? !(At[n] == Kind.Belt && Dir[n] == ((dir + 2) & 3)) : owner[n] != 0 && Wants(byId[owner[n]], Items[slot]);
            if (!leads) continue;
            return dir;
        }
        return Dir[c];
    }

    /// <summary>True when the machine would take this item now.</summary>
    public bool Wants(Machine m, Item item)
    {
        switch (m.Kind)
        {
            case Kind.Lander: return true;
            case Kind.Pad: foreach (var (i, n) in Rules.Rocket) if (i == item) return Loaded[(int)item] < n; return false;
            case Kind.Smelter:
                for (int k = 0; k < Rules.Smelting.Length; ++k)
                    if (Rules.Smelting[k].In[0].Item == item)
                        return (m.InItem == item || (m.InA == 0 && !m.Crafting)) && m.InA < 4;
                return false;
            case Kind.Assembler:
                var r = Rules.Assembling[m.Recipe];
                if (r.In[0].Item == item) return m.InA < r.In[0].Count * 3;
                return r.In.Length > 1 && r.In[1].Item == item && m.InB < r.In[1].Count * 3;
            default: return false;
        }
    }

    bool Accept(Machine m, Item item)
    {
        if (!Wants(m, item)) return false;
        switch (m.Kind)
        {
            case Kind.Lander: ++Stock[(int)item]; ++Delivered[(int)item]; break;
            case Kind.Pad: ++Loaded[(int)item]; break;
            case Kind.Smelter:
                for (int k = 0; k < Rules.Smelting.Length; ++k) if (Rules.Smelting[k].In[0].Item == item) m.Recipe = k;
                m.InItem = item; ++m.InA; break;
            case Kind.Assembler:
                if (Rules.Assembling[m.Recipe].In[0].Item == item) ++m.InA; else ++m.InB; break;
        }
        return true;
    }

    /// <summary>Orders the belts downstream first, so that room freed at the front is used in the same tick.</summary>
    void Order()
    {
        ordered = Layout; order.Clear();
        var seen = new bool[Cell]; var chain = new List<int>();
        for (int start = 0; start < Cell; ++start)
        {
            if (seen[start] || !IsBelt(At[start])) continue;
            chain.Clear();
            for (int c = start; c >= 0 && IsBelt(At[c]) && !seen[c]; c = Neighbor(c, Dir[c])) { seen[c] = true; chain.Add(c); }
            for (int i = chain.Count - 1; i >= 0; --i) order.Add(chain[i]);
        }
    }

    // ---------------------------------------------------------------- saving and comparing

    /// <summary>A number that is equal for equal factories.</summary>
    public ulong Hash()
    {
        ulong h = 14695981039346656037;
        void Add(long v) => h = (h ^ (ulong)v) * 1099511628211;
        Add(Time); Add(Battery); Add(ItemCount); Add(GoalIndex);
        foreach (int s in Stock) Add(s);
        foreach (var m in Machines) { Add((int)m.Kind); Add(m.X); Add(m.Z); Add(m.Progress); Add(m.OutCount); Add(m.InA); Add(m.InB); }
        for (int c = 0; c < Cell; ++c)
        {
            if (At[c] == Kind.None) continue;
            Add(c); Add(Dir[c]);
            for (int i = 0; i < Count[c]; ++i) { Add((int)Items[c * Slots + i]); Add(Pos[c * Slots + i]); }
        }
        return h;
    }

    /// <summary>Everything that changes, as flat lists of numbers.</summary>
    public SaveData Store()
    {
        var s = new SaveData { Time = Time, Goal = GoalIndex, Battery = Battery, Calm = Calm, Outcome = (int)Outcome, Stock = [.. Stock], Made = [.. Made], Delivered = [.. Delivered], Loaded = [.. Loaded] };
        var b = new List<int>(); var m = new List<int>();
        for (int c = 0; c < Cell; ++c)
        {
            if (!IsBelt(At[c])) continue;
            b.Add(c); b.Add((int)At[c]); b.Add(Dir[c]); b.Add(turn[c]); b.Add(Count[c]);
            for (int i = 0; i < Count[c]; ++i) { int k = c * Slots + i; b.Add((int)Items[k]); b.Add(Pos[k]); b.Add(In[k]); b.Add(Out[k]); }
        }
        foreach (var x in Machines) m.AddRange([(int)x.Kind, x.X, x.Z, x.Dir, x.Recipe, x.Progress, x.Emit, x.OutCount, (int)x.OutItem, (int)x.InItem, x.InA, x.InB, x.Crafting ? 1 : 0]);
        s.Belts = [.. b]; s.Machines = [.. m];
        return s;
    }

    /// <summary>Fills an empty factory (with its land) from a save.</summary>
    public void Restore(SaveData s)
    {
        for (int c = 0; c < Cell; ++c) { At[c] = Kind.None; owner[c] = 0; Count[c] = 0; }
        Machines.Clear(); byId.Clear(); History.Clear(); nextId = 1; ItemCount = 0;
        Time = s.Time; GoalIndex = s.Goal; Battery = s.Battery; Calm = s.Calm; Outcome = (Outcome)s.Outcome;
        s.Stock.CopyTo(Stock, 0); s.Made.CopyTo(Made, 0); s.Delivered.CopyTo(Delivered, 0); s.Loaded.CopyTo(Loaded, 0);
        for (int i = 0; i < s.Machines.Length; i += 13)
        {
            var v = s.Machines.AsSpan(i, 13);
            var x = Set((Kind)v[0], v[1], v[2], v[3], v[4])!;
            x.Progress = v[5]; x.Emit = v[6]; x.OutCount = v[7]; x.OutItem = (Item)v[8]; x.InItem = (Item)v[9]; x.InA = v[10]; x.InB = v[11]; x.Crafting = v[12] != 0;
        }
        for (int i = 0; i < s.Belts.Length;)
        {
            int c = s.Belts[i++]; var k = (Kind)s.Belts[i++]; int d = s.Belts[i++], t = s.Belts[i++], n = s.Belts[i++];
            Set(k, c % N, c / N, d, 0); turn[c] = (byte)t;
            for (int j = 0; j < n; ++j) { int q = c * Slots + j; Items[q] = (Item)s.Belts[i++]; Pos[q] = (short)s.Belts[i++]; In[q] = (byte)s.Belts[i++]; Out[q] = (byte)s.Belts[i++]; Moved[q] = 0; }
            Count[c] = (byte)n; ItemCount += n;
        }
        ++Layout;
    }
}

/// <summary>What goes into the save file.</summary>
public sealed class SaveData
{
    public int Version { get; set; } = 1;
    public int Time { get; set; }
    public int Goal { get; set; }
    public int Battery { get; set; }
    public bool Calm { get; set; }
    public int Outcome { get; set; }
    public int[] Stock { get; set; } = [];
    public int[] Made { get; set; } = [];
    public int[] Delivered { get; set; } = [];
    public int[] Loaded { get; set; } = [];
    public int[] Belts { get; set; } = [];
    public int[] Machines { get; set; } = [];
}

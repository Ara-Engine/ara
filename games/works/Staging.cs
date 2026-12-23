// Brings the game to moments worth looking at, for pictures, films and checks: ara shot . a.png --do Staging.Factory
using Ara;

public static class Staging
{
    static Works Game => World.Find<Works>()!;
    static Factory Built(int minutes)
    {
        var f = MapGen.New();
        var steps = Blueprint.Steps(); int done = 0;
        for (int i = 0; i < minutes * 3600; ++i) { if (i % 30 == 0) done = Blueprint.Advance(f, steps, done); f.Tick(); }
        return f;
    }
    static void Look(Factory f, float x, float z, float distance, float yaw = 0)
    {
        Game.Adopt(f);
        var map = Game.Hand.Map; map.Focus = new(x, 0, z); map.Distance = distance; map.Yaw = yaw;
    }
    public static void Dunes() => Look(Built(8), -56, -12, 62, 30);
    public static void Close() => Look(Built(9), -20, -27, 17, 35);
    public static void Choosing() { var f = Built(3); Look(f, 14, 14, 44); Game.Hand.Choose(Kind.Assembler); }
    public static void Start() { Game.NewGame(false); }
    public static void Early() => Look(Built(3), -12, -2, 46);
    public static void Smelters() => Look(Built(9), -2, -24, 38);
    public static void Whole() => Look(Built(9), 14, 14, 118, 0);
    public static void Parts() => Look(Built(9), 52, 36, 58, -20);
    public static void Night() => Look(Built(13), -14, 6, 56, 30);
    public static void Storm() { var f = Built(8); while (f.Dust < 900) f.Tick(); Look(f, -6, -10, 52); }
    public static void Rocket() => Look(Built(14), -12, 22, 46, 25);
    public static void Ready() { var f = Built(15); Look(f, -12, 22, 46, 25); }
    public static void Launch() { Ready(); Game.Launch(); }
    public static void Won() { Ready(); Game.F.Launch(); }
    public static void Lost() { var f = Built(9); f.Time = Factory.Deadline - 90; Look(f, -6, -10, 60); }
    public static void Stress() { var f = Stressed(); Look(f, 0, 0, 120); }

    /// <summary>Far more than a game needs: over five thousand items moving and three hundred machines.</summary>
    public static Factory Stressed()
    {
        var f = new Factory { Calm = true };
        for (int i = 1; i < f.Stock.Length; ++i) f.Stock[i] = 1_000_000;
        // Rings of belt, each full of goods that go round for ever.
        for (int ring = 0; ring < 14; ++ring)
        {
            int a = 4 + ring * 2, b = Factory.N - 5 - ring * 2;
            foreach (var (x, z, dir, kind) in f.PlanBelt(Factory.Cells((a, a + 1), (a, b), (b, b), (b, a), (a, a)), 1)) f.Place(kind, x, z, dir);
            f.Place(Kind.Belt, a, a, 0);
        }
        for (int ring = 0; ring < 14; ++ring)
        {
            int a = 4 + ring * 2, b = Factory.N - 5 - ring * 2, n = 0;
            for (int x = a; x <= b && f.ItemCount < 5600; ++x) n += f.Fill(Factory.Index(x, a), (Item)(1 + ring % 13), 2) + f.Fill(Factory.Index(x, b), (Item)(1 + (ring + 5) % 13), 2);
            for (int z = a + 1; z < b && f.ItemCount < 5600; ++z) n += f.Fill(Factory.Index(a, z), (Item)(1 + (ring + 3) % 13), 2) + f.Fill(Factory.Index(b, z), (Item)(1 + (ring + 9) % 13), 2);
        }
        // Three hundred machines in the middle, miners on ore laid for them.
        int made = 0;
        for (int z = 34; z < 94 && made < 300; z += 3)
            for (int x = 34; x < 94 && made < 300; x += 3)
            {
                var kind = (made % 5) switch { 0 => Kind.Miner, 1 => Kind.Smelter, 2 => Kind.Assembler, 3 => Kind.Solar, _ => Kind.Turbine };
                if (kind == Kind.Miner) for (int j = 0; j < 4; ++j) f.Ore[Factory.Index(x + j % 2, z + j / 2)] = Item.IronOre;
                if (f.Place(kind, x, z, 0, made % 7)) ++made;
            }
        return f;
    }
}

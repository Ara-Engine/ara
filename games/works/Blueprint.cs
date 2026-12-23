// A whole factory laid out by code, from the first miner to the loaded rocket. It stands behind the title,
// plays the game through in the tests and sets up pictures.
using System;
using System.Collections.Generic;

public static class Blueprint
{
    /// <summary>One thing to build, waiting until it can be paid.</summary>
    public readonly record struct Step(Kind Kind, int X, int Z, int Dir, int Recipe, (int X, int Z)[]? Path);
    const int Gear = 0, Wire = 1, Circuit = 2, Fuel = 3, Hull = 4, Engine = 5, Computer = 6;

    public static List<Step> Steps()
    {
        var s = new List<Step>();
        void Put(Kind k, int x, int z, int dir = 0, int recipe = 0) => s.Add(new(k, x, z, dir, recipe, null));
        void Belt(params (int, int)[] path) => s.Add(new(Kind.Belt, 0, 0, 0, 0, path));
        void Split(int x, int z, int dir) => Put(Kind.Splitter, x, z, dir);
        void Stub(int x, int z, int dir = 0) => Put(Kind.Belt, x, z, dir);
        void Turbines(int from, int to, int z) { for (int i = from; i < to; ++i) Put(Kind.Turbine, 68 + i * 3, z); }

        // Iron: miners, a line of smelters, plates into the Lander.
        for (int i = 0; i < 3; ++i) Put(Kind.Miner, 50, 60 + i * 2);
        for (int i = 0; i < 4; ++i) { Split(54 + i * 2, 50, 1); Put(Kind.Smelter, 54 + i * 2, 51); Stub(54 + i * 2, 53); }
        Belt((52, 68), (52, 50), (68, 50));
        Belt((54, 54), (96, 54));
        Split(74, 54, 1); Belt((74, 55), (74, 64), (65, 64));
        for (int i = 0; i < 5; ++i) Put(Kind.Solar, 68 + i * 3, 27);
        Turbines(0, 4, 23);
        for (int i = 0; i < 3; ++i) Put(Kind.Miner, 53, 60 + i * 2);
        for (int i = 3; i < 6; ++i) { Put(Kind.Miner, 50, 60 + i * 2); Put(Kind.Miner, 53, 60 + i * 2); }
        Belt((52, 71), (52, 68));
        for (int i = 4; i < 8; ++i) { if (i < 7) Split(54 + i * 2, 50, 1); Put(Kind.Smelter, 54 + i * 2, 51); Stub(54 + i * 2, 53); }
        Stub(68, 50);

        // Copper.
        for (int i = 0; i < 3; ++i) { Put(Kind.Miner, 70, 74 + i * 2); Put(Kind.Miner, 73, 74 + i * 2); }
        for (int i = 0; i < 3; ++i) { if (i < 2) Split(74 + i * 2, 85, 1); Put(Kind.Smelter, 74 + i * 2, 86); Stub(74 + i * 2, 88); }
        Belt((72, 74), (72, 85), (78, 85), (78, 86));
        Belt((74, 89), (81, 89), (81, 99), (73, 99)); Stub(73, 99);
        // The way home, along which everything finished travels to the Lander.
        Belt((106, 67), (68, 67), (68, 65), (65, 65));
        Split(81, 89, 1); Belt((82, 89), (82, 67));                     // copper plates home
        Turbines(4, 9, 23);

        // Gears.
        Put(Kind.Assembler, 88, 69, 0, Gear); Put(Kind.Assembler, 93, 69, 0, Gear); Split(89, 68, 1);
        Split(86, 54, 1); Belt((86, 55), (86, 68), (94, 68), (94, 69));
        Belt((91, 70), (92, 70), (92, 73), (108, 73), (108, 82), (97, 82)); Stub(97, 82, 2);
        Belt((96, 70), (97, 70), (97, 73));
        Split(98, 73, 1); Belt((98, 72), (98, 67));

        // Steel.
        for (int i = 0; i < 4; ++i) { if (i < 3) Split(80 + i * 2, 42, 1); Put(Kind.Smelter, 80 + i * 2, 43); Stub(80 + i * 2, 45); }
        Split(78, 54, 1); Belt((78, 53), (78, 42), (86, 42), (86, 43));
        Belt((80, 46), (107, 46), (107, 86), (103, 86));
        Split(92, 46, 1); Belt((92, 47), (92, 57), (71, 57), (71, 63), (65, 63));   // steel home
        Turbines(4, 10, 19);
        for (int i = 5; i < 10; ++i) Put(Kind.Solar, 68 + i * 3, 27);

        // Circuits from wire and iron plates.
        Put(Kind.Assembler, 84, 93, 0, Circuit); Put(Kind.Assembler, 89, 93, 0, Circuit); Split(85, 92, 1);
        Split(83, 54, 1); Belt((83, 55), (83, 92), (90, 92), (90, 93));
        Put(Kind.Assembler, 72, 100, 0, Wire); Put(Kind.Assembler, 77, 100, 0, Wire);
        Split(78, 99, 3); Stub(73, 103); Stub(78, 103);
        Split(85, 96, 1);
        Belt((73, 104), (82, 104), (82, 96), (90, 96), (90, 95));
        Belt((87, 94), (88, 94), (88, 98), (95, 98), (95, 90), (102, 90)); Stub(102, 90, 2);
        Belt((92, 94), (93, 94), (93, 98));
        Split(95, 91, 2); Belt((94, 91), (87, 91), (87, 67));            // circuits home
        Split(97, 90, 1);

        // Hulls.
        Put(Kind.Assembler, 97, 59, 0, Hull); Put(Kind.Assembler, 102, 59, 0, Hull); Split(103, 58, 3);
        Split(107, 58, 0); Belt((106, 58), (98, 58), (98, 59));
        Belt((100, 60), (101, 60), (101, 67)); Belt((105, 60), (106, 60), (106, 67));

        // Engines from steel and gears.
        Put(Kind.Assembler, 96, 79, 0, Engine); Put(Kind.Assembler, 101, 79, 0, Engine);
        Split(102, 78, 3); Split(102, 82, 3);
        Split(107, 78, 0); Belt((106, 78), (97, 78), (97, 79));
        Belt((99, 80), (100, 80), (100, 68), (100, 67)); Belt((104, 80), (105, 80), (105, 67));

        // Flight computers from circuits and steel.
        Put(Kind.Assembler, 96, 87, 0, Computer); Put(Kind.Assembler, 101, 87, 0, Computer);
        Split(102, 86, 3); Belt((103, 86), (97, 86), (97, 87));
        Belt((99, 88), (100, 88), (100, 81)); Belt((104, 88), (105, 88), (105, 81));
        Turbines(10, 14, 19);

        // Fuel from the ice, far to the north-west.
        for (int i = 0; i < 4; ++i) { Put(Kind.Miner, 34, 88 + i * 2); Put(Kind.Miner, 37, 88 + i * 2); }
        for (int i = 0; i < 3; ++i) { if (i < 2) Split(41 + i * 5, 86, 1); Put(Kind.Assembler, 40 + i * 5, 87, 0, Fuel); Stub(41 + i * 5, 90); }
        Belt((36, 95), (36, 86), (51, 86), (51, 87));
        Belt((41, 91), (60, 91), (60, 64), (63, 64));
        for (int i = 0; i < 5; ++i) Put(Kind.Battery, 68 + i * 3, 31);
        Turbines(9, 14, 23);

        Put(Kind.Pad, 54, 73);

        // Stocked up: close the taps into the Lander, so that everything goes to the rocket's parts.
        Stub(74, 54, 1); Stub(92, 46, 1); Stub(98, 73, 1); Stub(95, 91, 2);
        return s;
    }

    /// <summary>Builds what can be paid for now. Returns how many steps are done.</summary>
    public static int Advance(Factory f, List<Step> steps, int done, ICollection<string>? failed = null)
    {
        while (done < steps.Count)
        {
            var step = steps[done];
            if (step.Path != null)
            {
                var plan = f.PlanBelt(Factory.Cells(step.Path), 0);
                int need = 0;
                foreach (var p in plan) need += f.Price(p.Kind, Item.IronPlate);
                if (f.Stock[(int)Item.IronPlate] < need) return done;
                foreach (var (x, z, dir, kind) in plan) f.Place(kind, x, z, dir);
            }
            else
            {
                if (!f.CanPay(step.Kind)) return done;
                if (!f.Place(step.Kind, step.X, step.Z, step.Dir, step.Recipe))
                    failed?.Add($"{step.Kind} at {step.X},{step.Z}: {f.Forbidden(step.Kind, step.X, step.Z) ?? "already there"}");
            }
            ++done;
        }
        return done;
    }

    /// <summary>Lays the factory out at once. With finished false only its first half, as the title shows it.</summary>
    public static void Build(Factory f, bool finished)
    {
        var steps = Steps();
        if (!finished) steps = steps.GetRange(0, steps.Count * 2 / 3);
        for (int i = 1; i < f.Stock.Length; ++i) f.Stock[i] += 5000;
        Advance(f, steps, 0);
        for (int i = 1; i < f.Stock.Length; ++i) f.Stock[i] = Math.Max(0, f.Stock[i] - 5000);
    }
}

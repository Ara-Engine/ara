/// <summary>Plays by code: where a sensible player would build. The tests and the staged pictures use it.</summary>
static class Autoplay
{
    /// <summary>Free places, best first: the more road within range of the place, the better.</summary>
    public static List<Vector3> Spots(Match match, float range = 11)
    {
        var road = new List<Vector3>();
        for (float m = Route.Entry + 10; m < Route.Length; m += 2) road.Add(Route.Pose(m).at);
        var found = new List<(Vector3 at, int score)>();
        for (float x = -Level.Field.X; x <= Level.Field.X; x += 2)
            for (float z = -Level.Field.Y; z <= Level.Field.Y; z += 2)
            {
                var at = Level.Land.On(x, z);
                if (match.Forbidden(at) != null) continue;
                int score = road.Count(p => Vector2.Distance(new(p.X, p.Z), new(x, z)) <= range);
                if (score > 0) found.Add((at, score));
            }
        return found.OrderByDescending(f => f.score).Select(f => f.at).ToList();
    }

    static readonly Kind[] Order = [Kind.Archer, Kind.Archer, Kind.Bombard, Kind.Frost, Kind.Archer, Kind.Bombard,
        Kind.Archer, Kind.Frost, Kind.Bombard, Kind.Archer, Kind.Bombard, Kind.Archer, Kind.Frost, Kind.Bombard];

    /// <summary>Spends what it can: first widens the defence, then improves the oldest towers.</summary>
    public static void Spend(Match match)
    {
        while (true)
        {
            int built = match.Towers.Count;
            var upgrade = match.Towers.Where(t => !t.Best).OrderBy(t => t.Level).FirstOrDefault();
            bool widen = built < Order.Length && (upgrade == null || built < 3 + match.Wave);
            if (widen)
            {
                var spot = Spots(match).FirstOrDefault();
                if (spot == default || match.Build(Order[built], spot) == null) return;
            }
            else if (upgrade == null || !match.Upgrade(upgrade)) return;
        }
    }
}

/// <summary>
/// Words after the options put the game into a state worth a picture:
/// play, wave=6 (send that wave at once), towers=9, gold=500, lost, won.
/// </summary>
static class Staging
{
    public static void Apply(Match match)
    {
        var words = App.Arguments;
        int Number(string name, int other) => words.FirstOrDefault(w => w.StartsWith(name + "="))?[(name.Length + 1)..] is { } v ? int.Parse(v) : other;
        if (!words.Contains("play")) return;
        match.Begin();
        int towers = Number("towers", 0), wave = Number("wave", 0);
        if (towers > 0 || wave > 0)
        {
            match.Rig(wave: Math.Max(0, wave - 1), gold: Number("gold", 100000));
            for (int i = 0; i < towers; ++i) match.Build((Kind)(i % 3), Autoplay.Spots(match)[0]);
            for (int i = 0; i < towers / 2; ++i) match.Upgrade(match.Towers[i]);
            for (int i = 0; i < towers / 4; ++i) match.Upgrade(match.Towers[i]);
        }
        match.Rig(gold: Number("gold", towers > 0 ? 340 : 260));
        if (wave > 0) match.CallWave();
        // The end screens: one attacker at the gate with one life left, or nothing left to send.
        if (words.Contains("lost")) { match.Rig(wave: 3, lives: 1); match.Spawn(Breed.Goblin, Route.Length - 2); }
        if (words.Contains("won")) match.Rig(wave: Match.Waves.Length);
        // A mixed crowd that is already on its way: at=90 puts its head that many metres along the road
        if (Number("at", 0) is > 0 and var head)
        {
            var rng = new Rng(3); Breed[] crowd = [Breed.Goblin, Breed.Raider, Breed.Goblin, Breed.Knight, Breed.Raider, Breed.Goblin, Breed.Hound];
            for (int i = 0; i < 42; ++i) match.Spawn(crowd[i % 7], head - i * .75f - rng.Range(0, .6f)); match.Spawn(Breed.Ogre, head - 36);
        }
    }
}

/// <summary>Plays the knight as one of the engine's minds would: fights who it sees, drinks when hurt, and carries the fire to the next bowl. For tests, and for pictures with the word "auto".</summary>
static class Autoplay
{
    public static Mind On(Quest q, float skill = 1)
    {
        var hero = q.Hero; hero.Fighter.Control = hero.View.Control = false; return hero.Node.Add<Mind>(m =>
        {
            m.Band = "ours"; m.Skill = skill; m.Bravery = 1; m.Run = 5;
            m.When(x => World.All<Fireline>().Any(f => f.From(x.Position) is > 0 and < 1.1f) && !hero.Fighter.Slips).Do("roll through the fire", x => { if (World.All<Fireline>().FirstOrDefault() is { } f) hero.Fighter.Dodge(f.Position - x.Position); });
            m.When(x => hero.Life.Share < .5f && hero.Offer == "Drink" && !hero.Fighter.Busy).Do("drink", _ => hero.Use());
            m.When(x => x.Sees).Fight();
            m.When(x => x.Lost && x.Unseen < 5).Chase();
            m.Otherwise.Do("carry the fire up", x => { hero.View.Yaw += Maths.AngleDelta(hero.View.Yaw * Maths.Degrees, x.Node.Angles.Y * Maths.Degrees) / Maths.Degrees * .03f; if (q.Lit >= q.Fires.Count) return; var next = q.Fires[q.Lit]; if (Vector3.Distance(next.Position, x.Position) > 2.2f * next.Size) x.Go(next.Position, true); else { x.Halt(); if (hero.Offer == "Light the fire") hero.Use(); } });
        });
    }
}

static class Tests
{
    static Quest Fresh(int lit) { World.Clear(); var q = Climb.Make(); q.Begin(lit); App.Simulate(.2f); return q; }
    /// <summary>Plays from one fire to the next and tells how it went.</summary>
    static void Reach(int fire, float seconds)
    {
        var q = Fresh(fire - 1); Autoplay.On(q); int falls = q.Saved.Falls, foes = q.Foes.Count; double began = Time.Now; float least = 1;
        while (Time.Now - began < seconds && q.Lit < fire) { App.Simulate(.5f); least = MathF.Min(least, q.Hero.Life.Share); if (q.Saved.Falls > falls) { Log.Info($"fell at {Time.Now - began:0} s, {q.Foes.Count(f => !f.mind.Alive || f.mind.Life.Dead)} of {foes} beaten"); falls = q.Saved.Falls; App.Simulate(4); Autoplay.On(q); } }
        var m = q.Hero.Get<Mind>(); Log.Info($"fire {fire}: {Time.Now - began:0} s, lowest life {least:0.00}, {q.Hero.Flask} sips left, {q.Foes.Count(f => !f.mind.Alive || f.mind.Life.Dead)} of {q.Foes.Count} beaten, Bran {q.Bran.Mind.Life.Share:0.00}, at {q.Hero.Position}, {m?.Wants}");
        Check.That(q.Lit >= fire, $"fire {fire} burns (at {q.Hero.Position}, {m?.Wants}, {m?.Knows})");
    }
    [Test] static void TheRoadLeadsToTheGate() => Reach(1, 120);
    [Test] static void ThroughTheCourt() => Reach(2, 200);
    [Test] static void ThroughTheCloister() => Reach(3, 200);
    [Test] static void OverTheBridge() => Reach(4, 200);
    [Test] static void TheAbbotFallsAndTheGreatFireBurns() { Reach(5, 420); Check.That(Quest.Now!.Phase is Phase.Ending or Phase.End, "the ending begins"); App.Simulate(40); Check.That(Quest.Now!.Phase == Phase.End && Quest.Now.Saved.Lit == 0, "and ends, and the next climb starts from the road"); }

    [Test] static void OneWakesAtTheLastFire()
    {
        var q = Fresh(2); int falls = q.Saved.Falls; q.Hero.Node.Teleport(new(0, Abbey.Garth + .1f, 24)); q.Hero.Flask = 0; q.Hero.Life.Take(new(999, q.Hero.Position)); App.Simulate(.5f);
        Check.That(q.Phase == Phase.Fallen && q.Saved.Falls == falls + 1, "the fall is counted"); App.Simulate(4);
        Check.That(q.Phase == Phase.Playing && !q.Hero.Life.Dead && q.Hero.Flask == Knight.Sips && Vector3.Distance(q.Hero.Position, q.Fires[1].Position) < 4, $"awake at the second fire, with a full flask ({q.Hero.Position})");
        q.Hero.Node.Teleport(new(-26, Abbey.Court - 3, -40)); App.Simulate(6); Check.That(q.Saved.Falls == falls + 2, "falling off the mountain counts as well");
    }
    [Test] static void FiresWakeWhoSitsBeyondThem()
    {
        var q = Fresh(0); Check.That(q.Bran.Mind.Wants.Contains("cold fire") && q.Foes.All(f => f.mind.Get<Embers>()!.Cold == f.stage > 0), "beyond the first fire everybody is cold, and Bran waits");
        foreach (var (stage, m) in q.Foes) if (stage == 0) m.Node.Destroy(); q.Hero.Node.Teleport(new(-3, Abbey.Court + .1f, -52.6f)); App.Simulate(.3f); Check.That(q.Hero.Offer == "Light the fire", $"the bowl can be lit ({q.Hero.Offer})");
        q.Hero.Use(); App.Simulate(5); Check.That(q.Foes.All(f => !f.mind.Alive || f.mind.Get<Embers>()!.Cold == f.stage > 1), "its warmth wakes the court and nobody else"); q.Hero.Node.Teleport(new(-1, Abbey.Court + .1f, -61)); App.Simulate(6); Check.That(q.Bran.Mind.Wants.StartsWith("follow") || q.Bran.Mind.Wants.StartsWith("fight"), $"and Bran comes along ({q.Bran.Mind.Wants})");
    }
    [Test] static void TheAbbotGetsWorseTwice()
    {
        var q = Fresh(4); var a = q.Abbot; q.Hero.Life.Immune = true; q.Hero.Node.Teleport(new(0, Abbey.Nave + .1f, 86)); App.Simulate(3); Check.That(a.Awake && a.Stage == 0 && q.Foes.Count == 0, "he wakes when somebody comes near");
        a.Life.Take(new(a.Life.Max * .4f, a.Position)); App.Simulate(4); Check.That(a.Stage == 1 && q.Foes.Count == 2, "then two brothers rise"); a.Life.Take(new(a.Life.Max * .35f, a.Position)); App.Simulate(4); Check.That(a.Stage == 2, "and at last everything is faster");
        a.Life.Take(new(9999, a.Position)); App.Simulate(2); Check.That(q.Foes.All(f => !f.mind.Alive || f.mind.Life.Dead) && Nav.Path(q.Hero.Position, new(0, Abbey.Nave - 1, 66)) != null, "with him the brothers fall and the portal opens");
    }
    /// <summary>Without a pad or a mouse in hand: what the keys do.</summary>
    [Test] static void KeysFight()
    {
        var q = Fresh(0); foreach (var (_, m) in q.Foes) m.Node.Destroy(); q.Foes.Clear(); App.Simulate(.2f); var seen = new List<string>(); q.Hero.Fighter.Began += seen.Add;
        Input.Script("Mouse1@0.1,Mouse1@0.5,E@2.2,Space@4,W@4-4.4"); App.Simulate(6); Check.That(seen.Contains("slash") && seen.Contains("backslash") && seen.Contains("cleave") && seen.Any(s => s is "hop" or "roll"), $"two light blows, a heavy one, a dodge ({string.Join(" ", seen)})");
    }
}

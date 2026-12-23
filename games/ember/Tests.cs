/// <summary>Plays the knight as one of the engine's minds would: fights who it sees, drinks when hurt, and carries the fire to the next bowl. For tests, and for pictures with the word "auto".</summary>
static class Autoplay
{
    public static Mind On(Quest q, float skill = 1)
    {
        var hero = q.Hero; hero.Fighter.Control = hero.View.Control = false; return hero.Node.Add<Mind>(m =>
        {
            m.Band = "ours"; m.Skill = skill; m.Bravery = 1; m.Run = 5;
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
        while (Time.Now - began < seconds && q.Lit < fire) { App.Simulate(.5f); least = MathF.Min(least, q.Hero.Life.Share); if (q.Saved.Falls > falls) { Log.Info($"fell at {Time.Now - began:0} s, {q.Foes.Count(f => !f.mind.Alive || f.mind.Life.Dead)} of {foes} beaten"); falls = q.Saved.Falls; Autoplay.On(q); } }
        var m = q.Hero.Get<Mind>(); Log.Info($"fire {fire}: {Time.Now - began:0} s, lowest life {least:0.00}, {q.Hero.Flask} sips left, {q.Foes.Count(f => !f.mind.Alive || f.mind.Life.Dead)} of {q.Foes.Count} beaten, Bran {q.Bran.Mind.Life.Share:0.00}, at {q.Hero.Position}, {m?.Wants}");
        Check.That(q.Lit >= fire, $"fire {fire} burns (at {q.Hero.Position}, {m?.Wants}, {m?.Knows})");
    }
    [Test] static void TheRoadLeadsToTheGate() => Reach(1, 90);
    [Test] static void ThroughTheCourt() => Reach(2, 150);
    [Test] static void ThroughTheCloister() => Reach(3, 150);
    [Test] static void OverTheBridge() => Reach(4, 150);
    [Test] static void TheAbbotFallsAndTheGreatFireBurns() { Reach(5, 260); Check.That(Quest.Now!.Phase is Phase.Ending or Phase.End, "the ending begins"); }
}

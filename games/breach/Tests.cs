/// <summary>The fight and the way things fall, played without a picture: ara test breach.</summary>
static class BreachTests
{
    static Soldier Begin(float x, float z)
    {
        World.Clear(); Base.Make(); var s = World.Spawn<Soldier>(Base.On(x, z, .05f)); World.Spawn<Mission>(); App.Simulate(.2f); return s;
    }
    [Test] static void TheFilmEndsInThePlayersEyes()
    {
        World.Clear(); Base.Make(); var post = World.Spawn<Guard>(Base.On(-4.8f, -35), g => { g.Post = true; g.Yaw = 175; }); Vector3 eye = default; void Begin() { eye = Camera.Main!.Position; World.Spawn<Soldier>(Base.On(Base.Start.X, Base.Start.Z, .05f), s => s.Node.Rotation = Maths.Yaw(14)); World.Spawn<Mission>(default, m => m.Fade = false); }
        var film = Intro.Play(Begin); App.Simulate(7); var see = (post.Position + Vector3.UnitY - Camera.Main!.Position).Unit(); Check.That(Vector3.Dot(see, Camera.Main.Node.Forward) > .99f, "the second shot shows the guard at the gate");
        App.Simulate(film.Film!.Length - 7 + .5f); Check.That(!Film.Showing && World.Find("Scout") == null, "the film ends and takes its actor along"); Check.That(Soldier.Me != null && Vector3.Distance(eye, Soldier.Me.View.Camera.Position) < .1f, $"where the player's eyes are, {Vector3.Distance(eye, Soldier.Me!.View.Camera.Position):0.00} m away");
        World.Clear(); Base.Make(); Intro.Play(Begin); App.Simulate(2); Input.Script("Space@0-1"); App.Simulate(1.5f); Check.That(!Film.Showing && Soldier.Me != null, "holding Space skips it");
    }
    static void Charge(Node on, Vector3 at) { var n = World.Spawn("Charge", at); n.Add<Explosive>(e => { e.Radius = 6.5f; e.Damage = 170; e.Force = 27; e.From = Soldier.Me!.Node; }); n.Get<Explosive>()!.Explode(); }

    [Test] static void GuardsFightBack()
    {
        var me = Begin(0, -62); me.Life.Regain = 0; var g = World.Spawn<Guard>(Base.On(-2, -44), g => { g.Post = true; g.Yaw = 180; }); float spent = 0;
        for (int i = 0; i < 60 && me.Life.Share == 1; ++i) { App.Simulate(.25f); spent += .25f; }
        Check.That(me.Life.Share < 1, "a guard hits someone standing in the open within 15 seconds"); Log.Info($"first hit after {spent:0.0} s");
        me.Life.Immune = true; App.Simulate(6); Check.That(Guard.Fighting, "and keeps fighting");
        g.Get<Health>()!.Take(new(500, g.Position + Vector3.UnitY, default, me.Node)); App.Simulate(2); Check.That(g.Get<Health>()!.Dead && g.Get<Ragdoll>()!.Limp, "until it falls");
    }
    [Test] static void AChargeOpensTheWall()
    {
        Begin(-30, -60); var from = Base.On(-20, -44); var to = Base.On(-20, -30);
        Check.That(Physics.Ray(from + Vector3.UnitY, to - from, out var hit, 14) && hit.Node!.Name == "Wall", "the wall stands"); Charge(hit.Node!, hit.Point - Vector3.UnitZ * .1f); App.Simulate(4);
        Check.That(Physics.Clear(from + Vector3.UnitY * 1.2f, to + Vector3.UnitY * 1.2f, Layers.Only(Layers.World)), "one can see through"); Check.That(Nav.Path(from, to) is { } way && Length(from, way) < 24, "and walk through");
    }
    static float Length(Vector3 from, List<Vector3> way) { float l = 0; foreach (var p in way) { l += Vector3.Distance(from, p); from = p; } return l; }
    [Test] static void TheMastFallsAndTheMissionEnds()
    {
        var me = Begin(-10, -60); var mast = Base.Mast; float top = 36; Charge(mast.Node, mast.Position + new Vector3(1.9f, .6f, 0)); App.Simulate(.5f); Check.That(!mast.Down, "one charge is not enough"); Charge(mast.Node, mast.Position + new Vector3(0, .6f, -1.9f)); Check.That(mast.Down, "two are");
        App.Simulate(9); foreach (var b in World.All<Body>()) if (b.Node.Name == "Mast") top = MathF.Min(top, b.Center.Y - mast.Position.Y); Check.That(World.All<Body>().Where(b => b.Node.Name == "Mast").All(b => b.Center.Y - mast.Position.Y < 9), "it lies on the ground");
        me.Node.Position = Base.On(Base.Exit.X, Base.Exit.Z, .1f); App.Simulate(1); Check.That(Mission.Over, "and the way out ends the mission");
    }
    [Test] static void TowersFallWithTheirGuards()
    {
        Begin(-10, -80); var tower = World.Everything().First(n => n.Name == "Watchtower"); var guard = Guard.All.MinBy(g => Vector3.Distance(g.Position, tower.Position))!; float high = guard.Position.Y; Check.That(guard.Get<Character>()!.Grounded, "the guard stands on the platform");
        Charge(tower, tower.Position - Vector3.UnitY * 4.2f); App.Simulate(4); Check.That(!tower.Alive || tower.Position.Y < high - 2, "the platform came down"); Check.That(guard.Get<Health>()!.Dead, "with whoever stood on it");
    }
    [Test] static void HousesFallWhenTheirWallsAreGone()
    {
        Begin(-10, -80); var slabs = World.Everything().Where(n => n.Name == "Slab" && Vector3.Distance(n.Position.Flat(), new(-2, 0, 20)) < 8 && n.Position.Y > Base.On(-2, 20).Y + 4).ToList(); Check.That(slabs.Count == 5, $"the roof has 5 parts, found {slabs.Count}"); float roof = slabs.Average(s => s.Position.Y);
        for (int i = 0; i < 6; ++i) { Charge(null!, Base.On(-8 + i % 3 * 6, i < 3 ? 15.2f : 24.8f, 1)); App.Simulate(.3f); } App.Simulate(5);
        int fell = slabs.Count(s => !s.Alive || s.Position.Y < roof - 1); Check.That(fell >= 3, $"most of the roof is down, {fell} of 5");
    }
    [Test] static void FuelBurnsInAChain()
    {
        Begin(-10, -80); var fuel = World.Everything().Where(n => n.Name == "Fuel tank").ToList(); Check.That(fuel.Count == 2, "two tanks"); Explosive.Blast(fuel[0].Position + new Vector3(0, 1, -2), 6.5f, 420, 20);
        App.Simulate(2); Check.That(!fuel[0].Alive, "the tank that was hit goes up"); Check.That(!fuel[1].Alive, "and takes the other with it");
    }
}

static class Tests
{
    static Match Fresh()
    {
        World.Clear();
        var match = Bastion.Make();
        App.Simulate(.1f);
        match.Begin();
        return match;
    }

    /// <summary>Plays on until the game is decided, building between steps when asked to.</summary>
    static void Play(Match match, bool build)
    {
        for (int i = 0; i < 1200 && match.Phase == Phase.Playing; ++i)
        {
            if (build) Autoplay.Spend(match);
            if (match.CanCall && match.Attackers.Count == 0) match.CallWave();
            App.Simulate(1);
        }
    }

    [Test] static void TowersWinTheWholeGame()
    {
        var match = Fresh();
        Play(match, build: true);
        Log.Info($"ended {match.Phase} in wave {match.Wave} with {match.Lives} lives, {match.Gold} gold, {match.Towers.Count} towers, peak {match.Peak} attackers, {Time.Now:0} s");
        Check.That(match.Phase == Phase.Won, $"the keep holds (was {match.Phase} in wave {match.Wave})");
        Check.That(match.Peak >= 60, $"at least 60 walk at once (peak {match.Peak})");
    }

    [Test] static void NothingBuiltLoses()
    {
        var match = Fresh();
        Play(match, build: false);
        Check.That(match.Phase == Phase.Lost && match.Lives == 0, $"the keep falls (was {match.Phase} with {match.Lives} lives)");
        Check.That(match.Kills == 0, "nobody dies without towers");
    }

    [Test] static void BuildingFollowsTheRules()
    {
        var match = Fresh();
        var road = Route.Pose(Route.Length * .5f).at;
        Check.That(match.Build(Kind.Archer, road) == null, "no tower on the road");
        var spot = Autoplay.Spots(match)[0];
        var tower = match.Build(Kind.Archer, spot)!;
        Check.That(match.Towers.Count == 1 && match.Gold == 190, "a tower costs gold");
        Check.That(match.Build(Kind.Archer, spot) == null, "no two towers in one place");
        Check.That(match.Upgrade(tower) && tower.Level == 1, "it can be improved");
        match.Sell(tower);
        Check.That(match.Gold == 130 + 91 && match.Towers.Count == 0, $"selling gives most of it back ({match.Gold})");
    }

    /// <summary>A click at a place in interface units, played like a hand would: move, then press.</summary>
    static void Click(float x, float y)
    {
        Input.Script($"At={x:0}:{y:0}@0-0.2, Mouse1@0.4"); App.Simulate(.7f);
    }

    static void Click(string button) { Input.Script($"Click={button}@0-0.25"); App.Simulate(.3f); }

    [Test] static void TheHandBuildsUpgradesAndSells()
    {
        var match = Fresh();
        App.Simulate(1);
        var spot = Autoplay.Spots(match)[0];
        Click("Watchtower");
        var p = Camera.ToScreen(spot);
        Click(p.X, p.Y);
        Check.That(match.Towers.Count == 1, $"one tower after two clicks (there are {match.Towers.Count})");
        Click(p.X, p.Y);                                  // pick it
        Input.Script("U@0");
        App.Simulate(.3f);
        Check.That(match.Towers[0].Level == 1, "U upgrades the picked tower");
        Input.Script("X@0");
        App.Simulate(.3f);
        Check.That(match.Towers.Count == 0, "X sells it");
    }

    [Test] static void TheCameraPansAndZooms()
    {
        Fresh();
        App.Simulate(.5f);
        var map = World.Find<MapCamera>()!;
        var (focus, distance) = (map.Focus, map.Distance);
        Input.Script("D@0-0.5, Wheel=2@0.2");
        App.Simulate(1);
        Check.That(map.Focus.X > focus.X + 5, $"D moves east ({focus.X:0} to {map.Focus.X:0})");
        Check.That(map.Distance < distance - 5, $"the wheel comes closer ({distance:0} to {map.Distance:0})");
    }

    [Test] static void MenusWorkWithMouseAndKeys()
    {
        World.Clear();
        var match = Bastion.Make();
        App.Simulate(.5f);
        Click("Play");
        Check.That(match.Phase == Phase.Playing, "Play starts a game");
        Input.Script("Escape@0");
        App.Simulate(.3f);
        Check.That(PauseMenu.Showing && Time.Scale == 0, "Escape pauses");
        Input.Script("Escape@0");
        App.Simulate(.3f);
        Check.That(!PauseMenu.Showing && Time.Scale == 1, "Escape again carries on");
        match.Rig(lives: 1);
        match.Spawn(Breed.Goblin, Route.Length - 2);
        App.Simulate(2.5f);
        Check.That(match.Phase == Phase.Lost, "the last life is lost");
        Click("Again");
        Check.That(match.Phase == Phase.Playing && match.Lives == 20 && match.Gold == 260, "Again starts afresh");
        match.Build(Kind.Archer, Autoplay.Spots(match)[0]);
        Input.Script("Escape@0");
        App.Simulate(.5f);
        Click("Start over");
        Check.That(match.Towers.Count == 0 && match.Gold == 260 && !PauseMenu.Showing, "Start over clears the field");
        Input.Script("Escape@0");
        App.Simulate(.5f);
        Click("Main menu");
        Check.That(match.Phase == Phase.Menu, "Main menu goes back to the title");
    }
}

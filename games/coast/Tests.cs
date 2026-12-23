/// <summary>Whole races without a picture: a lap of eight cars takes a few seconds. Run them with: ara test coast</summary>
public static class Tests
{
    [Test] static void NothingPokesThroughTheRoad()
    {
        var track = World.Spawn<Track>().Ready(); App.Simulate(.2f); int bad = 0; float worst = 0;
        for (float s = 0; s < track.Length; s += 4) for (float x = -5.2f; x <= 5.3f; x += 1.3f)
        {
            var at = track.Road.On(s, x); if (!Physics.Ray(at + Vector3.UnitY * 1.5f, -Vector3.UnitY, out var hit, 3)) { ++bad; continue; }
            float over = hit.Point.Y - at.Y; if (MathF.Abs(over) < .06f && hit.Node?.Name == "Road") continue;
            ++bad; worst = MathF.Max(worst, over); if (bad < 20) Log.Info($"{s:0} m, {x:0.0} m right of the middle: {hit.Node?.Name} {over:0.00} m higher");
        }
        Check.That(bad == 0, $"{bad} places are covered, up to {worst:0.00} m deep");
    }
    [Test] static void TwoAtOneScreenFinishALapInTheDry() => Lap(0, 2);
    [Test] static void EveryoneFinishesALapInTheRain() => Lap(2);
    [Test] static void EveryoneFinishesALapInAStorm() => Lap(3);
    static void Lap(int weather, int people = 1)
    {
        var track = World.Spawn<Track>().Ready(); var race = World.Spawn<Race>(default, r => { r.Track = track; r.Demo = true; r.Settings = new() { Weather = weather, People = people, Laps = people > 1 ? 1 : 3 }; }); App.Simulate(.1f);
        var off = new Dictionary<Racer, float>(); const float step = .25f;
        for (float t = 0; t < 150; t += step) { App.Simulate(step); foreach (var r in race.Racers) if (r.Car.Vehicle.Wheels.Count(w => w.Grounded && w.Ground.Rolling > .03f) >= 2) off[r] = off.GetValueOrDefault(r) + step; }
        Check.That(race.Players.Count == people && (people == 1 || race.Phase == Phase.Finished && race.Players.TrueForAll(p => p.Finished > 0)), "The race ends when all of its people are through");
        foreach (var r in race.Racers) Log.Info($"{r.Place} {r.Name,-10} best lap {Race.Clocked(r.Best)}, {off.GetValueOrDefault(r):0.0} s beside the road");
        foreach (var r in race.Racers) { Check.That(r.Best is > 90 and < 145, $"{r.Name} needed {r.Best:0} s for a lap"); Check.That(off.GetValueOrDefault(r) < 10, $"{r.Name} spent {off.GetValueOrDefault(r):0} s beside the road"); }
    }
}

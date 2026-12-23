/// <summary>Worlds of blocks.</summary>
static class BlockTests
{
    static Blocks Flat(int high = 10) => World.Blocks(1, c => { for (int z = 0; z < c.Size; ++z) for (int x = 0; x < c.Size; ++x) { c.Fill(c.X + x, c.Z + z, 0, high - 1, Block.Stone); c.Set(c.X + x, high - 1, c.Z + z, Block.Grass); } });

    [Test] static void OneStandsOnBlocksUntilTheyAreGone()
    {
        var b = Flat(); var ball = World.Ball(new(.5f, 12, .5f), .3f).Get<Body>()!; App.Simulate(1.5f); Check.Near(ball.Position.Y, 10.3f, .05f, "The ball lies on the grass");
        Check.That(b.Pick(new(3.5f, 14, .5f), new(-3, -4, 0), out var hit, 9) && hit.Block == Block.Grass && hit.At == new Vector3(.5f, 9.5f, .5f) && hit.Normal == Vector3.UnitY, $"The block under the crosshair is {hit}");
        Check.That(!b.Place(hit, Block.Planks), "One cannot build where something stands"); Check.That(b.Break(hit.At) == Block.Grass && b.At(hit.At) == null, "It breaks at once"); App.Simulate(1);
        Check.Near(ball.Position.Y, 9.3f, .05f, "and the ball falls into the hole"); Check.Near(b.Top(.5f, .5f), 9, .01f, "The new height"); Check.That(b.Break(new(.5f, -1, .5f)) == null, "Under the world is nothing to break");
        // On the line between two columns both sides are made anew
        b.Fill(new(31.5f, 9.5f, 4.5f), new(32.5f, 7.5f, 4.5f), null); App.Simulate(.2f); Check.That(Physics.Ray(new(31.9f, 12, 4.5f), -Vector3.UnitY, out var ray) && MathF.Abs(ray.Point.Y - 7) < .01f && Physics.Ray(new(32.1f, 12, 4.5f), -Vector3.UnitY, out ray) && MathF.Abs(ray.Point.Y - 7) < .01f, "A trench over the border");
        Check.That(Physics.Ray(new(32, 8.5f, 4.5f), Vector3.UnitX, out ray, 5) && MathF.Abs(ray.Point.X - 33) < .01f, "with a wall at its end");
    }
    [Test] static void ASeedMakesOneWorld()
    {
        var a = World.Blocks(7); var places = Enumerable.Range(0, 300).Select(i => new Vector3(i * 37 % 211 - 100.5f, 0, i * 53 % 197 - 90.5f)).ToArray(); var tops = places.Select(p => a.Top(p.X, p.Z)).ToArray(); int trees = 0;
        for (int x = -48; x < 80; ++x) for (int z = -48; z < 80; ++z) for (int y = 40; y < 100; ++y) if (a.At(new(x + .5f, y, z + .5f)) == Block.Trunk && a.At(new(x + .5f, y + 1, z + .5f)) != Block.Trunk) { ++trees; Check.That(a.At(new(x + 1.5f, y, z + .5f)) is { Form: BlockForm.Leaves } or { Name: "Trunk" } || a.At(new(x - .5f, y, z + .5f)) is { Form: BlockForm.Leaves }, $"The tree at {x} {z} has its crown on both sides of a border"); }
        Check.That(trees > 10, $"There are {trees} trees"); a.Node.Destroy(); App.Simulate(.1f); var b = World.Blocks(7); Check.That(places.Select(p => b.Top(p.X, p.Z)).SequenceEqual(tops), "The same seed gives the same land"); b.Node.Destroy(); App.Simulate(.1f);
        var other = World.Blocks(8); Check.That(!places.Select(p => other.Top(p.X, p.Z)).SequenceEqual(tops), "another seed another one");
    }
    [Test] static void WaterRunsIntoWhatIsOpened()
    {
        var b = Flat(); b.Fill(new(.5f, 9.5f, .5f), new(4.5f, 8.5f, 4.5f), Block.Water); App.Simulate(1); Check.That(b.At(new(6.5f, 9.5f, 2.5f)) == Block.Grass, "It stays in its basin");
        b.Break(new(5.5f, 9.5f, 2.5f)); b.Break(new(6.5f, 9.5f, 2.5f)); b.Break(new(6.5f, 8.5f, 2.5f)); App.Simulate(2);
        Check.That(b.At(new(5.5f, 9.5f, 2.5f)) == Block.Water && b.At(new(6.5f, 8.5f, 2.5f)) == Block.Water, "It runs along the ditch and down"); Check.That(b.At(new(8.5f, 10.5f, 2.5f)) == null, "but not up onto the land");
    }
}

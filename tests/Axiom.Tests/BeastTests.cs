using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Axiom.Sim;
using Axiom.Sim.Wild;
using Xunit;

namespace Axiom.Tests;

/// <summary>Fish, frogs, butterflies, dogs and cats: how they move, and that they stay where they belong.</summary>
public class BeastTests
{
    private static GameWorld World(float x, float z, float hour = 11)
    {
        var map = VillageTests.Valley();
        (map.Start, map.Hour) = (new(x, z), hour);
        return new(map, VillageTests.Models.Value);
    }

    private static BeastBody Body(string name) => new(BakedModel.Load(Repo.Model("beasts/" + name), levels: false).Rig!);

    [Fact]
    public void AFishBendsMostAtItsTail()
    {
        Assert.InRange(FishSwim.Width(1), 0.09f, 0.11f); // a tenth of its length to each side
        Assert.InRange(FishSwim.Width(0), 0.01f, 0.03f);
        Assert.True(FishSwim.Width(0.25f) < FishSwim.Width(0));
        Assert.True(FishSwim.BeatsAt(1, 0.25f) > FishSwim.BeatsAt(0.5f, 0.25f));
    }

    [Theory, InlineData("dog", 1.2f, 0), InlineData("dog", 2.4f, 0), InlineData("dog", 6, 0), InlineData("cat", 0.6f, 1), InlineData("cat", 0.8f, 0)]
    public void PawsOnTheGroundDoNotSlide(string name, float speed, float prowl)
    {
        var body = Body(name);
        float length = BeastGait.StrideLength(speed, body.Height, prowl), step = 0.002f;
        int held = 0;
        for (float stride = 0; stride < 1; stride += step)
        {
            BeastStance a = BeastActs.At(body, BeastAct.Stand, 0, name == "cat"), b = BeastActs.At(body, BeastAct.Stand, 0, name == "cat");
            BeastGait.Walk(a, body, stride, speed, prowl);
            BeastGait.Walk(b, body, stride + step, speed, prowl);
            for (int i = 0; i < 4; i++)
            {
                // Flat on the ground, a paw moves back by as much as the body moves ahead.
                if (a.Paws[i].Bend > 0.01f || b.Paws[i].Bend > 0.01f || a.Paws[i].At.Y > 1e-4f || b.Paws[i].At.Y > 1e-4f) continue;
                held++;
                Assert.Equal(length * step, a.Paws[i].At.Z - b.Paws[i].At.Z, length * step * 0.05f);
            }
        }
        Assert.True(held > 200, $"{held}");
    }

    [Fact]
    public void AWaggingDogMovesOnlyItsTail()
    {
        // Compared to a dog that does the same without wagging.
        BeastBody body = Body("dog"), calm = Body("dog");
        BeastMover mover = new(body, false, 0), other = new(calm, false, 0);
        string[] still = ["loin", "chest", "neck", "head", "bladeL", "foreR", "handL", "heelL", "footL", "footR"];
        var low = new Dictionary<string, Vector3>();
        var high = new Dictionary<string, Vector3>();
        for (int i = 0; i < 180; i++)
        {
            var pose = mover.Update(new(default, 0) { Wag = 1 }, 1 / 60f);
            var quiet = other.Update(new(default, 0), 1 / 60f);
            if (i < 60) continue;
            pose.Place();
            quiet.Place();
            foreach (string bone in still.Append("hips").Append("tail4"))
            {
                var tip = pose.End(body.Rig[bone]) - quiet.End(body.Rig[bone]);
                low[bone] = Vector3.Min(low.GetValueOrDefault(bone, tip), tip);
                high[bone] = Vector3.Max(high.GetValueOrDefault(bone, tip), tip);
            }
        }
        foreach (string bone in still) Assert.True((high[bone] - low[bone]).Length() < 0.002f, $"{bone} {(high[bone] - low[bone]).Length()}");
        Assert.True((high["tail4"] - low["tail4"]).Length() > 0.12f, $"{high["tail4"] - low["tail4"]}");
    }

    [Fact]
    public void FishStayInTheWater()
    {
        using var world = World(-13.5f, -6);
        int most = 0;
        for (int i = 0; i < 60 * 60; i++)
        {
            world.Advance(new(i is > 1200 and < 1700 ? new(-1.6f, 0, 0) : default)); // for a while the player wades in
            if (i % 5 > 0) continue;
            most = Math.Max(most, world.Wildlife.Water.Fish.Count);
            foreach (var fish in world.Wildlife.Water.Fish)
            {
                var p = fish.Position;
                Assert.True(world.Terrain.WaterAt(p.X, p.Z) is { } water && p.Y < water.Level && p.Y > world.Terrain.Height(p.X, p.Z), $"{fish.Kind.Model} at {p}, step {i}");
                Assert.InRange(fish.Speed, 0, fish.Length * 16);
            }
        }
        Assert.InRange(most, 8, 200);
    }

    [Fact]
    public void FishGlideBetweenBursts()
    {
        using var world = World(-13.5f, -6);
        for (int i = 0; i < 120; i++) world.Advance(default);
        var speeds = new List<float>();
        var one = world.Wildlife.Water.Fish[0];
        for (int i = 0; i < 1200; i++) { world.Advance(default); speeds.Add(one.Speed / one.Length); }
        Assert.True(speeds.Max() > 1.2f, $"{speeds.Max()}");
        Assert.True(speeds.Min() < speeds.Max() * 0.4f, $"{speeds.Min()} to {speeds.Max()}");
    }

    [Fact]
    public void FrogsLeapIntoTheWaterAndComeBack()
    {
        using var world = World(-20.5f, -1, 19);
        var seen = new HashSet<FrogAct>();
        world.Advance(default);
        Assert.NotEmpty(world.Wildlife.Shore.Frogs);
        for (int i = 0; i < 60 * 60; i++)
        {
            world.Advance(new(i < 180 ? new(-1, 0, -0.3f) : i is > 300 and < 700 ? new(1, 0, 0.3f) : default));
            foreach (var frog in world.Wildlife.Shore.Frogs)
            {
                seen.Add(frog.Act);
                var p = frog.Position;
                float ground = world.Terrain.Height(p.X, p.Z);
                Assert.InRange(p.Y, ground - 0.03f, MathF.Max(ground, world.Terrain.WaterAt(p.X, p.Z)?.Level ?? ground) + 1);
            }
        }
        Assert.Equal(4, seen.Count);
    }

    [Fact]
    public void ButterfliesFlyAndRestByDayOnly()
    {
        using var world = World(-6, 6, 12);
        bool rests = false, flies = false;
        for (int i = 0; i < 60 * 30; i++)
        {
            world.Advance(default);
            foreach (var b in world.Wildlife.Shore.Butterflies)
            {
                (rests, flies) = (rests || b.Resting, flies || !b.Resting);
                Assert.InRange(b.Position.Y - world.Terrain.Height(b.Position.X, b.Position.Z), -0.05f, 6);
            }
        }
        Assert.True(rests && flies);
    }

    [Fact]
    public void PetsWalkRestAndNeverStandInAWall()
    {
        using var world = World(9, -1);
        var ways = world.Village.Ways!;
        var acts = new HashSet<(bool, BeastAct)>();
        var doing = new HashSet<(bool, Doing)>();
        var far = world.Wildlife.Pets.ToDictionary(p => p, _ => 0f);
        for (int i = 0; i < 60 * 60 * 5; i++)
        {
            world.Advance(default);
            foreach (var pet in world.Wildlife.Pets)
            {
                acts.Add((pet.Cat, pet.Act));
                doing.Add((pet.Cat, pet.Doing));
                far[pet] = MathF.Max(far[pet], pet.Speed);
                if (i % 10 > 0 || pet.Balancing) continue;
                var p = pet.Position;
                bool free = Enumerable.Range(0, 8).Any(k => ways.IsFree(p + new Vector3(MathF.Sin(k), 0, MathF.Cos(k)) * 0.25f)) || ways.IsFree(p);
                Assert.True(free, $"{pet.Name} stands in something at {p}, {pet.Doing}");
                Assert.InRange(p.Y - ways.GroundAt(p), -0.35f, 0.35f);
            }
        }
        Assert.All(far, f => Assert.True(f.Value > 0.3f, $"{f.Key.Name} never moves"));
        Assert.Contains((false, Doing.Follow), doing);
        Assert.Contains((true, Doing.Perched), doing);
        foreach (var act in (BeastAct[])[BeastAct.Sit, BeastAct.Sniff]) Assert.Contains((false, act), acts);
        foreach (var act in (BeastAct[])[BeastAct.Sit, BeastAct.Groom]) Assert.Contains((true, act), acts);
    }

    [Fact]
    public void AtNightPetsSleep()
    {
        using var world = World(-7, 6, 21.2f);
        for (int i = 0; i < 60 * 150; i++) world.Advance(default);
        foreach (var pet in world.Wildlife.Pets)
        {
            var home = world.Map.Animals[pet.Name];
            Assert.True(pet.Act is BeastAct.Curl or BeastAct.Lie, $"{pet.Name}: {pet.Act}");
            Assert.True(world.Village.Ways!.IsFree(new Vector2(home.X, home.Z)), $"{pet.Name} has no room at home");
            if (pet.Doing != Doing.Perched) Assert.InRange(Vector2.Distance(new(pet.Position.X, pet.Position.Z), new(home.X, home.Z)), 0, 1.2f);
        }
    }

    [Fact]
    public void EverythingAliveIsRepeatable()
    {
        static string Run()
        {
            using var world = World(-13.5f, -6);
            for (int i = 0; i < 900; i++) world.Advance(new(i < 300 ? new(-1, 0, 0) : default));
            var w = world.Wildlife;
            return string.Join(' ', w.Water.Fish.Cast<Creature>().Concat(w.Shore.Frogs).Concat(w.Shore.Butterflies).Concat(w.Pets).Select(c => $"{c.Position} {c.Facing}"));
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void AnimalsSurviveSaving()
    {
        var map = new WorldMap();
        map.Animals["bo"] = new(Coat.GrayTabby, 1.5f, -2.25f, 90);
        Assert.Equal(map.Animals["bo"], WorldFile.Read(WorldFile.Write(map)).Animals["bo"]);
        Assert.ThrowsAny<Exception>(() => WorldFile.Read("world x\nanimal bo pike at 1 1 turn 0\n"));
    }
}

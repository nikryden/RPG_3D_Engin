using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Axiom.Sim;
using Axiom.Sim.Wild;
using Xunit;

namespace Axiom.Tests;

/// <summary>Cows graze, walk and lie in their pasture.</summary>
public class CattleTests
{
    private static GameWorld World(float hour, Vector2 start)
    {
        var map = WorldFile.Read("world x\nherd spring redcow 6 at 40 10 size 26 18 turn 30\n");
        (map.Hour, map.Start) = (hour, start);
        return new(map, VillageTests.Models.Value);
    }

    [Fact]
    public void HoovesOnTheGroundDoNotSlide()
    {
        var body = new BeastBody(BakedModel.Load(Repo.Model("beasts/cow"), levels: false).Rig!);
        foreach (float speed in (float[])[0.34f, 0.85f])
        {
            float length = BeastGait.StrideLength(speed, body.Height), step = 0.002f;
            int held = 0;
            for (float stride = 0; stride < 1; stride += step)
            {
                BeastStance a = BeastActs.At(body, BeastAct.Stand, 0, false), b = BeastActs.At(body, BeastAct.Stand, 0, false);
                BeastGait.Walk(a, body, stride, speed, 0);
                BeastGait.Walk(b, body, stride + step, speed, 0);
                for (int i = 0; i < 4; i++)
                {
                    if (a.Paws[i].Bend > 0.01f || b.Paws[i].Bend > 0.01f || a.Paws[i].At.Y > 1e-4f || b.Paws[i].At.Y > 1e-4f) continue;
                    held++;
                    Assert.Equal(length * step, a.Paws[i].At.Z - b.Paws[i].At.Z, length * step * 0.05f);
                }
            }
            Assert.True(held > 200, $"{held}");
        }
    }

    [Theory, InlineData("cow"), InlineData("sheep"), InlineData("lamb"), InlineData("pig"), InlineData("piglet")]
    public void TheMuzzleReachesTheGround(string name)
    {
        var body = new BeastBody(BakedModel.Load(Repo.Model("beasts/" + name), levels: false).Rig!);
        for (float time = 0; time < 12; time += 0.25f)
        {
            body.Take(BeastActs.At(body, BeastAct.Graze, time, false), 0);
            body.Pose.Place();
            Assert.InRange(body.Pose.End(body.Rig["head"]).Y / body.Height, 0.015f, 0.27f);
        }
    }

    [Theory, InlineData(7), InlineData(12), InlineData(23)]
    public void CowsStayInThePastureAndKeepApart(float hour)
    {
        using var world = World(hour, new(40, 10));
        var acts = new Dictionary<BeastAct, int>();
        var cows = world.Wildlife.Pastures[0].Animals;
        float closest = 9, walked = 0;
        for (int i = 0; i < 60 * 240; i++)
        {
            // The player walks among them for a while.
            world.Advance(new(i is > 600 and < 2400 ? new(MathF.Sin(i * 0.004f), 0, MathF.Cos(i * 0.004f)) : default));
            foreach (var cow in cows)
            {
                acts[cow.Act] = acts.GetValueOrDefault(cow.Act) + 1;
                walked += cow.Speed * Physics.Step;
                float dx = cow.Position.X - 40, dz = cow.Position.Z - 10;
                var (sin, cos) = MathF.SinCos(30 * MathF.PI / 180);
                Assert.InRange(MathF.Abs(dx * cos - dz * sin), 0, 13);
                Assert.InRange(MathF.Abs(dx * sin + dz * cos), 0, 9);
                Assert.Equal(world.Terrain.Height(cow.Position.X, cow.Position.Z), cow.Position.Y, 0.001f);
            }
            if (i > 300) closest = MathF.Min(closest, cows.Min(a => cows.Where(b => b != a).Min(b => Vector3.Distance(a.Position, b.Position))));
        }
        Assert.True(closest > 0.7f, $"{closest}");
        Assert.True(walked > 3, $"{walked}");
        Assert.True(acts.GetValueOrDefault(BeastAct.Lie) > 0 && acts.GetValueOrDefault(BeastAct.Graze) > 0);
        // Most graze in the morning, and most rest at night.
        if (hour == 7) Assert.True(acts[BeastAct.Graze] > acts[BeastAct.Lie], string.Join(' ', acts));
        if (hour == 23) Assert.True(acts[BeastAct.Lie] > acts[BeastAct.Graze], string.Join(' ', acts));
    }

    [Fact]
    public void NobodyWalksThroughACow()
    {
        using var world = World(12, new(40, 24));
        world.Advance(default);
        var cow = world.Wildlife.Pastures[0].Animals.MinBy(c => Vector3.Distance(c.Position, world.Player.Position))!;
        for (int i = 0; i < 60 * 20; i++)
        {
            var gap = (cow.Position - world.Player.Position) with { Y = 0 };
            world.Advance(new(gap.Length() > 0.05f ? Vector3.Normalize(gap) : default));
            Assert.True(((cow.Position - world.Player.Position) with { Y = 0 }).Length() > 0.35f);
        }
    }

    [Theory, InlineData("sheep", 10, 6), InlineData("pinkpig", 8, 6)]
    public void TheYoungStayWithTheirMother(string coat, int count, int young)
    {
        var map = WorldFile.Read($"world x\nherd spring {coat} {count} at 40 10 size 26 20 turn 0\n");
        (map.Hour, map.Start) = (9, new(40, 30));
        using var world = new GameWorld(map, VillageTests.Models.Value);
        var animals = world.Wildlife.Pastures[0].Animals;
        Assert.Equal(young, animals.Count(a => a.Mother is not null));
        float sum = 0, fastest = 0;
        int times = 0;
        for (int i = 0; i < 60 * 180; i++)
        {
            world.Advance(default);
            foreach (var one in animals.Where(a => a.Mother is not null))
            {
                Assert.Null(one.Mother!.Mother);
                if (i < 1800) continue;
                sum += Vector3.Distance(one.Position, one.Mother.Position);
                fastest = MathF.Max(fastest, one.Speed);
                times++;
            }
        }
        Assert.InRange(sum / times, 0.3f, 5.5f);
        Assert.InRange(fastest, 0.8f, 3);
    }

    [Fact]
    public void HerdsSurviveSavingAndAreRepeatable()
    {
        var map = WorldFile.Read("world x\nherd spring piedcow 3 at 1.5 -2 size 20 15 turn 45\n");
        Assert.Equal(map.Herds["spring"], WorldFile.Read(WorldFile.Write(map)).Herds["spring"]);
        Assert.ThrowsAny<Exception>(() => WorldFile.Read("world x\nherd spring frog 3 at 1 1 size 9 9 turn 0\n"));
        static string Run()
        {
            using var world = World(8, new(40, 10));
            for (int i = 0; i < 1500; i++) world.Advance(default);
            return string.Join(' ', world.Wildlife.Pastures[0].Animals.Select(c => $"{c.Position} {c.Facing} {c.Act}"));
        }
        Assert.Equal(Run(), Run());
    }
}

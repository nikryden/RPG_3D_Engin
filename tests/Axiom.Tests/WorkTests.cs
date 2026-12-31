using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>What the hands of people do to things: a lantern, logs and dough.</summary>
public class WorkTests
{
    [Fact]
    public void ALanternHangsInTheClosedHand()
    {
        var bones = PeopleTests.Bones;
        var mover = new Mover(bones, 1);
        for (int i = 0; i < 240; i++)
        {
            float speed = i < 120 ? 0 : 1.6f;
            var pose = mover.Update(new Motion(new(0, 0, speed), i / 60f * speed / Gait.StrideLength(MathF.Max(speed, 0.1f))) { Handle = true }, 1 / 60f);
            pose.Place();
            if (i < 60) continue;
            var (at, along) = pose.Palm(-1);
            Assert.InRange(at.Y, 0.55f, 1.05f); // the lantern is 0.36 m high, and hangs free of the ground
            Assert.InRange(at.X, -0.55f, -0.15f); // on the right, beside the leg
            Assert.True(MathF.Abs(along.Y) < 0.5f, "the handle is not level");
        }
    }

    [Fact]
    public void DoughIsOnlyOutWhileSomebodyKneadsIt()
    {
        foreach (var act in Enum.GetValues<Act>())
            if (act is not (Act.Knead or Act.Cover)) Assert.Null(Kneading.DoughAt(act, 5));
        Assert.Null(Kneading.DoughAt(Act.Cover, Kneading.Fetch));
        // It is pushed flat and folded in every round, without jumps.
        float flat = 0, folded = 0;
        var before = Kneading.DoughAt(Act.Knead, Kneading.Fetch)!.Value;
        for (float time = Kneading.Fetch; time < 20; time += 1 / 60f)
        {
            var now = Kneading.DoughAt(Act.Knead, time)!.Value;
            Assert.True(MathF.Abs(now.Press - before.Press) < 0.15f && MathF.Abs(now.Fold - before.Fold) < 0.15f, $"the dough jumps at {time:0.00}");
            (flat, folded, before) = (MathF.Max(flat, now.Press), MathF.Max(folded, now.Fold), now);
        }
        Assert.True(flat > 0.9f && folded > 0.9f);
    }

    [Fact]
    public void ALogBecomesTwoHalvesThatAreCarriedToTheHouses()
    {
        var map = VillageTests.Valley();
        map.Hour = 11;
        using var world = new GameWorld(map, VillageTests.Models.Value, VillageTests.Cards(map)) { HoursPerSecond = 1 / 3600f };
        var cutter = Assert.Single(world.Village.Woodcutters);
        Assert.Equal(3, cutter.Racks.Count);
        int[] before = [.. cutter.Racks.Select(r => r.Count)];
        int most = 0, arms = 0;
        bool apart = false;
        for (int i = 0; i < 60 * 240 && cutter.Racks.Where((r, k) => r.Count > before[k]).Count() < 3; i++)
        {
            int halves = cutter.Halves.Count;
            world.Advance(default);
            if (cutter.Halves.Count > halves)
            {
                Assert.Equal(halves + 2, cutter.Halves.Count);
                var (a, b) = (cutter.Halves[^2], cutter.Halves[^1]);
                var away = Vector3.Normalize((a.Center - b.Center) with { Y = 0 });
                Assert.True(Vector3.Dot(a.Velocity - b.Velocity, away) > 1, "the halves do not fly apart");
                apart = true;
            }
            (most, arms) = (Math.Max(most, cutter.Halves.Count), Math.Max(arms, cutter.Whole ? 0 : cutter.Arms));
        }
        Assert.True(apart && most == 6 && arms == 6, $"{most} halves on the ground and {arms} in the arms");
        Assert.All(cutter.Racks.Zip(before), r => Assert.True(r.First.Count > r.Second, $"nothing came to {r.First.Name}"));
    }
}

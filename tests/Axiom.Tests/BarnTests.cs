using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>The barn has room for people and for the animals that will live in it.</summary>
public class BarnTests
{
    /// <summary>In front of the door, the middle, four stalls, and the coop behind its gate.</summary>
    private static readonly Vector3[] Spots = [new(0, 0.04f, 5.5f), new(0, 0.04f, 0.5f), new(-3.6f, 0.04f, -2.58f), new(-3.6f, 0.04f, -0.86f), new(-3.6f, 0.04f, 0.86f), new(-3.6f, 0.04f, 2.58f), new(3.3f, 0.04f, 1.4f)];

    [Fact]
    public void ThePlayerWalksIntoEveryStallAndTheCoop()
    {
        var (world, place, _) = UpstairsTests.In("barn");
        using var _ = world;
        foreach (int i in (int[])[1, 0, 1, 2, 1, 3, 1, 4, 1, 5, 1]) UpstairsTests.Go(world, place, Spots[i]);
        // The gate of the coop leaves an opening beside the fence.
        UpstairsTests.Go(world, place, new(1.3f, 0.04f, 0.9f));
        UpstairsTests.Go(world, place, Spots[6]);
    }

    [Fact]
    public void WaysLeadThroughTheDoorToEverySpot()
    {
        var (world, place, rise) = UpstairsTests.In("barn");
        using var _ = world;
        var solids = world.Map.Things.Values.Select(t => (UpstairsTests.Model(t.Model).Solid, world.Map.PlaceOf(t))).ToList();
        var paths = new Paths(world.Terrain, new(-14, -14), new(14, 14), solids, [(rise, place)]);
        var outside = Vector3.Transform(Spots[0], place);
        outside.Y = world.Terrain.Height(outside.X, outside.Z);
        foreach (var spot in Spots[1..])
        {
            var goal = Vector3.Transform(spot, place);
            Assert.True(paths.IsFree(goal), $"{spot} is not free");
            var way = paths.Find(outside, goal);
            Assert.True(way.Count > 1 || paths.IsClear(new(outside.X, outside.Z), new(goal.X, goal.Z)), $"no way to {spot}");
            float length = way.Zip(way.Prepend(new(outside, Going.Walk)), (a, b) => Vector3.Distance(a.At, b.At)).Sum();
            Assert.InRange(length, Vector3.Distance(outside, goal) - 0.1f, Vector3.Distance(outside, goal) * 1.6f + 1);
        }
    }

    [Fact]
    public void BothLeavesOfTheDoorOpenIntoTheBarn()
    {
        var map = new WorldMap();
        map.Things[1] = new("barn-left-door", -1.4f, 0);
        map.Things[2] = new("barn-right-door", 1.4f, 0);
        var models = map.Things.Values.ToDictionary(t => t.Model, t => BakedModel.Load(Repo.Model(t.Model), levels: false));
        var doors = new Doors();
        doors.Restart(map, models);
        float ground = map.Terrain.Height(0, 0);
        Vector3 before = new(0.4f, ground + 1.4f, 2), behind = before with { Z = -2 };
        Assert.InRange(doors.Between(before, behind) ?? 0, 0.45f, 0.55f);
        Assert.Null(doors.Between(before with { X = 4 }, behind with { X = 4 }));
        for (int i = 0; i < 60; i++) doors.Advance([new(-1.2f, ground, 1.2f)]);
        foreach (int id in (int[])[1, 2])
        {
            var edge = Vector3.Transform(new Vector3(id == 1 ? 1.4f : -1.4f, 0, 0), Matrix4x4.CreateRotationY(doors.Angle(id)));
            Assert.InRange(edge.Z, -1.41f, -1.2f);
        }
        Assert.Null(doors.Between(before, behind));
    }
}

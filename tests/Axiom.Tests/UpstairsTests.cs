using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.People;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>Every upper floor can be reached, by the player and by the people who live there.</summary>
public class UpstairsTests
{
    private static readonly string[] Houses = ["cottage", "farmhouse", "fisher-cottage"];
    private static readonly Lazy<Dictionary<string, BakedModel>> Models = new(() => Houses.SelectMany(h => (string[])[h, h + "-roof"]).AsParallel()
        .ToDictionary(n => n, n => BakedModel.Load(Repo.Model(n), levels: false)));

    /// <summary>A house on flat land, turned a little, with somebody who stands in it.</summary>
    private static (GameWorld World, Matrix4x4 Place, Rise Rise) In(string house, bool above = false)
    {
        var map = new WorldMap();
        var edit = new WorldEditor(map);
        edit.Begin();
        for (int i = 0; i < 200; i++) edit.Stroke(Brush.Flatten, new(0, 0), 14, 1, 1 / 30f, 3);
        edit.Add(new(house, 0, 0, 0.06f, 25, 1, false));
        edit.Add(new(house + "-roof", 0, 0, 0.06f, 25, 1, false));
        edit.End();
        var place = map.PlaceOf(map.Things.Values.First());
        var rise = Assert.Single(Models.Value[house].Rises);
        var ahead = Vector3.Normalize((rise.Top - rise.Foot) with { Y = 0 });
        var start = Vector3.Transform(rise.Foot - ahead * (rise.Ladder ? 1.0f : 0.1f), place);
        map.Start = new(start.X, start.Z);
        var world = new GameWorld(map, Models.Value);
        for (int i = 0; i < 30; i++) world.Advance(default);
        return (world, place, rise);
    }

    /// <summary>Walks straight towards a place in the house, and says how long that took.</summary>
    private static int Go(GameWorld world, Matrix4x4 place, Vector3 to, int most = 60 * 12)
    {
        var goal = Vector3.Transform(to, place);
        for (int i = 0; i < most; i++)
        {
            var gap = (goal - world.Player.Position) with { Y = 0 };
            if (gap.Length() < 0.15f && world.Player.Climbing is null && MathF.Abs(goal.Y - world.Player.Position.Y) < 0.2f) return i;
            // On a ladder the way is given, and forward means up.
            world.Advance(new(gap.Length() < 0.01f ? default : Vector3.Normalize(gap) * 1.9f));
        }
        Assert.Fail($"did not get to {goal}, but to {world.Player.Position} (climbing: {world.Player.Climbing})");
        return 0;
    }

    [Theory, InlineData("cottage"), InlineData("farmhouse"), InlineData("fisher-cottage")]
    public void ThePlayerGetsUpAndDownAgain(string house)
    {
        var (world, place, rise) = In(house);
        using var _ = world;
        var ahead = Vector3.Normalize((rise.Top - rise.Foot) with { Y = 0 });
        float floor = world.Player.Position.Y;
        var above = rise.Top + ahead * (rise.Ladder ? 0.55f : 0.3f);
        Go(world, place, above);
        for (int i = 0; i < 60; i++) world.Advance(default);
        Assert.InRange(world.Player.Position.Y - floor, rise.Top.Y - rise.Foot.Y - 0.08f, rise.Top.Y - rise.Foot.Y + 0.08f);

        // Somewhere else on that floor, and back.
        var middle = new Vector3(rise.Ladder ? -0.6f : rise.Top.X - 1.6f, rise.Top.Y, rise.Ladder ? 0.2f : -0.3f);
        Go(world, place, rise.Ladder ? middle : middle with { Z = rise.Top.Z - 0.25f });
        Go(world, place, middle);
        Go(world, place, rise.Ladder ? middle : middle with { Z = rise.Top.Z - 0.25f });
        Go(world, place, above);
        Go(world, place, rise.Foot - ahead * (rise.Ladder ? 0.7f : 0.05f));
        Assert.InRange(world.Player.Position.Y - floor, -0.08f, 0.25f); // maybe still on the lowest step
    }

    [Fact]
    public void WhoeverLetsGoOfALadderFallsAndStands()
    {
        var (world, place, rise) = In("fisher-cottage");
        using var _ = world;
        float floor = world.Player.Position.Y;
        var way = Vector3.TransformNormal(Vector3.Normalize((rise.Top - rise.Foot) with { Y = 0 }), place) * 1.9f;
        for (int i = 0; i < 60 * 8 && world.Player.Position.Y < floor + 1.2f; i++) world.Advance(new(way));
        Assert.Equal(ClimbKind.Ladder, world.Player.Climbing?.Kind);
        world.Advance(new(default, Jump: true));
        for (int i = 0; i < 90; i++) world.Advance(default);
        Assert.Null(world.Player.Climbing);
        Assert.InRange(world.Player.Position.Y - floor, -0.1f, 0.1f);
    }

    [Theory, InlineData("cottage", Going.Stairs), InlineData("farmhouse", Going.Stairs), InlineData("fisher-cottage", Going.Ladder)]
    public void WaysLeadUpstairs(string house, Going going)
    {
        var (world, place, rise) = In(house);
        using var _ = world;
        var paths = new Paths(world.Terrain, new(-14, -14), new(14, 14), [.. world.Map.Things.Values.Select(t => (Models.Value[t.Model].Solid, world.Map.PlaceOf(t)))], [(rise, place)]);
        var outside = Vector3.Transform(new(0, 0, 8), place);
        outside.Y = world.Terrain.Height(outside.X, outside.Z);
        var bed = Vector3.Transform(new(-1.6f, rise.Top.Y, 0), place);

        var up = paths.Find(outside, bed);
        Assert.Equal(bed, up[^1].At);
        Assert.Single(up, c => c.Going == going);
        Assert.Single(up, c => c.Going != Going.Walk);
        var down = paths.Find(bed, outside);
        Assert.Equal(outside, down[^1].At);
        Assert.Single(down, c => c.Going == going);
        // Who stays below does not climb.
        var under = Vector3.Transform(new(-1.6f, 0.04f, 0), place);
        Assert.All(paths.Find(outside, under), c => Assert.Equal(Going.Walk, c.Going));
        Assert.Equal(bed.Y, paths.GroundAt(bed), 0.03f);
        Assert.Equal(under.Y, paths.GroundAt(under), 0.03f);
    }

    [Fact]
    public void ARoomKnowsWhatIsInside()
    {
        var room = new Room(new(10, 2, -4), 90, new(8, 5, 3, 6));
        Assert.True(room.Holds(new(10, 3, -4), 0));
        Assert.True(room.Holds(new(10, 3, -7.5f), 0), "its length turns with it");
        Assert.False(room.Holds(new(13.5f, 3, -4), 0));
        Assert.True(room.Holds(new(10, 7.8f, -4), 0), "below the ridge");
        Assert.False(room.Holds(new(12.3f, 7.5f, -4), 0), "above the thatch");
    }
}

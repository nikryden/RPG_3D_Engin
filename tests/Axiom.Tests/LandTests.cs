using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Axiom.Core.World.Lands;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>A land that is made from a plan. What was changed by hand is left out, so that these tests stay right while somebody builds.</summary>
public class LandTests
{
    private static readonly Lazy<WorldMap> Whole = new(() => WorldFile.Load(Path.Combine(Repo.Root, "content", "worlds", "hearthland.world")));
    private static LandPlan Plan => Whole.Value.Terrain.Land!.Plan;

    private static WorldMap Bare()
    {
        var map = new WorldMap();
        map.Terrain.Follow(Plan);
        return map;
    }

    private static bool Wet(Terrain t, Vector2 p, float least = 0.05f) => t.WaterAt(p.X, p.Y) is { } w && w.Level > t.Height(p.X, p.Y) + least;

    [Fact]
    public void ThePlanSurvivesSavingAndNothingMadeFromItIsSaved()
    {
        var map = Bare();
        for (int i = 0; i < 40; i++) map.Terrain.Height(i * 60, -i * 70);
        string text = WorldFile.Write(map);
        Assert.Empty(map.Terrain.Edits.Tiles);
        var again = WorldFile.Read(text);
        Assert.Equal(Plan.Write(), again.Terrain.Land!.Plan.Write());
        Assert.Equal(text, WorldFile.Write(again));
        for (int i = 0; i < 40; i++) Assert.Equal(map.Terrain.Height(i * 61.3f, -i * 73.1f), again.Terrain.Height(i * 61.3f, -i * 73.1f), 0.02f);
        Assert.Throws<InvalidDataException>(() => WorldFile.Read("land lake -3 2 0 0 10 0"));
        Assert.Throws<InvalidDataException>(() => WorldFile.Read("land volcano 1 2"));
    }

    [Fact]
    public void AroundTheOldVillageTheGroundIsAsItWas()
    {
        Terrain land = Bare().Terrain, hills = new WorldMap().Terrain;
        for (int z = -120; z <= 120; z += 7)
            for (int x = -120; x <= 120; x += 7)
                Assert.Equal(hills.NaturalHeight(x, z), land.NaturalHeight(x, z), 0.001f);
    }

    [Fact]
    public void PlotsAreLevelAndGoOverIntoTheLand()
    {
        var t = Bare().Terrain;
        Assert.NotEmpty(Plan.Plots);
        foreach (var plot in Plan.Plots)
        {
            var (sin, cos) = MathF.SinCos(plot.Turn * MathF.PI / 180);
            float At(float u, float v) => t.NaturalHeight(plot.At.X + u * plot.Size.X / 2 * cos + v * plot.Size.Y / 2 * sin, plot.At.Y - u * plot.Size.X / 2 * sin + v * plot.Size.Y / 2 * cos);
            var all = from u in Enumerable.Range(-4, 9) from v in Enumerable.Range(-4, 9) select At(u * 0.24f, v * 0.24f);
            Assert.InRange(all.Max() - all.Min(), 0, 0.06f);
            for (int k = 0; k < 40; k++) Assert.InRange(MathF.Abs(At(1 + k * 0.03f, 0) - At(1.03f + k * 0.03f, 0)), 0, 0.3f);
        }
    }

    [Fact]
    public void WaterIsWhereItWasDrawnAndTownsAreDryAndFreeOfTrees()
    {
        var t = Bare().Terrain;
        foreach (var water in t.Land!.Waters)
        {
            int inside = 0;
            var size = water.Shore.High - water.Shore.Low;
            float step = Math.Clamp(MathF.Max(size.X, size.Y) / 14, 3, 90), least = MathF.Min(32, MathF.Min(size.X, size.Y) * 0.3f);
            for (float z = water.Shore.Low.Y; z < water.Shore.High.Y; z += step)
                for (float x = water.Shore.Low.X; x < water.Shore.High.X; x += step)
                {
                    if (t.Land.FromShore(water.Shore, new(x, z)) > -least) continue;
                    inside++;
                    Assert.True(t.WaterAt(x, z) is { } w && MathF.Abs(w.Level - water.Plan.Level) < 0.01f && w.Level > t.Height(x, z) + 0.3f, $"dry at {x} {z}");
                }
            Assert.True(inside > 0);
        }
        foreach (var site in Plan.Sites)
        {
            for (int k = 0; k < 60; k++)
            {
                var p = site.At + new Vector2(MathF.Cos(k * 2.4f), MathF.Sin(k * 2.4f)) * site.Radius * 0.7f * MathF.Sqrt(k / 60f);
                Assert.False(Wet(t, p), $"water in the town at {p}");
            }
            var (low, high) = (WorldMap.ChunkOf(site.At.X - site.Radius, site.At.Y - site.Radius), WorldMap.ChunkOf(site.At.X + site.Radius, site.At.Y + site.Radius));
            for (int z = low.Z; z <= high.Z; z++)
                for (int x = low.X; x <= high.X; x++)
                    Assert.DoesNotContain(Scenery.ForChunk(t, x, z), i => i.Kind < SceneryKind.Shrub && Vector2.Distance(new(i.Position.X, i.Position.Z), site.At) < site.Radius - 3);
        }
    }

    [Fact]
    public void RiversRunDownAndReachTheirEnd()
    {
        var t = Bare().Terrain;
        Assert.Equal(Plan.Rivers.Count, t.Land!.Rivers.Count);
        foreach (var river in t.Land.Rivers)
        {
            float before = float.MaxValue;
            int dry = 0, all = 0;
            foreach (var p in river.Path)
            {
                all++;
                if (river.LevelAt(p.X, p.Y) is not { } level || t.WaterAt(p.X, p.Y) is not { } spot || spot.Level < t.Height(p.X, p.Y) + 0.05f) { dry++; continue; }
                Assert.True(level < before + 0.02f, $"uphill at {p}");
                before = MathF.Min(before, level);
            }
            Assert.True(dry <= all / 25 + 2, $"{dry} of {all} places are dry in the river that begins at {river.Path[0]}");
        }
    }

    [Fact]
    public void TilesFitTogetherAndAreAlwaysTheSame()
    {
        Terrain a = Bare().Terrain, b = Bare().Terrain;
        // The other way around: what is asked first must not matter.
        var places = Plan.Roads.Select(r => r.Line[0]).Concat(Plan.Rivers.Select(r => r.Line[1])).Concat(Plan.Waters.Select(w => w.Shore[0])).ToList();
        foreach (var p in Enumerable.Reverse(places)) b.Height(p.X, p.Y);
        foreach (var p in places)
        {
            int edge = (int)MathF.Floor(p.X / GroundTile.Side) * GroundTile.Side;
            for (int z = -30; z < 30; z += 3)
            {
                Assert.Equal(a.Height(edge, p.Y + z), b.Height(edge, p.Y + z));
                float left = a.Edits.HeightAt(edge - 1, (int)p.Y + z), right = a.Edits.HeightAt(edge, (int)p.Y + z);
                Assert.True(MathF.Abs(left - right) < 1.6f, $"a step of {left - right} at {edge} {p.Y + z}");
            }
        }
    }

    [Fact]
    public void WhatIsUndoneInAPlannedTileLeavesNothingBehind()
    {
        var map = Bare();
        var shore = Plan.Waters.First(w => !w.Sea).Shore[0];
        float before = map.Terrain.Height(shore.X, shore.Y);
        var editor = new WorldEditor(map);
        editor.Begin();
        for (int i = 0; i < 60; i++) editor.Stroke(Brush.Raise, shore, 8, 1, 1 / 30f, 0);
        editor.End();
        Assert.True(map.Terrain.Height(shore.X, shore.Y) > before + 0.5f);
        Assert.NotEmpty(map.Terrain.Edits.Tiles);
        var again = WorldFile.Read(WorldFile.Write(map));
        Assert.Equal(map.Terrain.Height(shore.X, shore.Y), again.Terrain.Height(shore.X, shore.Y), 0.02f);
        editor.Undo();
        Assert.Equal(before, map.Terrain.Height(shore.X, shore.Y));
        Assert.Empty(map.Terrain.Edits.Tiles);
    }

    private static readonly Lazy<Dictionary<string, BakedModel>> Models = new(() => ((string[])["town/bridge", "town/jetty", "town/treetown", "castle/gate"])
        .AsParallel().ToDictionary(n => n, n => BakedModel.Load(Repo.Model(n), levels: false)));

    /// <summary>The land with only these things in it, and the player at a place.</summary>
    private static GameWorld With(Func<Thing, bool> wanted, Vector2 start)
    {
        var map = Bare();
        int id = 1;
        foreach (var thing in Whole.Value.Things.Values.Where(t => Models.Value.ContainsKey(t.Model) && wanted(t))) map.Things[id++] = thing;
        map.Start = start;
        var world = new GameWorld(map, Models.Value);
        for (int i = 0; i < 30; i++) world.Advance(default);
        return world;
    }

    /// <summary>Walks straight to a place without ever getting wet.</summary>
    private static void Cross(GameWorld world, Vector2 to, string what)
    {
        for (int i = 0; i < 60 * 60; i++)
        {
            var at = new Vector2(world.Player.Position.X, world.Player.Position.Z);
            if (Vector2.Distance(at, to) < 0.4f) return;
            var way = Vector2.Normalize(to - at) * 4;
            world.Advance(new(new(way.X, 0, way.Y)));
            Assert.False(world.Terrain.WaterAt(at.X, at.Y) is { } w && w.Level > world.Player.Position.Y + 0.1f, $"wet feet on {what} at {at}");
        }
        Assert.Fail($"stopped on {what} at {world.Player.Position}, on the way to {to}");
    }

    public static TheoryData<int> Crossings => [.. Whole.Value.Things.Where(t => t.Value.Model is "town/bridge" or "castle/gate").Select(t => t.Key)];

    [Theory, MemberData(nameof(Crossings))]
    public void EveryBridgeAndGateCanBeWalkedBothWays(int id)
    {
        var thing = Whole.Value.Things[id];
        float turn = (thing.Turn + (thing.Model == "castle/gate" ? 90 : 0)) * MathF.PI / 180, far = thing.Model == "castle/gate" ? 9 : 16;
        Vector2 middle = new(thing.X, thing.Z), way = new Vector2(MathF.Cos(turn), -MathF.Sin(turn)) * far;
        using var world = With(t => t == thing, middle - way);
        Cross(world, middle + way, thing.Model);
        Cross(world, middle - way, thing.Model);
    }

    [Fact]
    public void ALongFootbridgeLeadsToTheTreeTownAndStairsLeadUpIntoIt()
    {
        var tree = Whole.Value.Things.Values.Single(t => t.Model == "town/treetown");
        var pieces = Whole.Value.Things.Values.Where(t => t.Model == "town/jetty" && Vector2.Distance(new(t.X, t.Z), new(tree.X, tree.Z)) < 200).OrderByDescending(t => t.Z).ToList();
        float x = pieces[0].X;
        using var world = With(t => t.Model != "castle/gate", new(x, pieces[0].Z + 9));
        Cross(world, new(x, pieces[^1].Z - 7), "the footbridge");
        float ground = world.Terrain.Height(tree.X, tree.Z);
        Cross(world, new(tree.X, tree.Z + 17.5f), "the island");
        Cross(world, new(tree.X, tree.Z + 6.6f), "the stairs");
        for (int i = 0; i < 40; i++) world.Advance(default);
        Assert.InRange(world.Player.Position.Y - ground, 6.2f, 6.6f);
        Cross(world, new(tree.X, tree.Z + 17.5f), "the stairs down");
    }
}

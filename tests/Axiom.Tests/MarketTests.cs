using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.People;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>The farmers around Aflyn bring their goods to the square. Also that bridges, roads, stones and the mill fit together there.</summary>
public class MarketTests
{
    private static readonly string[] Farmers = ["arne", "bo", "liv", "ylva"];
    private static readonly Vector2 Square = new(-243, -1018);
    private static Vector2 Flat(Vector3 p) => new(p.X, p.Z);
    private static WorldMap Land() => WorldFile.Load(Path.Combine(Repo.Root, "content", "worlds", "hearthland.world"));

    private static Dictionary<string, BakedModel>? models;

    /// <summary>Aflyn and the farms of those who sell, without animals and plants.</summary>
    private static GameWorld Start(float hour)
    {
        var map = Land();
        foreach (int far in map.Things.Where(t => Vector2.Distance(new(t.Value.X, t.Value.Z), new(-165, -1070)) > 190
            || t.Value.Model.StartsWith("garden/") && t.Value.Model != "garden/wattle" || t.Value.Model.StartsWith("field/") || t.Value.Model.StartsWith("church/grave")).Select(t => t.Key).ToList()) map.Things.Remove(far);
        map.Animals.Clear();
        map.Herds.Clear();
        map.Start = Square;
        map.Hour = hour;
        models ??= map.Things.Values.Select(t => t.Model).Distinct().AsParallel().ToDictionary(n => n, n => BakedModel.Load(Repo.Model(n), levels: false));
        return new(map, models, VillageTests.Cards(map)) { HoursPerSecond = 1 / 60f };
    }

    [Fact]
    public void FarmersCarryTheirGoodsToTheMarket()
    {
        using var world = Start(5.9f);
        var here = Farmers.Select(n => world.Village.People.First(p => p.Key == n)).ToList();
        var stalls = world.Map.Things.Values.Where(t => t.Model.StartsWith("market/goods-")).Select(world.Map.PositionOf).ToList();
        Assert.Equal(5, stalls.Count);
        var loads = new Dictionary<string, string>();
        Assert.DoesNotContain(stalls, world.Village.Sells);
        // Before ten everybody has to be there.
        while (world.Hour < 9.9f && !stalls.All(world.Village.Sells))
        {
            world.Advance(default);
            foreach (var p in here) if (p.Load is { } load) loads[p.Key] = load;
        }
        foreach (var p in here)
        {
            Assert.True(p.Act == Act.Sell && !p.Walking, $"{p.Key} is at {p.Position}");
            Assert.Null(p.Load);
            Assert.StartsWith("market/load-", loads[p.Key]);
            Assert.True(File.Exists(Repo.Model(loads[p.Key])));
        }
        Assert.All(stalls, s => Assert.True(world.Village.Sells(s), $"nobody sells at {s}"));
    }

    [Fact]
    public void FarmersGoHomeWithEmptyBaskets()
    {
        using var world = Start(15.9f);
        var here = Farmers.Select(n => world.Village.People.First(p => p.Key == n)).ToList();
        Assert.All(here, p => Assert.Equal(Act.Sell, p.Act));
        while (world.Hour < 16.3f) world.Advance(default);
        Assert.All(here, p => Assert.Equal("market/basket", p.Load));
        while (world.Hour < 20 && !here.All(p => p.Act == Act.Warm && !p.Walking)) world.Advance(default);
        foreach (var p in here)
        {
            var home = world.Map.Places["hearth-" + p.Key];
            Assert.InRange(Vector2.Distance(Flat(p.Position), new(home.X, home.Z)), 0, 0.05f);
        }
    }

    [Fact]
    public void BridgesLieOnTheirRoadsAndNoBoulderIsInTheWay()
    {
        var map = Land();
        var plan = map.Terrain.Land!.Plan;
        var bridges = map.Things.Values.Where(t => t.Model == "town/bridge").ToList();
        Assert.NotEmpty(bridges);
        foreach (var bridge in bridges)
        {
            var place = map.PlaceOf(bridge);
            foreach (float x in (float[])[-16, -13, 0, 13, 16])
            {
                var at = Flat(Vector3.Transform(new(x, 0, 0), place));
                float off = plan.Roads.Min(r => Enumerable.Range(0, r.Line.Length - 1).Min(i => Away(at, r.Line[i], r.Line[i + 1])));
                Assert.True(off < 0.3f, $"the road is {off:0.0} m beside the bridge at {at}");
                foreach (var rock in from cx in Enumerable.Range(-1, 3) from cz in Enumerable.Range(-1, 3)
                                     from r in Rocks.ForChunk(map.Terrain, (int)MathF.Floor(at.X / Chunk) + cx, (int)MathF.Floor(at.Y / Chunk) + cz) select r)
                    Assert.True(Vector2.Distance(Flat(rock.Position), at) > 2.5f + rock.Scale, $"a stone at {rock.Position} is in the way");
            }
        }
    }

    private const float Chunk = Terrain.ChunkSize;
    private static float Away(Vector2 p, Vector2 a, Vector2 b) => Vector2.Distance(p, Vector2.Lerp(a, b, Math.Clamp(Vector2.Dot(p - a, b - a) / (b - a).LengthSquared(), 0, 1)));

    [Fact]
    public void TheSailsHangOnTheMill()
    {
        var map = Land();
        var mill = map.Things.Values.Single(t => t.Model == "town/mill");
        var sails = map.Things.Values.Single(t => t.Model == "town/mill-sails");
        Assert.InRange(Vector3.Distance(map.PositionOf(sails), Vector3.Transform(new(0, 9.36f, 3.9f), map.PlaceOf(mill))), 0, 0.1f);
        Assert.Equal(mill.Turn, sails.Turn);
    }
}

using System.Collections.Concurrent;
using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>Aflyn, a village for 200 people with a church, an inn, a hall and six farms: everybody has a bed and can get there.</summary>
public class AflynTests
{
    private static readonly Vector2 Market = new(-240, -1014), Church = new(-166, -1032);
    private static readonly Lazy<WorldMap> Map = new(Load);
    // Most questions need only the descriptions. Bodies take long to make, so each is made when somebody runs into it.
    private static readonly ConcurrentDictionary<string, Lazy<Model>> Plans = new();
    private static readonly ConcurrentDictionary<string, Lazy<BakedModel>> Bodies = new();
    private static Model Plan(string name) => Plans.GetOrAdd(name, n => new(() => ModelParser.Load(Repo.Model(n)))).Value;
    private static BakedModel Body(string name) => Bodies.GetOrAdd(name, n => new(() => new(Plan(n), levels: false))).Value;

    private static WorldMap Load() => WorldFile.Load(Path.Combine(Repo.Root, "content", "worlds", "hearthland.world"));
    private static bool Near(Thing t) => Vector2.Distance(new(t.X, t.Z), new(-200, -1080)) < 340;
    private static List<(Thing Roof, Room Room)> Houses => [.. Map.Value.Things.Values.Where(t => Near(t) && t.Model.EndsWith("-roof") && Plan(t.Model).Room is not null)
        .Select(t => (t, Assert.Single(Room.In(Map.Value, [t], n => Plan(n).Room))))];
    private static IEnumerable<Thing> In(Room room) => Map.Value.Things.Values.Where(t => Near(t) && room.Holds(Map.Value.PositionOf(t) + new Vector3(0, 0.3f, 0), 0));
    private static int Sleepers(Thing t) => t.Model switch { "home/double-bed" => 2, "bed" or "home/cot" => 1, _ => 0 };

    [Fact]
    public void TwoHundredPeopleHaveBedsAndThreeOrFourLiveInAHouse()
    {
        int village = 0, farms = 0, homes = 0;
        foreach (var (roof, room) in Houses)
        {
            int people = In(room).Sum(Sleepers);
            if (people == 0 || roof.Model == "inn-roof") continue;
            bool farm = !(roof.X is > -345 and < -95 && roof.Z is > -1125 and < -890);
            if (farm) farms += people; else { village += people; homes++; }
            Assert.InRange(people, farm ? 2 : 3, 4);
        }
        Assert.Equal(200, village + farms);
        Assert.InRange(farms, 18, 36);
        Assert.InRange(homes, 43, 60);
    }

    [Fact]
    public void ThereIsAPlaceForEveryTrade()
    {
        var models = Map.Value.Things.Values.Where(Near).Select(t => t.Model).ToHashSet();
        foreach (string needed in (string[])["inn", "inn/bar", "hall", "hall/seat", "smith/forge", "smith/anvil", "alchemy/still", "healer/table", "healer/herbs", "town/mill", "oven", "trade/loom", "trade/potwheel", "trade/hides",
            "trade/meat", "trade/vat", "trade/staves", "trade/sawbench", "trade/blocks", "trade/desk", "trade/weapons", "trade/timber", "netrack", "farm/cart", "farm/sty", "farm/rack"]) Assert.Contains(needed, models);
        Assert.Equal(7, Map.Value.Things.Values.Count(t => t.Model == "hall/seat"));
        Assert.InRange(Map.Value.Things.Values.Count(t => t.Model.StartsWith("church/grave")), 30, 90);
    }

    [Fact]
    public void NothingStandsOnTheRoad()
    {
        var land = Map.Value.Terrain.Land!;
        foreach (var t in Map.Value.Things.Values.Where(t => Near(t) && Plan(t.Model).Plant is null && t.Model is not ("town/bridge" or "town/jetty")))
        {
            var solid = Plan(t.Model).Parts.Where(p => p.Solid && !p.Shape.Bounds.IsEmpty).Select(p => p.Shape.Bounds).ToList();
            if (solid.Count == 0 || solid.Aggregate((a, b) => a.Union(b)) is var bounds && bounds.Size.Length() < 7) continue;
            // Its corners and the middles of its sides, without the eaves.
            // The short path through the churchyard leads to the door of the tower.
            foreach (var (plan, line) in land.Roads.Where(r => !(t.Model.StartsWith("town/church") && Vector2.Distance(r.Line.Points[^1], Church) < 24)))
                for (int k = 0; k < 9; k++)
                {
                    var p = Vector3.Transform(new Vector3(bounds.Center.X + bounds.Size.X * 0.42f * (k % 3 - 1), 0, bounds.Center.Z + bounds.Size.Z * 0.42f * (k / 3 - 1)), Map.Value.PlaceOf(t));
                    Assert.True(line.Distance(new(p.X, p.Z)) > plan.Width / 2, $"{t.Model} at {t.X} {t.Z} stands on a road");
                }
        }
    }

    private static Paths Ways(Vector2 min, Vector2 max, bool upstairs)
    {
        var things = Around((min + max) / 2, Vector2.Distance(min, max) / 2 + 12).Where(t => !t.Loose).ToList();
        things.Select(t => t.Model).Distinct().AsParallel().ForAll(n => Body(n));
        things.RemoveAll(t => !Body(t.Model).Blocks);
        return new(Map.Value.Terrain, min, max, [.. things.Select(t => (Body(t.Model).Solid, Map.Value.PlaceOf(t)))],
            upstairs ? things.SelectMany(t => Body(t.Model).Rises.Select(r => (r, Map.Value.PlaceOf(t)))) : null);
    }

    private static IEnumerable<Thing> Around(Vector2 at, float reach) => Map.Value.Things.Values.Where(t => Vector2.Distance(new(t.X, t.Z), at) < reach);
    private static Vector3 Ground(Vector2 p) => new(p.X, Map.Value.Terrain.Height(p.X, p.Y), p.Y);
    private static Vector2 Front(Thing roof, float far) => Vector3.Transform(new(0, 0, far), Map.Value.PlaceOf(roof)) is var p ? new(p.X, p.Z) : default;

    [Fact]
    public void WaysLeadFromTheMarketToEveryHouse()
    {
        var ways = Ways(new(-345, -1120), new(-95, -895), upstairs: false);
        Assert.True(ways.IsFree(Market));
        var closed = Homes(-1).AsParallel().Where(h => !ways.Leads(Ground(Front(h.Roof, 6.5f)), Ground(Market))).Select(h => $"{h.Roof.Model} at {h.Roof.X:0} {h.Roof.Z:0}").ToList();
        Assert.True(closed.Count == 0, string.Join("; ", closed));
    }

    /// <summary>The houses of the village in four parts, or all of them.</summary>
    private static List<(Thing Roof, Room Room)> Homes(int part) =>
        [.. Houses.Where(h => h.Roof.X is > -340 and < -100 && h.Roof.Z is > -1115 and < -900 && In(h.Room).Any(t => Sleepers(t) > 0)).Where((_, i) => part < 0 || i % 4 == part)];

    [Theory, InlineData(0), InlineData(1), InlineData(2), InlineData(3)]
    public void WaysLeadFromTheDoorToEveryBed(int part)
    {
        int beds = 0;
        var homes = Homes(part);
        homes.SelectMany(h => Around(new(h.Roof.X, h.Roof.Z), 31)).Select(t => t.Model).Distinct().AsParallel().ForAll(n => Body(n));
        var closed = homes.AsParallel().SelectMany(h =>
        {
            var (roof, room) = h;
            var (at, wrong) = (new Vector2(roof.X, roof.Z), new List<string>());
            var ways = Ways(at - new Vector2(13), at + new Vector2(13), upstairs: true);
            var door = Ground(Front(roof, 6.5f));
            foreach (var bed in In(room).Where(t => Sleepers(t) > 0))
            {
                Interlocked.Increment(ref beds);
                var lies = Map.Value.PositionOf(bed);
                // Where one gets up: a place on that floor right beside the bed.
                var side = Enumerable.Range(0, 48).Select(k => lies + new Vector3(MathF.Sin(k * MathF.PI / 12), 0, MathF.Cos(k * MathF.PI / 12)) * (k < 24 ? 1.25f : 1.5f) + new Vector3(0, 0.05f, 0))
                    .Where(p => room.Holds(p + new Vector3(0, 0.3f, 0), 0) && ways.IsFree(p) && MathF.Abs(ways.GroundAt(p) - lies.Y) < 0.15f).ToList();
                if (!side.Any(p => ways.Leads(p, door))) wrong.Add($"{roof.Model} at {roof.X:0} {roof.Z:0}: {bed.Model} at {bed.X:0.0} {bed.Z:0.0}, {lies.Y - Ground(at).Y:0.0} up, {side.Count} places beside it");
            }
            return wrong;
        }).ToList();
        Assert.True(closed.Count == 0, $"{closed.Count} of {beds} beds: {string.Join("; ", closed.Take(12))}");
        Assert.InRange(beds, 20, 70);
    }

    [Fact]
    public void ThePlayerWalksThroughTheChurchToTheAltarAndBack()
    {
        using var world = At(Church + new Vector2(-27, 0));
        foreach (float x in (float[])[-16, -9.6f, 9.2f]) Go(world, Church + new Vector2(x, 0));
        Assert.True(Inside(world, "town/church-roof"));
        foreach (float x in (float[])[-16, -27]) Go(world, Church + new Vector2(x, 0));
    }

    [Theory, InlineData("hall-roof"), InlineData("inn-roof")]
    public void ThePlayerWalksInAndOut(string house)
    {
        var roof = Assert.Single(Houses, h => h.Roof.Model == house).Roof;
        var ahead = Vector3.TransformNormal(Vector3.UnitZ, Map.Value.PlaceOf(roof));
        Vector2 front = new(ahead.X, ahead.Z), middle = new(roof.X, roof.Z);
        using var world = At(middle + front * 7);
        Go(world, middle + front * 2.9f);
        Assert.True(Inside(world, house));
        Go(world, middle + front * 7);
    }

    /// <summary>The world with only what stands near a place.</summary>
    private static GameWorld At(Vector2 start, float reach = 50, float hour = 12)
    {
        var map = Load();
        foreach (int far in map.Things.Where(t => Vector2.Distance(new(t.Value.X, t.Value.Z), start) > reach).Select(t => t.Key).ToList()) map.Things.Remove(far);
        map.People.Clear();
        (map.Start, map.Hour) = (start, hour);
        var names = map.Things.Values.Select(t => t.Model).Distinct().ToList();
        names.AsParallel().ForAll(n => Body(n));
        var world = new GameWorld(map, names.ToDictionary(n => n, Body));
        for (int i = 0; i < 30; i++) world.Advance(default);
        return world;
    }

    private static bool Inside(GameWorld world, string roof) => Houses.Any(h => h.Roof.Model == roof && h.Room.Holds(world.Player.Position + new Vector3(0, 0.5f, 0), 0));

    private static void Go(GameWorld world, Vector2 to)
    {
        for (int i = 0; i < 60 * 25; i++)
        {
            var gap = to - new Vector2(world.Player.Position.X, world.Player.Position.Z);
            if (gap.Length() < 0.25f) return;
            gap = Vector2.Normalize(gap) * 1.9f;
            world.Advance(new(new(gap.X, 0, gap.Y)));
        }
        Assert.Fail($"did not get to {to}, but to {world.Player.Position}");
    }

    [Fact]
    public void SixNamedFarmsHaveHerdsWithRoomAndEveryPlaceHasCatsAndDogs()
    {
        var map = Map.Value;
        var farms = map.Names.Values.Where(n => n.Kind == NameKind.Farm).ToList();
        Assert.Equal(6, farms.Select(f => f.Text).Distinct().Count());
        Assert.All(farms, f => Assert.Contains(map.Herds, h => h.Key.StartsWith(f.Text.ToLowerInvariant())));
        foreach (var coat in (Axiom.Core.Beasts.Coat[])[Axiom.Core.Beasts.Coat.PiedCow, Axiom.Core.Beasts.Coat.Sheep, Axiom.Core.Beasts.Coat.PinkPig]) Assert.Contains(map.Herds.Values, h => h.Coat == coat);
        foreach (var (name, herd) in map.Herds)
        {
            var (sin, cos) = MathF.SinCos(herd.Turn * MathF.PI / 180);
            foreach (var t in map.Things.Values.Where(Near))
            {
                float dx = t.X - herd.X, dz = t.Z - herd.Z, x = dx * cos - dz * sin, z = dx * sin + dz * cos;
                Assert.False(MathF.Abs(x) < herd.Width / 2 - 0.9f && MathF.Abs(z) < herd.Depth / 2 - 0.9f, $"{t.Model} stands among the herd of {name}");
            }
        }
        foreach (var (name, _) in map.Animals.Where(a => a.Value.Z < -700))
            if (name.Contains('-')) Assert.Contains(farms, f => name.StartsWith(f.Text.ToLowerInvariant()));
        Assert.InRange(map.Animals.Count(a => a.Value.Z < -700), 15, 30);
    }

    /// <summary>The ways of a farm are made when the player comes, and not before.</summary>
    [Fact]
    public void CatsAndDogsLiveWhereThePlayerIs()
    {
        using var world = At(new(-62, -958), 75, 9);
        var moved = new Dictionary<string, float>();
        var before = world.Wildlife.Pets.ToDictionary(p => p.Name, p => p.Position);
        for (int i = 0; i < 60 * 120; i++)
        {
            world.Advance(default);
            foreach (var pet in world.Wildlife.Pets) moved[pet.Name] = MathF.Max(moved.GetValueOrDefault(pet.Name), Vector3.Distance(pet.Position, before[pet.Name]));
        }
        Assert.True(moved["grisla-dog"] > 0.5f || moved["grisla-cat"] > 0.5f, "nobody moves at the farm");
        Assert.Equal(0, moved["klovra-dog"], 0.01f);
        var ways = world.Village.Quarters!.Around("grisla-dog", new(-62, -958))!;
        Assert.Null(world.Village.Quarters!.Around("klovra-dog", new(-62, -958)));
        foreach (var name in (string[])["grisla-dog", "grisla-cat"]) Assert.True(ways.IsFree(new Vector2(before[name].X, before[name].Z)), $"{name} has no room at home");
    }
}

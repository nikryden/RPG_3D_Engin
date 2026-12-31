using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.People;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

public class VillageTests
{
    internal static readonly Lazy<Dictionary<string, BakedModel>> Models = new(() => Valley().Things.Values.Select(t => t.Model).Append("cottage").Append("wood/half").Distinct()
        .AsParallel().ToDictionary(n => n, n => BakedModel.Load(Repo.Model(n), levels: false)));

    internal static WorldMap Valley() => WorldFile.Load(Path.Combine(Repo.Root, "content", "worlds", "valley.world"));
    internal static Dictionary<string, PersonCard> Cards(WorldMap map) => map.People.ToDictionary(n => n, n => PersonCard.Load(Path.Combine(Repo.Root, "content", "people", n + ".person")));
    private static Vector2 Flat(Vector3 p) => new(p.X, p.Z);

    [Fact]
    public void EveryPlaceInADailyPlanExists()
    {
        var map = Valley();
        Assert.Equal(5, map.People.Count);
        foreach (var card in Cards(map).Values)
        {
            Assert.All(card.Day, d => Assert.True(map.Places.ContainsKey(d.Place), $"{card.Name}: {d.Place}"));
            Assert.All((string[])["hello", "name", "work", "asleep"], t => Assert.Contains(card.Answers, a => a.Topic == t));
        }
    }

    [Fact]
    public void PlacesAndPeopleSurviveSaving()
    {
        var map = new WorldMap();
        map.Places["mill"] = new(1.5f, -2.25f, 90, 0.5f);
        map.People.Add("ann");
        var read = WorldFile.Read(WorldFile.Write(map));
        Assert.Equal(map.Places["mill"], read.Places["mill"]);
        Assert.Equal(["ann"], read.People);
    }

    [Fact]
    public void WaysGoThroughDoorsAndNotThroughWalls()
    {
        var map = new WorldMap();
        // A square of walls around the start, with a door on the side of +Z.
        var model = Models.Value["cottage"];
        var paths = new Paths(map.Terrain, new(-12, -12), new(12, 12), [(model.Solid, Matrix4x4.CreateTranslation(0, map.Terrain.Height(0, 0), 0))]);
        float land = map.Terrain.Height(0, 0);
        var way = paths.Find(new(0, map.Terrain.Height(0, -8), -8), new(0, land, 0)).ConvertAll(c => c.Flat);
        Assert.Equal(new Vector2(0, 0), way[^1]);
        Assert.True(way.Count >= 3, "it must go around the house");
        for (var (i, at) = (0, new Vector2(0, -8)); i < way.Count; at = way[i++]) Assert.True(paths.IsClear(at, way[i]));
        Assert.Contains(Enumerable.Range(1, way.Count - 1), i => Crosses(way[i - 1], way[i]));
        Assert.False(paths.IsFree(new Vector2(4.2f, 0)));

        static bool Crosses(Vector2 a, Vector2 b) => (a.Y - 2.74f) * (b.Y - 2.74f) <= 0 && MathF.Abs(a.X + (b.X - a.X) * (2.74f - a.Y) / (b.Y - a.Y + 1e-6f) - 1.5f) < 0.6f;
    }

    [Fact]
    public void EverybodyGetsThroughTheDay()
    {
        var map = Valley();
        map.Hour = 4;
        using var world = new GameWorld(map, Models.Value, Cards(map)) { HoursPerSecond = 1 / 60f };
        world.Village.People.ToList().ForEach(p => Assert.Equal(Act.Sleep, p.Act));
        var late = new Dictionary<string, float>();
        var arrived = new HashSet<(string, float)>();
        for (int i = 0; i < 24 * 60 * 60; i++)
        {
            world.Advance(default);
            foreach (var p in world.Village.People)
            {
                var duty = p.Card.DutyAt(world.Hour)!;
                var place = map.Places[duty.Place];
                bool there = !p.Walking && p.Act == duty.Act && Vector2.Distance(Flat(p.Position), new(place.X, place.Z)) < 0.05f
                    && (p.Act != Act.Sleep || MathF.Abs(p.Position.Y - map.PositionOf(place).Y) < 0.05f);
                there |= duty.Act == Act.Chop && p.OnErrand; // carrying wood is part of it, and what is in the arms is delivered before a meal
                float patience = p.Card.Day.Any(d => d.Act == Act.Chop) ? 100 : 45;
                late[p.Key] = there ? 0 : late.GetValueOrDefault(p.Key) + Physics.Step;
                if (there) arrived.Add((p.Key, duty.Hour));
                Assert.True(late[p.Key] < patience, $"{p.Key} does not get to {duty.Place}, and is at {p.Position}");
                Assert.InRange(p.Speed, 0, 1.8f);
            }
        }
        Assert.Equal(world.Village.People.Sum(p => p.Card.Day.Count), arrived.Count);
    }

    [Fact]
    public void TheSameWishesGiveTheSameDay()
    {
        Vector3[] Run()
        {
            var map = Valley();
            map.Hour = 8.9f;
            using var world = new GameWorld(map, Models.Value, Cards(map)) { HoursPerSecond = 1 / 20f };
            for (int i = 0; i < 1500; i++) world.Advance(new(new Vector3(1.5f, 0, MathF.Sin(i * 0.01f) * 2)));
            return [world.Player.Position, .. world.Village.People.Select(p => p.Position)];
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void TalkingOpensNewTopics()
    {
        var map = Valley();
        map.Hour = 7;
        map.Start = new(map.Places["table"].X, map.Places["table"].Z + 1.7f);
        using var world = new GameWorld(map, Models.Value, Cards(map));
        var north = new Vector3(0, 0, -1);
        for (int i = 0; i < 20; i++) world.Advance(new(default, Aim: north));
        Assert.Equal("alma", world.Village.Near?.Key);

        world.Advance(new(default, Use: true, Aim: north));
        var talk = world.Village.Talk!;
        Assert.StartsWith("Good morning", talk.Line);
        Assert.DoesNotContain("oven", talk.With.Topics);
        world.Advance(new(default, Ask: "oven")); // nobody mentioned it yet
        Assert.StartsWith("Good morning", talk.Line);
        world.Advance(new(default, Ask: "work"));
        Assert.DoesNotContain("[", talk.Line);
        Assert.Contains("oven", talk.With.Topics);
        Assert.True(talk.With.Speaking > 1);

        for (int i = 0; i < 120; i++) world.Advance(default);
        float towards = MathF.Atan2(world.Player.Position.X - talk.With.Position.X, world.Player.Position.Z - talk.With.Position.Z);
        Assert.InRange(MathF.Abs(MathF.IEEERemainder(talk.With.Facing - towards, MathF.Tau)), 0, 0.2f);

        world.Advance(new(default, Use: true));
        Assert.Null(world.Village.Talk);
        Assert.False(talk.With.Listening);
        // Walking away ends a talk as well.
        world.Advance(new(default, Aim: north));
        world.Advance(new(default, Use: true, Aim: north));
        Assert.NotNull(world.Village.Talk);
        for (int i = 0; i < 120; i++) world.Advance(new(new Vector3(0, 0, 3)));
        Assert.Null(world.Village.Talk);
    }

    [Fact]
    public void ThePlayerCannotWalkThroughPeople()
    {
        var map = Valley();
        map.Hour = 7;
        map.Start = new(map.Places["block"].X + 2, map.Places["block"].Z);
        using var world = new GameWorld(map, Models.Value, Cards(map));
        for (int i = 0; i < 90; i++) world.Advance(new(new Vector3(-2, 0, 0)));
        var torvin = world.Village.People.Single(p => p.Key == "torvin");
        Assert.InRange(Vector2.Distance(Flat(world.Player.Position), Flat(torvin.Position)), 0.4f, 1.5f);
    }
}

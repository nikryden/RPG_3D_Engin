using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.People;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>The first people of Aflyn, who live beside those of Grodr in the same world.</summary>
public class NeighborsTests
{
    private static readonly string[] Aflyn = ["astrid", "gorm", "halvard", "ketil", "ragna", "signe", "tove"];
    private static readonly Vector2 Market = new(-240, -1014);

    private static WorldMap Land() => WorldFile.Load(Path.Combine(Repo.Root, "content", "worlds", "hearthland.world"));
    private static readonly Lazy<Dictionary<string, BakedModel>> Models = new(() => World().Things.Values.Select(t => t.Model).Distinct()
        .AsParallel().ToDictionary(n => n, n => BakedModel.Load(Repo.Model(n), levels: false)));

    /// <summary>Aflyn without its farms, animals and garden plants.</summary>
    private static WorldMap World(Vector2? start = null)
    {
        var map = Land();
        foreach (int far in map.Things.Where(t => Vector2.Distance(new(t.Value.X, t.Value.Z), new(-215, -1020)) > 110
            || t.Value.Model.StartsWith("garden/") || t.Value.Model.StartsWith("church/grave")).Select(t => t.Key).ToList()) map.Things.Remove(far);
        map.Animals.Clear();
        map.Herds.Clear();
        map.Start = start ?? Market;
        return map;
    }

    private static GameWorld Start(float hour, Vector2? start = null)
    {
        var map = World(start);
        map.Hour = hour;
        return new(map, Models.Value, VillageTests.Cards(map)) { HoursPerSecond = 1 / 60f };
    }

    private static Vector2 Flat(Vector3 p) => new(p.X, p.Z);
    private static Villager Of(GameWorld world, string name) => world.Village.People.First(p => p.Key == name);

    [Fact]
    public void EverybodyInTheLandHasPlacesAndAnswers()
    {
        var map = Land();
        Assert.Superset(Aflyn.ToHashSet(), map.People.ToHashSet());
        foreach (var card in VillageTests.Cards(map).Values)
        {
            Assert.All(card.Day, d => Assert.True(map.Places.ContainsKey(d.Place), $"{card.Name}: {d.Place}"));
            Assert.All((string[])["hello", "name", "work", "asleep", "goodbye"], t => Assert.Contains(card.Answers, a => a.Topic == t));
            Assert.All(card.Answers.SelectMany(a => PersonCard.TopicsIn(a.Text)), t => Assert.True(card.Answers.Any(a => a.Topic == t), $"{card.Name} has no answer to {t}"));
        }
    }

    [Fact]
    public void EverybodyInAflynGetsThroughTheDay()
    {
        // A day and some hours, because the last ones of a day are spent asleep.
        using var world = Start(5);
        var late = new Dictionary<string, float>();
        var here = Aflyn.Select(n => Of(world, n)).ToList();
        for (int i = 0; i < 26 * 60 * 60; i++)
        {
            world.Advance(default);
            foreach (var p in here)
            {
                var duty = p.Card.DutyAt(world.Hour)!;
                var place = world.Map.Places[duty.Place];
                bool there = !p.Walking && p.Act == duty.Act && Vector2.Distance(Flat(p.Position), new(place.X, place.Z)) < 0.05f || duty.Act == Act.Forge && p.OnErrand;
                late[p.Key] = there ? 0 : late.GetValueOrDefault(p.Key) + Physics.Step;
                // It is at most 120 m from the church to the inn, and stairs take time.
                Assert.True(late[p.Key] < 130, $"{p.Key} does not get to {duty.Place} at {world.Hour:0.0}, and is at {p.Position}");
                Assert.InRange(p.Speed, 0, 1.8f);
            }
        }
    }

    [Fact]
    public void AWayLeadsToEveryPlaceAndBack()
    {
        using var world = Start(12);
        var square = world.Map.PositionOf(new Place(Market.X, Market.Y));
        foreach (string name in Aflyn)
        {
            var ways = world.Village.Quarters!.AroundPerson(name, Market)!;
            foreach (string place in world.Village.People.First(p => p.Key == name).Card.Day.Select(d => d.Place).Distinct())
            {
                var at = world.Map.PositionOf(world.Map.Places[place]);
                Assert.True(ways.Leads(square, at) && ways.Leads(at, square), $"{name} is shut in at {place}");
            }
        }
    }

    [Fact]
    public void TheCouncilMeetsAtNoon()
    {
        using var world = Start(10.9f);
        while (world.Hour < 12.3f) world.Advance(default);
        foreach (string name in Aflyn)
        {
            var person = Of(world, name);
            Assert.Equal(Act.Sit, person.Act);
            Assert.InRange(Vector2.Distance(Flat(person.Position), new(-255, -991.2f)), 0, 3);
        }
    }

    [Fact]
    public void TheSmithHeatsTheIronAgainAndStrikesIt()
    {
        using var world = Start(7);
        var ragna = Of(world, "ragna");
        int heated = 0, blows = 0;
        var before = ragna.Act;
        for (int i = 0; i < 90 * 60; i++)
        {
            world.Advance(default);
            if (ragna.Act == Act.Heat && before != Act.Heat) heated++;
            before = ragna.Act;
            blows += world.Sounds.Count(s => s.Kind == SoundKind.Clang);
        }
        Assert.InRange(heated, 2, 5);
        Assert.InRange(blows, 30, 75);
    }

    [Fact]
    public void WhoIsFarAwayIsWhereTheDayWantsIt()
    {
        // Seen from Grodr, people in Aflyn need no ways. They change their place at once, and nobody sees it.
        using var world = Start(10.95f, Vector2.Zero);
        world.Advance(default);
        var halvard = Of(world, "halvard");
        Assert.Equal(Act.Stand, halvard.Act);
        while (world.Hour < 11.05f) world.Advance(default);
        Assert.Equal(Act.Sit, halvard.Act);
        var seat = world.Map.Places["seat-halvard"];
        Assert.InRange(Vector2.Distance(Flat(halvard.Position), new(seat.X, seat.Z)), 0, 0.01f);
        // And when the player comes, the same person gets up and walks.
        world.Restart(Market);
        world.Hour = 12.6f;
        for (int i = 0; i < 240; i++) world.Advance(default);
        Assert.True(halvard.Walking || Of(world, "halvard").Walking);
    }
}

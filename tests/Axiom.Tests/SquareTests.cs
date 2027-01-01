using System.Globalization;
using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>The people of Aflyn together: in church in the morning, on the full square, children at play, and the one who looks after the lamps.</summary>
public class SquareTests
{
    private static bool OnSquare(Villager p) => Vector2.Distance(new(p.Position.X, p.Position.Z), new(-247, -1019)) < 24;
    private static void Until(GameWorld world, float hour, Action? each = null)
    {
        while (world.Hour < hour) { world.Advance(default); each?.Invoke(); }
    }

    [Fact]
    public void TheSquareIsFullWhileTheMarketIsOpen()
    {
        using var world = MarketTests.Start(10.4f);
        for (float hour = 10.5f; hour < 11.6f; hour += 0.5f)
        {
            Until(world, hour);
            var here = world.Village.People.Where(OnSquare).ToList();
            Assert.True(here.Count >= 24, $"{here.Count} people on the square at {hour}");
            Assert.True(here.Count(p => p.Size < 1) >= 5, "no children");
        }
    }

    [Fact]
    public void NobodyTalksToTheAirOrSharesAPlace()
    {
        using var world = MarketTests.Start(12);
        var map = world.Map;
        foreach (float hour in (float[])[9.7f, 11, 12.1f, 13.2f, 14.5f, 15.5f])
        {
            var places = world.Village.People.Select(p => (p.Key, Duty: p.Card.DutyAt(hour)!)).ToList();
            foreach (var same in places.GroupBy(p => p.Duty.Place).Where(g => g.Count() > 1)) Assert.Fail($"{string.Join(" and ", same.Select(p => p.Key))} at {same.Key} at {hour}");
            foreach (var (key, duty) in places.Where(p => p.Duty.Place.StartsWith("group-")))
                Assert.True(places.Count(p => p.Duty.Place.StartsWith(duty.Place[..8])) > 1, $"{key} talks alone at {hour}");
        }
    }

    [Fact]
    public void PeopleComeToChurchAndHearASermon()
    {
        using var world = MarketTests.Start(4.9f);
        var service = Assert.Single(world.Village.Services);
        var lines = new List<string>();
        int strokes = 0, before = 0;
        Until(world, 8.6f, () =>
        {
            int now = world.Sounds.Count(s => s.Kind == SoundKind.Bell);
            strokes += now;
            if (service.Line is null && lines.Count == 0) before += now;
            if (service.Line is { } line && !lines.Contains(line)) lines.Add(line);
            if (service.Speaking) Assert.Equal(Act.Preach, service.Priest.Act);
        });
        Assert.True(strokes >= 6 && before == strokes, $"{strokes} strokes, {before} of them before");
        Assert.InRange(lines.Count, 4, 9);
        var sitting = world.Village.People.Where(p => p.Act == Act.Sit && !p.Walking && p.Position.X is > -176 and < -164 && p.Position.Z is > -1038 and < -1026).ToList();
        Assert.True(sitting.Count >= 20, $"{sitting.Count} in the pews: {string.Join(" ", sitting.Select(p => p.Key))}");
        Assert.Contains(sitting, p => p.Size < 0.7f);
        // The priest stands in the pulpit, above them all.
        Assert.True(service.Priest.Position.Y > sitting.Max(p => p.Position.Y) + 0.9f);
    }

    [Fact]
    public void AnotherDayHasAnotherSermon() => Assert.True(PersonCard.Load(Path.Combine(Repo.Root, "content", "people", "halvard.person")).Sermons.Count > 2);

    [Fact]
    public void ChildrenPlayCatch()
    {
        using var world = MarketTests.Start(9.8f);
        var game = Assert.Single(world.Village.Games);
        Assert.Equal(4, game.Children.Count);
        float furthest = 0, way = 0;
        var last = game.Children.ToDictionary(c => c, c => c.Position);
        var middle = world.Map.PositionOf(world.Map.Places["play-1"]);
        Until(world, 10.4f, () =>
        {
            foreach (var child in game.Children)
            {
                furthest = MathF.Max(furthest, Vector3.Distance(child.Position, middle));
                way += Vector3.Distance(child.Position, last[child]);
                last[child] = child.Position;
            }
        });
        Assert.True(game.Catches >= 2, $"{game.Catches} times caught");
        Assert.True(way > 60, $"they ran {way:0} m");
        Assert.True(furthest < 15, $"somebody ran {furthest:0} m away");
    }

    [Fact]
    public void TheLamplighterLightsTheSquareAndPutsItOut()
    {
        using var evening = MarketTests.Start(17.5f);
        var round = Assert.Single(evening.Village.Lamplighters);
        Assert.Equal("sten", round.Person.Key);
        Assert.True(round.Lamps.Count >= 8);
        Assert.DoesNotContain(round.Lamps, evening.Lamps.Burns);
        // He stands below each lamp when it starts to burn.
        var lit = new HashSet<int>();
        Until(evening, evening.Lamps.Sunset + 2, () =>
        {
            foreach (int lamp in round.Lamps)
                if (evening.Lamps.Burns(lamp) && lit.Add(lamp))
                    Assert.True(Vector3.Distance(round.Person.Position, evening.Map.PositionOf(evening.Map.Things[lamp])) < 2.5f, "a lamp lit itself");
        });
        Assert.Equal(round.Lamps.Count, lit.Count);
        using var morning = MarketTests.Start(1.4f);
        var back = morning.Village.Lamplighters[0];
        Assert.All(back.Lamps, l => Assert.True(morning.Lamps.Burns(l)));
        float last = 0;
        Until(morning, morning.Lamps.Sunrise + 2, () => { if (back.Lamps.Any(morning.Lamps.Burns)) last = morning.Hour - morning.Lamps.Sunrise; });
        Assert.True(last < 0.7f, $"the last lamp goes out {last:0.0} hours after sunrise");
        Assert.DoesNotContain(back.Lamps, morning.Lamps.Burns);
    }

    [Fact]
    public void NoLampBurnsByDay()
    {
        using var world = MarketTests.Start(12);
        world.Advance(default);
        var lamps = world.Map.Things.Where(t => world.Lamps.IsLamp(t.Value.Model)).ToList();
        Assert.True(lamps.Count > 30);
        Assert.DoesNotContain(lamps, l => world.Lamps.Burns(l.Key));
        // Fires for cooking and work go on.
        Assert.False(world.Lamps.IsLamp("home/hearthfire") || world.Lamps.IsLamp("campfire") || world.Lamps.IsLamp("smith/forge"));
        using var night = MarketTests.Start(23.2f);
        night.Advance(default);
        Assert.All(lamps, l => Assert.True(night.Lamps.Burns(l.Key), l.Value.Model));
    }

    [Fact]
    public void ChildrenAreAsTallAsTheyLook()
    {
        var sizes = new List<float>();
        foreach (string file in Directory.GetFiles(Path.Combine(Repo.Root, "content", "people"), "*.person"))
        {
            float tall = float.Parse(File.ReadLines(Path.ChangeExtension(file, ".look")).First(l => l.StartsWith("height ")).Split(' ')[1], CultureInfo.InvariantCulture);
            var card = PersonCard.Load(file);
            if (tall < 1.5f) { Assert.Equal(tall, card.Height, 2); sizes.Add(tall); }
            else Assert.Equal(1, card.Size);
        }
        Assert.True(sizes.Count >= 6 && sizes.Max() - sizes.Min() > 0.4f);
    }
}

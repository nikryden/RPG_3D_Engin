using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>The guards of Aflyn: rounds, eyes, ears, and what they do about the player.</summary>
public class GuardTests
{
    private static Guard Of(GameWorld world, string name) => world.Watch.Guards.Single(g => g.Person.Key == name);

    private static bool Until(GameWorld world, float seconds, Func<bool> done, Wishes wishes = default)
    {
        for (int i = 0; i < seconds * 60; i++)
        {
            world.Advance(wishes);
            if (done()) return true;
        }
        return false;
    }

    /// <summary>Waits until the ways are known and the guard is on the round.</summary>
    private static Guard Ready(GameWorld world, string name)
    {
        var guard = Of(world, name);
        Assert.True(Until(world, 60, () => guard.Now == Duties.Patrol && guard.Person.Walking), $"{name} does not start: {guard.Now}");
        return guard;
    }

    [Fact]
    public void RoundsCanBeWalkedAndSomebodyIsAlwaysOnWatch()
    {
        using var world = MarketTests.Start(14);
        Ready(world, "gunnar");
        var ways = world.Village.Quarters!.AroundPerson("gunnar", new(world.Player.Position.X, world.Player.Position.Z))!;
        var bad = world.Watch.Guards.SelectMany(g => g.Route.Select((p, i) => (Name: $"{g.Person.Key}-{i + 1}", At: p))).Where(p => !ways.IsFree(p.At) || !ways.Leads(world.Player.Position, p.At)).ToList();
        Assert.True(bad.Count == 0, string.Join(", ", bad.Select(b => $"{b.Name} {b.At.X:0.0} {b.At.Z:0.0}")));
        for (float hour = 0; hour < 24; hour += 0.1f) Assert.Contains(world.Watch.Guards, g => g.Person.Card.DutyAt(hour)!.Act == Act.Patrol);
        foreach (var guard in world.Watch.Guards)
            foreach (var deed in Enum.GetValues<Deed>().Where(d => d != Deed.None)) Assert.NotNull(guard.Person.Card.AnswerTo("caught " + deed.ToString().ToLowerInvariant(), 12));
    }

    [Fact]
    public void AGuardWalksTheRoundAndMindsNobodyWhoBehaves()
    {
        using var world = MarketTests.Start(14);
        var guard = Ready(world, "gunnar");
        var seen = new HashSet<int>();
        Until(world, 100, () =>
        {
            for (int i = 0; i < guard.Route.Count; i++) if (Vector3.Distance(guard.Route[i], guard.Person.Position) < 0.6f) seen.Add(i);
            Assert.True(guard.Now is Duties.Patrol or Duties.Notice or Duties.Search, $"{guard.Now}");
            return false;
        });
        Assert.True(seen.Count >= 3, $"{seen.Count} places in 100 seconds");
        Assert.Null(world.Village.Talk);
    }

    [Fact]
    public void EyesSeeAheadAndNotThroughWallsOrBackwards()
    {
        using var world = MarketTests.Start(14);
        var guard = Ready(world, "gunnar");
        Until(world, 40, () => guard.Person.Act == Act.Patrol && !guard.Person.Walking && guard.Person.ActTime > 0.2f);
        var at = guard.Person.Position;
        var ahead = new Vector3(MathF.Sin(guard.Person.Facing), 0, MathF.Cos(guard.Person.Facing));
        float See(Vector3 to) { world.Player.MoveTo(to with { Y = world.Terrain.Height(to.X, to.Z) + 0.1f }); return guard.Sees(world); }
        float near = See(at + ahead * 4), far = See(at + ahead * 9);
        Assert.True(near > far && far > 0, $"near {near}, far {far}");
        Assert.Equal(0, See(at - ahead * 4));
        Assert.Equal(0, See(at + ahead * 40));
        // Walls hide whoever is in a house.
        Assert.Equal(0, See(new(-233.4f, 0, -982.4f)));
        // In the dark one has to come closer, or carry a light.
        float day = world.Watch.Light;
        world.Hour = 1;
        world.Lamps.Advance(1, world.Climate.Time);
        See(at + ahead * 9);
        Assert.True(world.Watch.Light < day);
    }

    [Fact]
    public void ANoiseIsLookedInto()
    {
        using var world = MarketTests.Start(14);
        var guard = Ready(world, "gunnar");
        // Something heavy falls down behind his back.
        var ahead = new Vector3(MathF.Sin(guard.Person.Facing), 0, MathF.Cos(guard.Person.Facing));
        var place = guard.Person.Position - ahead * 9;
        world.Physics.AddLoose(Repo.Crate, place + new Vector3(0, 5, 0), Quaternion.Identity, 1, "crate");
        Assert.True(Until(world, 4, () => guard.Now == Duties.Notice), $"he heard nothing, {guard.Now}");
        Assert.True(Until(world, 4, () => guard.Now == Duties.Search));
        Assert.True(Until(world, 25, () => Vector3.Distance(guard.Person.Position, guard.Goal) < 4), $"{Vector3.Distance(guard.Person.Position, guard.Goal):0.0} m away");
        Assert.True(Until(world, 40, () => guard.Now == Duties.Patrol), "he never goes back to his round");
        Assert.Equal(0, world.Watch.Warnings);
    }

    [Fact]
    public void WhoeverThrowsThingsOnTheSquareIsSpokenTo()
    {
        using var world = MarketTests.Start(14);
        var guard = Ready(world, "gunnar");
        for (int time = 1; time <= 3; time++)
        {
            Until(world, 60, () => guard.Now == Duties.Patrol && guard.Person.Walking);
            var ahead = new Vector3(MathF.Sin(guard.Person.Facing), 0, MathF.Cos(guard.Person.Facing));
            var stand = guard.Person.Position + ahead * 6;
            world.Player.MoveTo(stand with { Y = world.Terrain.Height(stand.X, stand.Z) + 0.1f });
            var thing = world.Physics.AddLoose(Repo.Lantern, world.Player.Position + world.Player.Forward * 0.5f + new Vector3(0, 0.3f, 0), Quaternion.Identity, 1, "lantern");
            Assert.True(Until(world, 2, () => world.Carrying is not null, new(default, Use: world.Carrying is null)) || world.Carrying is not null, "nothing in the hand");
            world.Advance(new(default, Throw: true, Aim: ahead + new Vector3(0, 0.3f, 0)));
            Assert.True(Until(world, 30, () => world.Village.Talk is not null), $"time {time}: nobody comes, {guard.Now}, aware {guard.Aware:0.00}, last {world.Watch.Last.Deed}");
            Assert.Contains(world.Village.Talk!.With, world.Watch.Guards.Select(g => g.Person));
            Assert.Equal(time, MathF.Round(world.Watch.Warnings, 1));
            world.Advance(new(default, Ask: PersonCard.Goodbye));
            Assert.Null(world.Village.Talk);
            Assert.Equal(Deed.None, world.Watch.Last.Deed);
        }
        // After the third time he stays close.
        Assert.True(Until(world, 5, () => world.Watch.Guards.Any(g => g.Now == Duties.Escort)), $"{guard.Now}");
        Assert.True(Until(world, 90, () => world.Watch.Guards.All(g => g.Now != Duties.Escort)), "he never leaves");
    }

    [Fact]
    public void AtNightStrangersDoNotBelongIntoHouses()
    {
        using var world = MarketTests.Start(23.5f);
        Ready(world, "sigrid");
        world.Player.MoveTo(world.Map.PositionOf(world.Map.Places["hearth-gunnar"]) + new Vector3(0, 0.1f, 0));
        Until(world, 0.5f, () => false);
        Assert.Equal(Deed.House, world.Watch.Last.Deed);
        Assert.True(world.Watch.IsNight);
    }
}

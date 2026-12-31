using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.World;
using Axiom.Sim;
using Axiom.Sim.Wild;
using Xunit;

namespace Axiom.Tests;

/// <summary>What the seasons do to animals.</summary>
public class SeasonBeastTests
{
    private static GameWorld World(float x, float z, float hour, Season season, float part, WeatherKind weather = WeatherKind.Sunny)
    {
        var map = VillageTests.Valley();
        (map.Start, map.Hour, map.Year, map.Weather, map.SeasonDays) = (new(x, z), hour, Year.At(season, part), weather, 4);
        return new(map, VillageTests.Models.Value);
    }

    private static void Pass(GameWorld world, float seconds, Action? look = null)
    {
        for (int i = 0; i < seconds * 60; i++) { world.Advance(default); look?.Invoke(); }
    }

    [Fact]
    public void Frogs_sleep_in_the_mud_through_the_winter()
    {
        using var world = World(-14, -1, 12, Season.Autumn, 0.55f);
        Pass(world, 1);
        var frogs = world.Wildlife.Shore.Frogs;
        Assert.NotEmpty(frogs);
        Assert.Contains(frogs, f => !f.Buried);
        // Two days and nights in the cold.
        (world.Map.Year, world.Map.Hour) = (Year.At(Season.Winter, 0.3f), 12);
        world.Climate.Settle(world.Map);
        bool below = false;
        Pass(world, 60, () => below |= frogs.Any(f => !f.Buried && f.InWater));
        Assert.All(frogs, f => Assert.True(f.Buried, $"{f.Act} at {f.Position}"));
        world.Map.Year = Year.At(Season.Summer, 0.3f);
        world.Climate.Settle(world.Map);
        Pass(world, 40);
        Assert.All(frogs, f => Assert.False(f.Buried));
        Assert.Contains(frogs, f => f.Act == FrogAct.Sit);
    }

    [Fact]
    public void Butterflies_come_with_the_flowers()
    {
        foreach (var (season, some) in ((Season, bool)[])[(Season.Spring, true), (Season.Summer, true), (Season.Winter, false)])
        {
            using var world = World(-6, 6, 12, season, 0.8f);
            Pass(world, 5);
            Assert.NotEmpty(world.Wildlife.Shore.Butterflies);
            Assert.Equal(some, world.Wildlife.Shore.Butterflies.Any(b => !b.Away));
        }
    }

    [Fact]
    public void Fish_are_slow_and_deep_below_the_ice()
    {
        (float Speed, float Deep) Look(Season season)
        {
            using var world = World(-13.5f, -6, 11, season, 0.5f);
            world.Climate.Set(world.Weather);
            float speed = 0, deep = 0;
            int count = 0;
            Pass(world, 12); // time to get down
            Pass(world, 10, () =>
            {
                foreach (var f in world.Wildlife.Water.Fish)
                {
                    var water = world.Terrain.WaterAt(f.Position.X, f.Position.Z)!.Value;
                    (speed, deep, count) = (speed + f.Speed / f.Length, deep + water.Level - f.Position.Y, count + 1);
                }
            });
            return (speed / count, deep / count);
        }
        var (summer, winter) = (Look(Season.Summer), Look(Season.Winter));
        Assert.True(winter.Speed < summer.Speed * 0.6f, $"{summer.Speed} and {winter.Speed} lengths per second");
        Assert.True(winter.Deep > summer.Deep + 0.15f, $"{summer.Deep} and {winter.Deep} m deep");
    }

    [Fact]
    public void In_winter_pets_lie_by_the_fire()
    {
        using var world = World(9, 20, 20.8f, Season.Winter, 0.5f, WeatherKind.Snow);
        Pass(world, 170);
        var inside = world.Wildlife.Pets.Where(p => p.Warming).ToList();
        Assert.True(inside.Count >= 3, string.Join(", ", world.Wildlife.Pets.Select(p => $"{p.Name} {p.Doing} {p.Act} {p.Position}")));
        foreach (var pet in inside)
        {
            Assert.Equal(BeastAct.Curl, pet.Act);
            Assert.True(pet.Position.Y - world.Terrain.Height(pet.Position.X, pet.Position.Z) > 0.05f, $"{pet.Name} is outside");
        }
    }

    [Fact]
    public void On_hot_days_pets_drink_and_look_for_shade()
    {
        using var world = World(9, 20, 14.5f, Season.Summer, 0.5f);
        Assert.True(world.Climate.Temperature > 23, $"{world.Climate.Temperature} degrees");
        bool drank = false, lay = false;
        Pass(world, 240, () => (drank, lay) = (drank || world.Wildlife.Pets.Any(p => p.Drinking), lay || world.Wildlife.Pets.Any(p => p.Act == BeastAct.Lie && p.Panting)));
        Assert.True(drank && lay, $"drank {drank}, lay {lay}");
    }
}

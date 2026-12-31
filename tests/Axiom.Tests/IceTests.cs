using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

public class IceTests
{
    private static readonly Vector2 Middle = new(18, -20);

    private static WorldMap Lake(Season season, float part, out float level, Vector2 start)
    {
        var editor = new WorldEditor(new WorldMap { Start = start, Year = Year.At(season, part), Hour = 12 });
        level = WaterShaper.LevelAt(editor.Map.Terrain, Middle);
        editor.Reshape(WaterShaper.Lake(editor.Map.Terrain, Middle, 13, 2.4f, level));
        return editor.Map;
    }

    [Fact]
    public void Thick_ice_carries_people_and_things_across_a_lake()
    {
        var map = Lake(Season.Winter, 0.6f, out float level, new(5, -20));
        using var world = new GameWorld(map, new Dictionary<string, BakedModel>());
        Assert.True(world.Climate.Ice > 0.08f, $"{world.Climate.Ice} m of ice");
        Assert.Equal(0, world.Wind);
        bool over = false;
        for (int i = 0; i < 60 * 14; i++)
        {
            world.Advance(new(new(2, 0, 0)));
            var at = world.Player.Position;
            if (Vector2.Distance(new(at.X, at.Z), Middle) > 9) continue;
            over = true;
            Assert.Equal(level, at.Y, 0.05f);
            Assert.True(world.Player.OnGround && world.Player.Depth == 0);
        }
        Assert.True(over && world.Player.Position.X > 26, $"got to {world.Player.Position}");

        var crate = world.Place(new(ModelParser.Parse(File.ReadAllText(Repo.Model("crate"))), false), 24, -20, 2);
        for (int i = 0; i < 240; i++) world.Advance(default);
        Assert.InRange(crate.Position.Y, level - 0.02f, level + 0.4f);
        Assert.False(crate.InWater);
    }

    [Fact]
    public void Ice_is_slippery()
    {
        float Glide(Season season)
        {
            var map = Lake(season, 0.6f, out _, season == Season.Winter ? Middle : new(-30, 20));
            using var world = new GameWorld(map, new Dictionary<string, BakedModel>());
            world.Climate.Set(world.Weather with { Snow = 0 });
            for (int i = 0; i < 120; i++) world.Advance(new(new(0, 0, 4)));
            var from = world.Player.Position;
            for (int i = 0; i < 120; i++) world.Advance(default);
            return Vector3.Distance(from, world.Player.Position);
        }
        Assert.True(Glide(Season.Winter) > Glide(Season.Summer) * 1.8f);
    }

    [Fact]
    public void Who_swims_when_the_lake_closes_ends_up_on_the_ice_and_falls_in_when_it_melts()
    {
        var map = Lake(Season.Summer, 0.5f, out float level, Middle);
        using var world = new GameWorld(map, new Dictionary<string, BakedModel>());
        for (int i = 0; i < 120; i++) world.Advance(default);
        Assert.True(world.Player.Swimming);
        // A long cold spell: the weather stays cold for as long as somebody chose snow.
        world.Climate.Kind = WeatherKind.Snow;
        world.HoursPerSecond = 40;
        for (int i = 0; i < 60 * 12; i++) world.Advance(default);
        world.HoursPerSecond = 0;
        for (int i = 0; i < 60; i++) world.Advance(default);
        Assert.True(world.Player.OnGround && !world.Player.Swimming);
        Assert.Equal(level, world.Player.Position.Y, 0.05f);
        world.Climate.Kind = WeatherKind.Sunny;
        (map.Year, world.HoursPerSecond) = (0.3f, 40);
        for (int i = 0; i < 60 * 30 && world.Climate.FrostHours > 0; i++) world.Advance(default);
        world.HoursPerSecond = 0;
        for (int i = 0; i < 120; i++) world.Advance(default);
        Assert.True(world.Climate.FrostHours > 0 || world.Player.Swimming);
    }

    [Fact]
    public void Ways_lead_across_a_frozen_lake()
    {
        foreach (var season in (Season[])[Season.Summer, Season.Winter])
        {
            var map = Lake(season, 0.6f, out float level, default);
            var climate = new Climate();
            climate.Settle(map);
            var paths = new Paths(map.Terrain, new(-5, -45), new(40, 5), [], climate: climate);
            Vector3 from = new(1, map.Terrain.Height(1, -20), -20), to = new(35, map.Terrain.Height(35, -20), -20);
            var way = paths.Find(from, to);
            float length = Vector3.Distance(from, way[0].At);
            for (int i = 1; i < way.Count; i++) length += Vector3.Distance(way[i - 1].At, way[i].At);
            Assert.Equal(season == Season.Winter, length < 36);
            if (season == Season.Winter) Assert.Equal(level, paths.GroundAt(new(Middle.X, level, Middle.Y)), 0.01f);
        }
    }

    /// <summary>Walks from the ice of the valley's lake in all directions, over its edge into the open water of the stream.</summary>
    [Theory]
    [InlineData(0.5f, false)]
    [InlineData(0.5f, true)]
    [InlineData(0.95f, false)]
    public void Nobody_hangs_in_the_air_at_the_edge_of_the_ice(float part, bool jumps)
    {
        var map = Axiom.Tests.VillageTests.Valley();
        (map.Start, map.Hour, map.Year, map.Weather) = (new(-22, -8), 12, Year.At(Season.Winter, part), WeatherKind.Sunny);
        using var world = new GameWorld(map, new Dictionary<string, BakedModel>());
        int swims = 0;
        for (int way = 0; way < 10; way++)
        {
            world.Restart(new Vector2(-22, -8));
            var (sin, cos) = MathF.SinCos(way * MathF.Tau / 10);
            int hangs = 0;
            bool swam = false;
            for (int i = 0; i < 60 * 7; i++)
            {
                world.Advance(new(new Vector3(sin, 0, cos) * 2.5f, jumps && i % 50 == 0));
                var player = world.Player;
                // A jump takes about a second.
                hangs = !player.OnGround && !player.Swimming && player.Climbing is null && player.Depth < 0.3f ? hangs + 1 : 0;
                Assert.True(hangs < 90, $"hangs at {player.Position} on the way {way}");
                swam |= player.Swimming;
            }
            if (swam) swims++;
        }
        Assert.True(swims > 0, "never came to open water");
    }

    [Fact]
    public void Who_swims_in_a_hole_climbs_out_onto_the_ice()
    {
        var map = Axiom.Tests.VillageTests.Valley();
        (map.Start, map.Hour, map.Year, map.Weather) = (new(-26, -14.5f), 12, Year.At(Season.Winter, 0.5f), WeatherKind.Sunny);
        using var world = new GameWorld(map, new Dictionary<string, BakedModel>());
        for (int i = 0; i < 90; i++) world.Advance(default);
        Assert.True(world.Player.Swimming, $"at {world.Player.Position}");
        for (int i = 0; i < 60 * 14 && !(world.Player.OnGround && world.Player.Depth == 0); i++) world.Advance(new(new(2, 0, 3), i % 30 == 0));
        for (int i = 0; i < 30; i++) world.Advance(default);
        Assert.True(world.Player.OnGround && world.Player.Depth == 0, $"at {world.Player.Position}");
        Assert.Equal(map.Terrain.WaterAt(world.Player.Position.X, world.Player.Position.Z)!.Value.Level, world.Player.Position.Y, 0.06f);
    }
}

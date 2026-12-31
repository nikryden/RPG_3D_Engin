using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

public class WaterTests
{
    private static readonly Vector2 Middle = new(18, -20);

    private static WorldEditor WithLake(out float level, float depth = 2.4f)
    {
        var editor = new WorldEditor(new WorldMap());
        level = WaterShaper.LevelAt(editor.Map.Terrain, Middle);
        editor.Reshape(WaterShaper.Lake(editor.Map.Terrain, Middle, 13, depth, level));
        return editor;
    }

    private static float Depth(Terrain t, float x, float z) => t.WaterAt(x, z) is { } w ? w.Level - t.Height(x, z) : -1;

    /// <summary>Water must end below the ground everywhere, or its edge would hang in the air.</summary>
    private static void AssertHolds(Terrain terrain, int x0, int z0, int x1, int z1)
    {
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
                if (terrain.Edits.WaterAt(x, z).Level == 0)
                    foreach (var (dx, dz) in ((int, int)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
                        Assert.True(terrain.Edits.WaterAt(x + dx, z + dz).Level is 0 || Depth(terrain, x + dx, z + dz) < 0, $"open edge at {x + dx} {z + dz}");
    }

    [Fact]
    public void A_lake_is_flat_deep_in_the_middle_and_closed()
    {
        var terrain = WithLake(out float level).Map.Terrain;
        Assert.InRange(Depth(terrain, Middle.X, Middle.Y), 2.2f, 3);
        Assert.Equal(level, terrain.WaterAt(12.3f, -17.8f)!.Value.Level, 0.0001f);
        Assert.Null(terrain.WaterAt(45, -20));
        AssertHolds(terrain, -10, -50, 50, 10);
    }

    [Fact]
    public void A_lake_on_a_slope_gets_banks_that_hold_the_water()
    {
        var terrain = new Terrain();
        var map = new WorldMap();
        var editor = new WorldEditor(map);
        var steep = new Vector2(-20, -124);
        editor.Reshape(WaterShaper.Lake(map.Terrain, steep, 9, 2, WaterShaper.LevelAt(map.Terrain, steep)));
        AssertHolds(map.Terrain, -50, -155, 10, -95);
        Assert.Equal(terrain.Height(60, -124), map.Terrain.Height(60, -124));
    }

    [Fact]
    public void A_river_runs_downhill_whichever_way_it_is_drawn()
    {
        Vector2[] line = [new(4, -152), new(-10, -138), new(-14, -124), new(-28, -114), new(-32, -100)];
        foreach (var drawn in new[] { line, [.. line.Reverse()] })
        {
            var map = new WorldMap();
            new WorldEditor(map).Reshape(WaterShaper.River(map.Terrain, drawn, 6, 1.5f));
            float before = float.MaxValue;
            for (int i = 0; i + 1 < line.Length; i++)
                for (float t = 0.1f; t < 1; t += 0.1f)
                {
                    var p = Vector2.Lerp(line[i], line[i + 1], t);
                    if (i == 0 && t < 0.3f) continue; // it starts small
                    var water = map.Terrain.WaterAt(p.X, p.Y);
                    Assert.NotNull(water);
                    Assert.True(water.Value.Level <= before + 0.02f, "uphill");
                    before = water.Value.Level;
                    Assert.True(Vector2.Dot(water.Value.Flow, Vector2.Normalize(line[i + 1] - line[i])) > 0.2f, $"flow at {p}");
                }
            AssertHolds(map.Terrain, -70, -190, 40, -60);
        }
    }

    [Fact]
    public void A_river_joins_a_lake_at_its_level()
    {
        var editor = WithLake(out float level);
        var terrain = editor.Map.Terrain;
        editor.Reshape(WaterShaper.River(terrain, [Middle, new(2, -30), new(-14, -26), new(-26, -40), new(-44, -46)], 6, 1.8f));
        Assert.Equal(level, terrain.WaterAt(Middle.X, Middle.Y)!.Value.Level, 0.0001f);
        for (float x = 18; x > -14; x -= 0.5f)
        {
            float z = x > 2 ? float.Lerp(-30, -20, (x - 2) / 16) : float.Lerp(-26, -30, (x + 14) / 16);
            Assert.True(Depth(terrain, x, z) > 0.2f, $"dry at {x}");
        }
        AssertHolds(terrain, -80, -80, 50, 10);
    }

    [Fact]
    public void Water_can_be_undone_dried_and_saved()
    {
        var editor = WithLake(out float level);
        var terrain = editor.Map.Terrain;
        editor.Reshape(WaterShaper.River(terrain, [Middle, new(2, -30), new(-14, -26), new(-26, -40)], 5, 1));
        string text = WorldFile.Write(editor.Map);
        var loaded = WorldFile.Read(text);
        Assert.Equal(text, WorldFile.Write(loaded));
        Assert.Equal(level, loaded.Terrain.WaterAt(Middle.X, Middle.Y)!.Value.Level, 0.001f);
        Assert.Equal(terrain.WaterAt(-14, -26)!.Value.Flow, loaded.Terrain.WaterAt(-14, -26)!.Value.Flow);

        editor.Stroke(Brush.Dry, Middle, 5, 1, 1 / 60f);
        Assert.Null(terrain.WaterAt(Middle.X, Middle.Y));
        for (int i = 0; i < 3; i++) editor.Undo();
        Assert.Empty(terrain.Edits.Tiles);
        Assert.Throws<InvalidDataException>(() => WorldFile.Read("world a\nw 0 0 5"));
    }

    [Fact]
    public void The_surface_faces_up_and_neighbors_meet()
    {
        var editor = new WorldEditor(new WorldMap());
        var terrain = editor.Map.Terrain;
        editor.Reshape(WaterShaper.Lake(terrain, new(0, 0), 14, 2, WaterShaper.LevelAt(terrain, default)));
        int triangles = 0;
        foreach (var (x, z) in ((int, int)[])[(0, 0), (-1, 0), (0, -1), (-1, -1)])
        {
            var mesh = Waters.Build(terrain, x, z)!;
            triangles += mesh.TriangleCount;
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                Vector3 P(int k) => mesh.Vertices[mesh.Indices[i + k]].Position;
                Assert.True(Vector3.Normalize(Vector3.Cross(P(1) - P(0), P(2) - P(0))).Y > 0.6f); // it lies on the beach, or is level
            }
        }
        Assert.InRange(triangles, 2 * 400 + 16 * 2 * 200, 2 * 1100 + 16 * 2 * 600); // about pi x 14 x 14 cells, those at the shore in 16 parts
        Assert.Null(Waters.Build(terrain, 5, 5));
    }

    [Fact]
    public void Trees_and_grass_keep_out_of_the_water()
    {
        var map = new WorldMap();
        bool Tree(SceneryItem i) => i.Kind < SceneryKind.Rock;
        var tree = map.SceneryIn(2, 1).First(Tree);
        var at = new Vector2(tree.Position.X, tree.Position.Z);
        new WorldEditor(map).Reshape(WaterShaper.Lake(map.Terrain, at, 8, 2, WaterShaper.LevelAt(map.Terrain, at)));
        Assert.DoesNotContain(map.SceneryIn(2, 1), i => i.Cell == tree.Cell);
        Assert.NotEmpty(map.SceneryIn(2, 1));
        var grid = GroundGrid.Around(map.Terrain, at.X, at.Y);
        int index = (((int)at.Y - grid.Z) * GroundGrid.Side + (int)at.X - grid.X) * GroundGrid.Numbers + 1;
        Assert.Equal(255u, grid.Data[index] >> 16 & 255);
    }

    private static readonly Dictionary<string, BakedModel> Models = new() { ["crate"] = Repo.Crate, ["lantern"] = Repo.Lantern };

    internal static GameWorld LakeWorld(out float level)
    {
        var world = new GameWorld(WithLake(out level).Map, Models);
        world.Restart(new Vector2(18, -45));
        return world;
    }

    [Fact]
    public void Wood_floats_and_iron_sinks()
    {
        using var world = LakeWorld(out float level);
        var crate = world.Place(Repo.Crate, 16, -18, above: 3, turn: 0.4f);
        var lantern = world.Place(Repo.Lantern, 20, -20, above: 3);
        bool splash = false;
        for (int i = 0; i < 480; i++)
        {
            world.Advance(default);
            splash |= world.Sounds.Any(s => s.Kind == SoundKind.Splash);
        }
        Assert.True(splash);
        Assert.InRange(crate.Center.Y - level, -0.15f, 0.15f);
        Assert.True(crate.Velocity.Length() < 0.4f && crate.InWater);
        Assert.True(lantern.Center.Y < level - 1.5f);
    }

    [Fact]
    public void A_river_carries_things_along()
    {
        var map = new WorldMap();
        new WorldEditor(map).Reshape(WaterShaper.River(map.Terrain, [new(10, -20), new(-14, -26), new(-26, -40), new(-44, -46), new(-55, -60)], 7, 1.6f));
        using var world = new GameWorld(map, Models);
        var crate = world.Place(Repo.Crate, -20, -33);
        var start = crate.Center;
        for (int i = 0; i < 420; i++) world.Advance(default);
        Assert.True(crate.Center.X < start.X - 5 && crate.Center.Y < start.Y, $"{start} to {crate.Center}");
    }

    [Fact]
    public void The_player_wades_swims_and_climbs_out()
    {
        using var world = LakeWorld(out float level);
        world.Restart(new Vector2(18, -37));
        bool swam = false, waded = false;
        float slowest = 9;
        for (int i = 0; i < 60 * 40 && world.Player.Position.Z < -2; i++)
        {
            world.Advance(new(new Vector3(0, 0, 2.6f)));
            var player = world.Player;
            swam |= player.Swimming;
            waded |= world.Sounds.Any(s => s.Kind == SoundKind.Wade);
            if (i > 60) slowest = MathF.Min(slowest, player.Velocity.Z);
            if (player.Swimming) Assert.InRange(level - player.Position.Y, 0.9f, 1.8f); // the head stays above water
        }
        Assert.True(swam && waded);
        Assert.InRange(slowest, 0.4f, 1.6f);
        Assert.True(world.Player.Position.Z >= -2 && world.Player.Depth == 0, $"stuck at {world.Player.Position}");
    }

    [Fact]
    public void Floating_is_repeatable()
    {
        Vector3 Run()
        {
            using var world = LakeWorld(out _);
            world.Wind = 1.4f;
            var crate = world.Place(Repo.Crate, 16, -18, above: 2, turn: 1);
            for (int i = 0; i < 300; i++) world.Advance(default);
            return crate.Center;
        }
        Assert.Equal(Run(), Run());
    }

    [Theory]
    [InlineData(0.3f), InlineData(1.4f)]
    public void Waves_stay_within_their_size_and_die_out_at_the_shore(float wind)
    {
        for (int i = 0; i < 500; i++)
            Assert.InRange(MathF.Abs(Swell.Height(i * 1.7f, i * 0.9f, 5, i * 0.31f, wind)), 0, Swell.Size(wind));
        Assert.Equal(0, Swell.Height(3, 4, 0, 1, wind));
    }

    [Fact]
    public void Streams_are_heard_nearby_and_lakes_lap_softly()
    {
        var map = WorldFile.Load(Path.Combine(Repo.Root, "content/worlds/valley.world"));
        var rapids = Waters.Loudness(map.Terrain, new(-46, -16, -48));
        var far = Waters.Loudness(map.Terrain, new(90, -8, 60));
        Assert.True(rapids.Stream > 0.6f, $"{rapids}");
        Assert.Equal((0, 0), far);
        Assert.True(Waters.Loudness(map.Terrain, new(-25, -11, -13)).Lake > 0.2f);
    }

    private static readonly Vector2[] SteepLine = [new(4, -152), new(-10, -138), new(-14, -124), new(-28, -114), new(-32, -100)];

    private static WorldMap WithFalls()
    {
        var map = new WorldMap();
        new WorldEditor(map).Reshape(WaterShaper.River(map.Terrain, SteepLine, 5, 1.2f));
        return map;
    }

    private static List<Waterfall> FallsOf(WorldMap map) => Waterfalls.Between(map.Terrain, -80, -200, 60, 20);

    [Fact]
    public void A_river_falls_where_the_land_is_steep()
    {
        var map = WithFalls();
        var falls = FallsOf(map);
        Assert.True(falls.Max(f => f.Height) > 3, "no high fall");
        Assert.All(falls, f => Assert.InRange(f.Height, 0.7f, 14));
        Assert.True(falls.Select(f => MathF.Round(f.Foot.Y)).Distinct().Count() >= 3, "only one ledge");
        // Water lands in a pool, and comes from above.
        var high = falls.MaxBy(f => f.Height);
        var pool = new Vector2(high.Foot.X, high.Foot.Z) + high.Way * 2;
        Assert.True(Depth(map.Terrain, pool.X, pool.Y) > 1, "no plunge pool");
        Assert.True(map.Terrain.WaterAt(high.Foot.X - high.Way.X * 3, high.Foot.Z - high.Way.Y * 3)!.Value.Level > high.Foot.Y + 2);
        AssertHolds(map.Terrain, -70, -190, 40, -60);
    }

    [Fact]
    public void Calm_land_has_no_falls()
    {
        var map = new WorldMap();
        new WorldEditor(map).Reshape(WaterShaper.River(map.Terrain, [new(12, -8), new(-4, 2), new(-16, 6)], 5, 1));
        Assert.Empty(FallsOf(map));
        Assert.Equal(0, Waterfalls.Roar([], default));
    }

    [Fact]
    public void Falls_sweep_things_and_people_down()
    {
        using var world = new GameWorld(WithFalls(), Models);
        world.Restart(new Vector2(-12, -130));
        var crate = world.Place(Repo.Crate, -11, -131);
        var (player, start) = (world.Player.Position, crate.Center);
        for (int i = 0; i < 60 * 15; i++) world.Advance(default);
        Assert.True(crate.Center.Y < start.Y - 5, $"crate {start} to {crate.Center}");
        Assert.True(world.Player.Position.Y < player.Y - 2.5f, $"player {player} to {world.Player.Position}");
    }

    [Fact]
    public void Falls_roar_nearby()
    {
        var falls = FallsOf(WithFalls());
        var foot = falls.MaxBy(f => f.Height).Foot;
        Assert.True(Waterfalls.Roar(falls, foot) > 0.5f);
        Assert.True(Waterfalls.Roar(falls, foot + new Vector3(150, 0, 0)) < 0.1f);
    }

    [Fact]
    public void A_curtain_of_water_lands_in_the_pool_below()
    {
        var map = WithFalls();
        var fall = FallsOf(map).MaxBy(f => f.Height);
        var (x, z) = WorldMap.ChunkOf(fall.Foot.X, fall.Foot.Z);
        var falling = Waters.Build(map.Terrain, x, z)!.Vertices.Where(v => (v.Data >> 32 & 0xFFFF) > 0 && v.Data >> 48 == 1).ToList(); // it has fallen some way
        Assert.NotEmpty(falling);
        Assert.Contains(falling, v => MathF.Abs(v.Position.Y - fall.Foot.Y) < 0.6f && Vector2.Distance(new(v.Position.X, v.Position.Z), new(fall.Foot.X, fall.Foot.Z)) < 4);
        Assert.All(falling, v => Assert.InRange(v.Normal.Length(), 0.99f, 1.01f));
    }

    [Fact]
    public void Stones_lie_along_a_stream_and_leave_the_current_free()
    {
        var map = WithFalls();
        var stones = new List<SceneryItem>();
        for (int z = -4; z <= 3; z++)
            for (int x = -4; x <= 3; x++)
            {
                var here = Rocks.ForChunk(map.Terrain, x, z).ToList();
                Assert.Equal(here, Rocks.ForChunk(map.Terrain, x, z));
                Assert.All(here, s => Assert.Equal((x, z), Scenery.ChunkOf(s.Cell)));
                stones.AddRange(here);
            }
        Assert.Contains(stones, s => s.Kind == SceneryKind.Riverstone);
        Assert.All(stones.Where(s => s.Kind is SceneryKind.Cliff or SceneryKind.Boulder or SceneryKind.Riverstone),
            s => Assert.False(map.Terrain.WaterAt(s.Position.X, s.Position.Z) is { } w && w.Flow.Length() > 1 && w.Level > map.Terrain.Height(s.Position.X, s.Position.Z) + 0.4f));
    }

    [Fact]
    public void Steep_land_becomes_a_rock_wall()
    {
        var map = new WorldMap();
        Assert.Empty(Rocks.ForChunk(map.Terrain, 3, 3));
        var points = new List<GroundPoint>();
        for (int z = 200; z < 250; z++)
            for (int x = 200; x < 250; x++) points.Add(new(x, z, x < 225 ? 0 : 9, 0, 0, Paint.Rock, 0));
        new WorldEditor(map).Reshape([.. points]);
        var walls = Rocks.ForChunk(map.Terrain, 3, 3).Where(s => s.Kind == SceneryKind.Cliff).ToList();
        Assert.True(walls.Count > 4, $"{walls.Count} walls");
        Assert.Contains(walls, w => MathF.Abs(w.Position.X - 225) < 4);
    }
}

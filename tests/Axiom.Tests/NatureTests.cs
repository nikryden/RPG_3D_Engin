using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

public class NatureTests
{
    [Theory]
    [InlineData("pine"), InlineData("birch"), InlineData("oak"), InlineData("shrub")]
    public void Plants_are_well_formed_at_every_level(string name)
    {
        var model = BakedModel.Load(Repo.Model(name));
        Assert.True(model.IsPlant);
        Assert.Equal(4, model.Levels.Count);
        int last = int.MaxValue;
        foreach (var parts in model.Levels)
        {
            int triangles = parts.Sum(p => p.Mesh.TriangleCount);
            Assert.InRange(triangles, 50, last / 2);
            last = triangles;
            foreach (var mesh in parts.Select(p => p.Mesh))
            {
                Assert.All(mesh.Vertices, v => Assert.InRange(v.Normal.Length(), 0.99f, 1.01f));
                Assert.All(mesh.Vertices, v => Assert.True(Vector3.Distance(v.Position, model.Bounds.Center) < model.Bounds.Size.Length() * 0.75f));
                Assert.True(mesh.Indices.Max() < mesh.Vertices.Length);
            }
        }
        // Only the trunk stops you, and its triangles face outwards.
        Assert.InRange(model.Solid.TriangleCount, 20, 1000);
        Assert.True(model.Solid.Volume() > 0);
    }

    [Theory]
    [InlineData("shrub", false), InlineData("pine", true)]
    public void Shrubs_let_you_through_and_trees_do_not(string name, bool stops)
    {
        var map = new WorldMap();
        map.Things[1] = new(name, 0, 0);
        using var world = new GameWorld(map, new Dictionary<string, BakedModel> { [name] = BakedModel.Load(Repo.Model(name), levels: false) });
        world.Restart(new Vector2(0, -2));
        for (int i = 0; i < 90; i++) world.Advance(new(new Vector3(0, 0, 2.5f)));
        Assert.Equal(stops, world.Player.Position.Z < 0.5f);
    }

    [Fact]
    public void The_same_seed_grows_the_same_plant()
    {
        string text = File.ReadAllText(Repo.Model("shrub"));
        Mesh Leaves(string t) => PlantBuilder.Build(ModelParser.Parse(t).Plant!, levels: false).Levels[0][1].Mesh;
        Assert.Equal(Leaves(text).Vertices, Leaves(text).Vertices);
        Assert.NotEqual(Leaves(text).Vertices[0], Leaves(text.Replace("seed=5", "seed=6")).Vertices[0]);
    }

    [Theory]
    [InlineData("plant b l\n  trunk height=2", 3, "leaves or needles")]
    [InlineData("plant b l\n  twigs count=2", 4, "unknown 'twigs'")]
    [InlineData("plant b l\n  branches count=400\n  branches count=400\n  leaves count=9", 3, "too many")]
    public void Mistakes_in_plants_are_reported(string plant, int line, string message)
    {
        var error = Assert.Throws<ModelException>(() => ModelParser.Parse($"material b kind=bark\nmaterial l kind=foliage\n{plant}"));
        Assert.StartsWith($"line {line}:", error.Message);
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void Weather_changes_gradually_and_the_ground_stays_wet_after_rain()
    {
        var weather = Weather.Of(WeatherKind.Sunny);
        for (int i = 0; i < 60; i++) weather = weather.Towards(Weather.Of(WeatherKind.Storm), 0.5f);
        Assert.Equal(Weather.Of(WeatherKind.Storm), weather);
        for (int i = 0; i < 40; i++) weather = weather.Towards(Weather.Of(WeatherKind.Sunny), 0.5f);
        Assert.Equal(0, weather.Rain);
        Assert.InRange(weather.Wet, 0.5f, 0.95f);
        var noon = Daylight.At(12);
        Assert.True(Weather.Of(WeatherKind.Storm).Dim(noon).LightColor.Length() < noon.LightColor.Length() * 0.3f);
    }

    [Fact]
    public void Grass_stands_on_the_edited_ground()
    {
        var map = new WorldMap();
        var editor = new WorldEditor(map);
        for (int i = 0; i < 60; i++)
        {
            editor.Stroke(Brush.Raise, new(-9, 4), 6, 1, 1 / 60f);
            editor.Stroke(Brush.Paint, new(-9, 4), 6, 2, 1 / 60f, paint: Paint.Mud);
        }
        var grid = GroundGrid.Around(map.Terrain, 3.4f, -7.9f);
        int at = ((4 - grid.Z) * GroundGrid.Side - 9 - grid.X) * GroundGrid.Numbers;
        Assert.Equal(map.Terrain.Height(-9, 4), BitConverter.UInt32BitsToSingle(grid.Data[at]));
        Assert.Equal(255u, grid.Data[at + 1]); // fully bare, no meadow
        Assert.True(grid.Away(3, -8) < 2);
    }

    [Fact]
    public void Mud_and_weather_survive_saving()
    {
        var map = new WorldMap { Weather = WeatherKind.Snow };
        var editor = new WorldEditor(map);
        for (int i = 0; i < 30; i++) editor.Stroke(Brush.Paint, new(5, 5), 3, 2, 1 / 60f, paint: Paint.Mud);
        var loaded = WorldFile.Read(WorldFile.Write(map));
        Assert.Equal(WeatherKind.Snow, loaded.Weather);
        Assert.True(loaded.Terrain.Edits.PaintAt(5, 5) >> 32 > 200);
        Assert.Equal(map.Terrain.Edits.PaintAt(5, 5), loaded.Terrain.Edits.PaintAt(5, 5));
    }
}

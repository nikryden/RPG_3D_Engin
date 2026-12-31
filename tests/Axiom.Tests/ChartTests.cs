using System.Numerics;
using Axiom.Core.Charts;
using Axiom.Core.Imaging;
using Axiom.Core.World;
using Xunit;

namespace Axiom.Tests;

public class ChartTests
{
    private static Image Draw(WorldMap map, ChartArea area, ChartStyle style, int height = 360) => Chart.Prepare(map, area, height, style)();

    private static Vector3 Around(Image picture, Vector2 on)
    {
        var sum = Vector3.Zero;
        int x = (int)(on.X * picture.Width), y = (int)(on.Y * picture.Height);
        for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
                for (int c = 0; c < 3; c++) sum[c] += picture.Rgba[((y + j) * picture.Width + x + i) * 4 + c] / 9f;
        return sum;
    }

    [Theory]
    [InlineData(ChartStyle.Parchment)]
    [InlineData(ChartStyle.Survey)]
    public void Water_is_where_the_world_has_it(ChartStyle style)
    {
        var map = VillageTests.Valley();
        map.Names.Clear();
        var area = ChartArea.Of(map);
        var picture = Draw(map, area, style);
        // The middle of the lake has more blue than the meadow, which is the color of paper.
        Vector2 lake = new(-54, -82), meadow = new(40, 40);
        Assert.True(map.Terrain.WaterAt(lake.X, lake.Y) is { } w && w.Level > map.Terrain.Height(lake.X, lake.Y) + 0.5f);
        Vector3 water = Around(picture, area.On(lake)), land = Around(picture, area.On(meadow));
        Assert.True(water.Z / water.X > land.Z / land.X + 0.08f, $"{water} against {land}");
    }

    [Fact]
    public void The_same_world_gives_the_same_map_and_a_changed_one_another()
    {
        var map = VillageTests.Valley();
        var area = ChartArea.Of(map);
        var first = Draw(map, area, ChartStyle.Parchment);
        Assert.Equal(first.Rgba, Draw(map, area, ChartStyle.Parchment).Rgba);
        // North is up: a lake east of the village changes the right side only.
        var editor = new WorldEditor(map);
        editor.Reshape(WaterShaper.Lake(map.Terrain, new(75, 0), 9, 2, WaterShaper.LevelAt(map.Terrain, new(75, 0))));
        var second = Draw(map, area, ChartStyle.Survey);
        var before = Draw(VillageTests.Valley(), area, ChartStyle.Survey);
        Assert.True(Vector3.Distance(Around(second, area.On(new(75, 0))), Around(before, area.On(new(75, 0)))) > 15);
        Assert.True(Vector3.Distance(Around(second, area.On(new(-54, -82))), Around(before, area.On(new(-54, -82)))) < 2);
    }

    [Fact]
    public void A_whole_land_shows_its_castles_and_forests()
    {
        static WorldMap Land(bool castle)
        {
            var map = WorldFile.Read("land sheet -1000 -1000 1000 1000\nland wood 1 0.5 200 -800 800 -800 800 -200 200 -200\nland road earth 4 -800 600 800 600");
            if (castle) (map.Things[1], map.Things[2]) = (new("castle/hall", -500, 0), new("castle/gate", -500, 20));
            return map;
        }
        var area = ChartArea.Of(Land(false));
        Assert.Equal(2000, area.High);
        Image with = Draw(Land(true), area, ChartStyle.Parchment, 500), without = Draw(Land(false), area, ChartStyle.Parchment, 500);
        Assert.True(Vector3.Distance(Around(with, area.On(new(-500, -20))), Around(without, area.On(new(-500, -20)))) > 15);
        // Ink in the forest and none in the meadow opposite.
        int Dark(Vector2 low, Vector2 high)
        {
            int count = 0;
            for (float z = low.Y; z < high.Y; z += 8)
                for (float x = low.X; x < high.X; x += 8) if (Around(without, area.On(new(x, z))).X < 120) count++;
            return count;
        }
        Assert.True(Dark(new(260, -740), new(740, -260)) > 5 * Dark(new(-740, 100), new(-260, 560)) + 40);
    }

    [Fact]
    public void A_place_is_found_again_on_the_sheet()
    {
        var area = new ChartArea(new(12, -40), 176, 200);
        Assert.Equal(new Vector2(0.5f), area.On(new(12, -40)));
        Assert.Equal(Vector2.Zero, area.On(new(12 - 88, -140))); // northwest is the upper left
        var place = area.From(area.On(new(33.3f, 7.7f)));
        Assert.Equal(33.3f, place.X, 0.01f);
        Assert.Equal(7.7f, place.Y, 0.01f);
    }

    [Fact]
    public void The_map_holds_everything_that_was_built_and_an_empty_world_has_one_too()
    {
        var map = VillageTests.Valley();
        var area = ChartArea.Of(map);
        Assert.All(map.Things.Values, t => Assert.True(area.On(new(t.X, t.Z)) is { X: > 0.05f and < 0.95f, Y: > 0.05f and < 0.95f }));
        var empty = new WorldMap();
        Assert.True(Draw(empty, ChartArea.Of(empty), ChartStyle.Parchment, 220).Width > 100);
        Assert.True(Draw(empty, new(Vector2.Zero, 4000, 4000), ChartStyle.Survey, 220).Width > 100);
    }

    [Fact]
    public void Names_are_kept_in_the_file_and_can_be_undone()
    {
        var map = new WorldMap();
        var editor = new WorldEditor(map);
        int id = editor.AddName(new("Old Firs", 3.5f, -12, NameKind.Wood, 20));
        int version = editor.Version;
        editor.SetName(id, map.Names[id] with { Text = "Björkö å dal" });
        Assert.NotEqual(version, editor.Version);
        Assert.Equal(map.Names.Values, WorldFile.Read(WorldFile.Write(map)).Names.Values);
        editor.Undo();
        Assert.Equal("Old Firs", map.Names[id].Text);
        editor.Undo();
        Assert.Empty(map.Names);
        editor.Redo();
        Assert.Equal(NameKind.Wood, map.Names[id].Kind);
        Assert.Throws<InvalidDataException>(() => WorldFile.Read("name lake at 1 2 turn 0 Mere"));
        Assert.Throws<InvalidDataException>(() => WorldFile.Read("name water at 1 2 turn 0"));
    }

    [Fact]
    public void Every_letter_can_be_drawn()
    {
        foreach (char c in "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZåäöÅÄÖéü0123456789-'.&")
            Assert.NotEmpty(Letters.Lay(c.ToString(), Vector2.Zero, 20));
        // Unknown signs are left out, and do not stop the map.
        Assert.Empty(Letters.Lay("?!", Vector2.Zero, 20));
    }
}

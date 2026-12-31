using System.Numerics;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>Every lake and stream can be as muddy as wanted, and lilies float on the calm ones.</summary>
public class MudTests
{
    private static readonly Vector2 Lake = new(-13.5f, -6), Stream = new(20, -37);

    [Fact]
    public void AStreamIsMuddiedWithoutTheLakeItRunsInto()
    {
        var editor = new WorldEditor(VillageTests.Valley());
        var map = editor.Map;
        var stream = WaterBody.At(map.Terrain.Edits, Stream)!;
        Assert.True(stream.Flows);
        Assert.InRange(stream.Points.Count, 300, 5000);
        Assert.False(WaterBody.At(map.Terrain.Edits, Lake)!.Flows);

        editor.Muddy(stream, 0.9f);
        Assert.Equal(0.9f, map.MudAt(Stream.X, Stream.Y), 0.01f);
        Assert.Equal(map.Mud, map.MudAt(Lake.X, Lake.Y));
        Assert.Equal(stream.Points.Count, map.Terrain.Edits.Tiles.Sum(t => t.Value.Mud.Count(m => m != 0)));

        // It is kept in the file, and can be undone.
        var again = WorldFile.Read(WorldFile.Write(map));
        Assert.Equal(map.MudAt(Stream.X, Stream.Y), again.MudAt(Stream.X, Stream.Y));
        Assert.Equal(map.Mud, again.MudAt(Lake.X, Lake.Y));
        editor.Muddy(stream, null);
        Assert.Null(map.Terrain.Edits.MudAt((int)Stream.X, (int)Stream.Y));
        editor.Undo();
        editor.Undo();
        Assert.Equal(map.Mud, map.MudAt(Stream.X, Stream.Y));
    }

    [Fact]
    public void LiliesFloatSideBySide()
    {
        var terrain = VillageTests.Valley().Terrain;
        var lilies = new List<Lily>();
        for (int i = 0; i < 25; i++) lilies.AddRange(Lilies.In(terrain, -48 + i % 5 * 12, -36 + i / 5 * 12, 12));
        Assert.True(lilies.Count(l => !l.Flower) > 60, $"{lilies.Count} lilies");
        Assert.Contains(lilies, l => l.Flower);
        var pads = lilies.Where(l => !l.Flower).ToList();
        Assert.True(pads.Max(l => l.Scale) > 2.5f * pads.Min(l => l.Scale));
        for (float time = 0; time < 60; time += 7.3f)
            for (int i = 0; i < pads.Count; i++)
            {
                var (place, _, up) = pads[i].At(time, 0.6f);
                Assert.True(new Vector2(place.X - pads[i].Position.X, place.Z - pads[i].Position.Z).Length() < 0.14f);
                Assert.True(up.Y > 0.99f);
                // It lies as high as the waves are drawn.
                Assert.Equal(pads[i].Position.Y + Swell.Height(place.X, place.Z, pads[i].Depth, time, 0.6f), place.Y, 0.001f);
                for (int j = 0; j < i; j++)
                {
                    var other = pads[j].At(time, 0.6f).Place;
                    Assert.True(new Vector2(place.X - other.X, place.Z - other.Z).Length() > 0.93f * Lilies.Radius * (pads[i].Scale + pads[j].Scale));
                }
            }
    }

    [Fact]
    public void TheMeshSaysHowMuchMuddierWaterIs()
    {
        var editor = new WorldEditor(VillageTests.Valley());
        var terrain = editor.Map.Terrain;
        Assert.All(Waters.Build(terrain, -1, -1, 0.3f)!.Vertices, v => Assert.Equal(1, v.Normal.Length(), 0.001f));
        editor.Muddy(WaterBody.At(terrain.Edits, Stream)!, 0.8f);
        var lengths = Waters.Build(terrain, -1, -1, 0.3f)!.Vertices.Select(v => v.Normal.Length()).ToList();
        Assert.Equal(1.25f, lengths.Max(), 0.005f); // half of the difference more
        Assert.InRange(lengths.Min(), 0.995f, 1.005f);
    }
}

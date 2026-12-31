using System.Numerics;
using Axiom.Core;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Xunit;

/// <summary>Leaves and blossoms that grow over things, curved roofs, smoke, and cobbled roads.</summary>
public class GardenTests
{
    private const string Materials = "material l kind=foliage\nmaterial p kind=petal\nmaterial b kind=bark\nmaterial s kind=straw\n";
    private static BakedModel Bake(string text, bool levels = false) => new(ModelParser.Parse(Materials + text), levels);
    private static IEnumerable<Vector3> Places(BakedModel m) => m.Levels[0].SelectMany(p => p.Mesh.Vertices).Select(v => v.Position);

    [Theory]
    [InlineData("grow g l density=100", 5)] // no form
    [InlineData("grow g q density=100\n  sphere 1", 5)]
    [InlineData("grow g l petal=5\n  sphere 1", 5)]
    [InlineData("bloom g p shape=cube\n  sphere 1", 5)]
    [InlineData("smoke 1 2", 5)]
    [InlineData("part r s\n  thatch 5 3 4", 6)]
    [InlineData("part r s\n  sag 0.3\n    sphere 1", 6)]
    [InlineData("plant b l\n  trunk height=1 radius=0.01\n  branches count=3 length=0.1\n  leaves count=1 length=0.1 width=0.1\n  blossoms p around", 9)]
    public void MistakesNameTheirLine(string text, int line)
    {
        var error = Assert.Throws<ModelException>(() => ModelParser.Parse(Materials + text));
        Assert.Contains($"line {line}", error.Message);
    }

    [Fact]
    public void GrowthStaysOnItsFormAndWithinItsLimits()
    {
        var ivy = Bake("grow g l density=900 length=0.05 depth=0.1\n  box 4 3 0.4\n  sphere 0.8 at 1 0 0.2");
        var places = Places(ivy).ToList();
        Assert.True(places.Count > 1000);
        foreach (var p in places)
        {
            Assert.InRange((p - new Vector3(1, 0, 0.2f)).Length(), 0, 1.15f);
            Assert.InRange(MathF.Abs(p.Z), 0.05f, 0.42f);
        }
        Assert.False(ivy.Blocks);
    }

    [Fact]
    public void GrowthIsTheSameEveryTimeAndThinsOutFarAway()
    {
        const string text = "grow g l density=700 cover=0.6 seed=4\n  sphere 0.8\nbloom f p density=300 shape=rose seed=5\n  sphere 0.8";
        BakedModel a = Bake(text, levels: true), b = Bake(text, levels: true);
        Assert.Equal(Places(a), Places(b));
        Assert.NotEqual(Places(a), Places(Bake(text.Replace("seed=4", "seed=6"))));
        var sizes = a.Levels.Select(l => l.Sum(p => p.Mesh.TriangleCount)).ToList();
        Assert.Equal(3, sizes.Count);
        Assert.True(sizes[1] < sizes[0] / 4 && sizes[2] < sizes[1] / 3, string.Join(", ", sizes));
        foreach (var p in Places(a)) Assert.True(Vector3.Min(p, a.Bounds.Min) == a.Bounds.Min && Vector3.Max(p, a.Bounds.Max) == a.Bounds.Max, "every leaf lies within the bounds");
    }

    [Fact]
    public void CoverIsTheShareThatGrows()
    {
        int Leaves(string cover) => Places(Bake($"grow g l density=600 patch=0.3 cover={cover}\n  sphere 1.5")).Count();
        float half = Leaves("0.5") / (float)Leaves("1");
        Assert.InRange(half, 0.3f, 0.7f);
    }

    [Fact]
    public void BlossomsStandWhereTheRecipeSays()
    {
        const string plant = "plant b l seed=2\n  trunk count=5 height=1 radius=0.006 spread=0.1 lean=0.1\n  branches count=4 from=0.1 to=0.3 length=0.05\n  leaves count=2 length=0.05 width=0.02\n";
        var bells = Bake(plant + "  blossoms p along shape=bell count=20 size=0.04 from=0.5");
        var globes = Bake(plant + "  blossoms p tips shape=star count=60 size=0.03 spread=0.05");
        static IEnumerable<float> Heights(BakedModel m) => m.Levels[0].Where(p => p.Material.Kind == MaterialKind.Petal).SelectMany(p => p.Mesh.Vertices).Select(v => v.Position.Y);
        Assert.InRange(Heights(bells).Min(), 0.25f, 0.6f);
        Assert.InRange(Heights(globes).Min(), 0.65f, 1f);
        Assert.Equal(MaterialKind.Petal, bells.Levels[0][^1].Material.Kind);
    }

    [Fact]
    public void AThatchedRoofSagsInTheMiddleAndCurvesOutBelow()
    {
        SdfNode Roof(string text) => ModelParser.Parse(Materials + "part r s\n" + text).Parts[0].Shape;
        var straight = Roof("  thatch 6 3 5 0.4 1");
        var sagging = Roof("  sag 0.4 6\n    thatch 6 3 5 0.4 1");
        static float Top(SdfNode shape, float x)
        {
            float y = 8;
            while (shape.Distance(new(x, y, 0)) > 0) y -= 0.01f;
            return y;
        }
        Assert.InRange(Top(straight, 0) - Top(straight, 2.8f), -0.05f, 0.05f);
        Assert.InRange(Top(sagging, 2.8f) - Top(sagging, 0), 0.25f, 0.45f);
    }

    [Fact]
    public void SmokeKeepsItsPlace() => Assert.Equal([new Vector3(1, 7, -2)], Bake("smoke 1 7 -2\npart r s\n  sphere 0.5").Smokes);

    [Fact]
    public void CropsStandInARow()
    {
        var crop = Bake("plant b l seed=3\n  trunk count=40 row=2 height=1 radius=0.003 spread=0.1 lean=0\n  leaves count=2 length=0.02 width=0.01\n  blossoms p tips shape=ear count=1 size=0.1", levels: true);
        var size = crop.Bounds.Size;
        Assert.InRange(size.X, 1.8f, 2.3f);
        Assert.InRange(size.Z, 0.12f, 0.5f);
        Assert.False(crop.Blocks);
        // Nowhere a gap: every fifth of the row has its share of the ears.
        var ears = crop.Levels[0].Single(p => p.Material.Kind == MaterialKind.Petal).Mesh.Vertices;
        for (int i = 0; i < 5; i++) Assert.InRange(ears.Count(v => (int)Math.Clamp((v.Position.X + 1) / 0.4f, 0, 4) == i) / (float)ears.Length, 0.1f, 0.3f);
        Assert.All(ears, v => Assert.InRange(v.Position.Y, 0.4f, 1.2f));
    }

    [Fact]
    public void AFewBigBlossomsStayFarAway()
    {
        var cabbages = Bake("plant b l\n  trunk count=5 row=2 height=0.2 radius=0.02\n  leaves count=9 length=0.2 width=0.2\n  blossoms p tips shape=rose count=1 size=0.36", levels: true);
        Mesh Heads(int level) => cabbages.Levels[level].Single(p => p.Material.Kind == MaterialKind.Petal).Mesh;
        Assert.Equal(Heads(0).TriangleCount, Heads(1).TriangleCount);
        Assert.InRange(Heads(3).Vertices.Max(v => v.Position.X) - Heads(3).Vertices.Min(v => v.Position.X), 1.5f, 2.5f);
    }

    [Fact]
    public void CobblesAreSavedAndReachTheGround()
    {
        var map = new WorldMap();
        var editor = new WorldEditor(map);
        for (int i = 0; i < 40; i++) editor.Stroke(Brush.Paint, new(5, 5), 3, 2, 1 / 60f, paint: Paint.Cobble);
        ulong before = map.Terrain.Edits.PaintAt(5, 5);
        Assert.True((before >> 40 & 255) > 200, $"{before:x}");
        Assert.Equal(before, WorldFile.Read(WorldFile.Write(map)).Terrain.Edits.PaintAt(5, 5));
        // Byte 5 of a vertex is for the water nearby, so cobble comes after it.
        var corner = map.Terrain.BuildChunk(0, 0, 1, skirt: false).Vertices.MinBy(v => Vector2.Distance(new(v.Position.X, v.Position.Z), new(5, 5)));
        Assert.Equal(before >> 40 & 255, corner.Data >> 48 & 255);
    }

    [Fact]
    public void APloughedFieldIsSavedAndNoGrassGrowsOnIt()
    {
        var map = new WorldMap();
        var editor = new WorldEditor(map);
        for (int i = 0; i < 40; i++) editor.Stroke(Brush.Paint, new(5, 5), 3, 2, 1 / 60f, paint: Paint.Field);
        ulong paint = WorldFile.Read(WorldFile.Write(map)).Terrain.Edits.PaintAt(5, 5);
        Assert.True((paint >> 48 & 255) > 200, $"{paint:x}");
        var corner = map.Terrain.BuildChunk(0, 0, 1, skirt: false).Vertices.MinBy(v => Vector2.Distance(new(v.Position.X, v.Position.Z), new(5, 5)));
        Assert.Equal(paint >> 48 & 255, corner.Data >> 56);
        var grid = GroundGrid.Around(map.Terrain, 5, 5);
        Assert.True((grid.Data[((5 - grid.Z) * GroundGrid.Side + 5 - grid.X) * GroundGrid.Numbers + 1] & 255) > 200);
    }
}

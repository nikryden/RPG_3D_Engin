using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

public class HouseTests
{
    private static SdfNode Shape(string text) => ModelParser.Parse("material m kind=wood\npart p m\n" + text).Parts[0].Shape;

    [Fact]
    public void DoorsOpenForPeopleAndFallShut()
    {
        var map = new WorldMap();
        int id = map.Things.Count;
        map.Things[id] = new Thing("oak-door", 0, 0, 0);
        var doors = new Doors();
        doors.Restart(map);
        var near = new Vector3(0.5f, map.Terrain.Height(0.5f, 1), 1);
        void Steps(int count, params Vector3[] people) { for (int i = 0; i < count; i++) doors.Advance(people); }
        Steps(30, near with { Z = 8 });
        Assert.Equal(0, doors.Angle(id));
        Steps(45, near);
        Assert.InRange(doors.Angle(id), 1.2f, 1.95f);
        int bangs = 0;
        for (int i = 0; i < 240; i++) { doors.Advance([near with { Z = 8 }]); bangs += doors.Sounds.Count; }
        Assert.Equal(0, doors.Angle(id));
        Assert.Equal(1, bangs);
    }

    [Theory]
    [InlineData("  box 0.2 3 0.2 at 0 1.5 0", 0, 1, 0)]
    [InlineData("  box 0.2 3 0.2 at 0 1.5 0 rot 0 0 90", 1, 0, 0)]
    [InlineData("  ring 4\n    box 2 0.2 0.2 at 1.5 1 0 rot 0 0 0", 1, 0, 0)]
    [InlineData("  crooked 0.05 1\n    boards 2 1 0.05 0.2 rot 0 90 0", 0, 0, 1)]
    public void WoodKnowsWhichWayItGrew(string text, float x, float y, float z)
    {
        var shape = Shape(text);
        var along = shape.GrainAt(new Vector3(x, y, z) * 0.9f).Along;
        Assert.True(MathF.Abs(Vector3.Dot(along, new(x, y, z))) > 0.99f, along.ToString());
    }

    [Fact]
    public void BoardsAndStonesDifferFromEachOther()
    {
        var boards = Shape("  boards 2 1 0.05 0.2");
        Assert.True(Enumerable.Range(0, 5).Select(i => boards.GrainAt(new(0, -0.4f + i * 0.2f, 0)).Own).Distinct().Count() == 5);
        var stones = Shape("  fieldstone 0.4 0.06\n    box 4 2 0.5");
        Assert.True(Enumerable.Range(0, 12).Select(i => stones.GrainAt(new(-1.9f + i * 0.33f, 0, 0.25f)).Own).Distinct().Count() > 6);
        // They bulge out by the depth at most.
        for (int i = 0; i < 200; i++) Assert.InRange(stones.Distance(new(-1.8f + i * 0.018f, 0.1f, 0.25f)), -0.0601f, 0.0001f);
    }

    [Fact]
    public void ATriangleBelongsToOnePiece()
    {
        var model = new BakedModel(ModelParser.Parse("material m kind=wood\npart p m cell=0.05\n  union\n    box 2 0.2 0.2\n    box 0.2 2 0.2"), levels: false);
        var mesh = model.Levels[0][0].Mesh;
        for (int i = 0; i < mesh.Indices.Length; i += 3)
            Assert.Single(Enumerable.Range(i, 3).Select(k => mesh.Vertices[mesh.Indices[k]].Data & 0xffffffff).Distinct());
        Assert.Equal(2, mesh.Vertices.Select(v => v.Data & 0xffffffff).Distinct().Count());
    }

    [Fact]
    public void ARoofSwoopsUpAtItsEnds()
    {
        var roof = Shape("  swoop 0.8 10 1 4\n    thatch 10 4 6 0.4 1.2");
        float Top(float x) { float y = 8; while (roof.Distance(new(x, y, 0)) > 0) y -= 0.01f; return y; }
        Assert.True(Top(4.7f) > Top(0) + 0.5f);
        Assert.Equal(Top(-4), Top(4), 2);
    }

    [Fact]
    public void AModelCanUseOthers()
    {
        string folder = Directory.CreateTempSubdirectory("axiom").FullName;
        File.WriteAllText(Path.Combine(folder, "leg.sdf"), "model leg\nmaterial w kind=wood\npart legs w cell=0.03\n  box 0.1 1 0.1 at 0 0.5 0");
        string stool = Path.Combine(folder, "stool.sdf");
        File.WriteAllText(stool, "model stool\nuse leg at 1 0 0\nuse leg at -1 0 0 rot 0 45 0");
        var model = ModelParser.Load(stool);
        Assert.Single(model.Parts);
        Assert.True(model.Parts[0].Shape.Distance(new(1, 0.5f, 0)) < 0 && model.Parts[0].Shape.Distance(new(-1, 0.5f, 0)) < 0 && model.Parts[0].Shape.Distance(new(0, 0.5f, 0)) > 0);
        Assert.Single(ModelParser.UsedBy(stool));

        // The finished model on disk is the same, and a change of the leg makes a new one.
        string kept = Path.Combine(folder, "kept");
        var made = BakedModel.Load(stool, kept);
        var read = BakedModel.Load(stool, kept);
        Assert.Equal(made.Levels[0][0].Mesh.Vertices, read.Levels[0][0].Mesh.Vertices);
        Assert.Equal((made.Bounds, made.Mass, made.Levels[0][0].Material, made.Room), (read.Bounds, read.Mass, read.Levels[0][0].Material, read.Room));
        File.WriteAllText(Path.Combine(folder, "leg.sdf"), "model leg\nmaterial w kind=wood\npart legs w cell=0.03\n  box 0.1 2 0.1 at 0 1 0");
        Assert.True(BakedModel.Load(stool, kept).Bounds.Max.Y > 1.9f);
        Assert.Single(Directory.GetFiles(kept));
        File.WriteAllText(Path.Combine(folder, "leg.sdf"), "model leg\nuse leg");
        Assert.Throws<ModelException>(() => ModelParser.Load(stool));
        Directory.Delete(folder, true);
    }
}

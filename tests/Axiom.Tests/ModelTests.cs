using System.IO.Compression;
using System.Numerics;
using Axiom.Core;
using Axiom.Core.Imaging;
using Axiom.Core.Sdf;
using Xunit;

public class ModelTests
{
    [Theory]
    [InlineData("part p nope\n  sphere 1", 1, "not defined")]
    [InlineData("material m\npart p m\n  spere 1", 3, "unknown shape")]
    [InlineData("material m\npart p m\n  box 1 1", 3, "missing")]
    [InlineData("material m\npart p m\n  sphere x", 3, "expected a number")]
    [InlineData("material m\npart p m\n  sphere -1", 3, "above 0")]
    [InlineData("material m\npart p m\n  sphere 1 up 2", 3, "unexpected 'up'")]
    [InlineData("material m\npart p m\n  union\n  sphere 1", 3, "needs indented shapes")]
    [InlineData("material m\npart p m\n    sphere 1\n  sphere 1", 4, "indent")]
    [InlineData("material m color=red", 1, "color")]
    [InlineData("material m kind=custard", 1, "unknown kind")]
    public void Mistakes_are_reported_with_their_line(string text, int line, string message)
    {
        var error = Assert.Throws<ModelException>(() => ModelParser.Parse(text));
        Assert.StartsWith($"line {line}:", error.Message);
        Assert.Contains(message, error.Message);
    }

    [Fact]
    public void Placement_turns_around_x_then_y_then_z()
    {
        var shape = ModelParser.Parse("material m\npart p m\n  sphere 0.1 at 1 2 3 rot 90 0 90").Parts[0].Shape;
        Assert.Equal(-0.1f, shape.Distance(new(1, 2, 3)), 4);
        // The bar points along Y. X turns it to Z, and Z leaves it there.
        var bar = ModelParser.Parse("material m\npart p m\n  capsule 0.1 2 rot 90 0 90").Parts[0].Shape;
        Assert.True(bar.Distance(new(0, 0, 0.8f)) < 0);
        Assert.True(bar.Distance(new(0.8f, 0, 0)) > 0);
    }

    public static TheoryData<string> AllModels => [.. Directory.GetFiles(
            Path.GetDirectoryName(Repo.Model("lantern"))!, "*.sdf", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(Path.GetDirectoryName(Repo.Model("lantern"))!, f)[..^4])];

    [Theory, MemberData(nameof(AllModels))]
    public void Surfaces_stay_inside_their_bounds(string name)
    {
        var model = ModelParser.Load(Repo.Model(name));
        foreach (var part in model.Parts)
        {
            var b = part.Shape.Bounds.Grow(0.0001f);
            for (int i = 0; i < 1500; i++)
            {
                // Points on the faces of the box must be outside the shape.
                var random = new Random(i);
                float[] t = [random.NextSingle(), random.NextSingle(), random.NextSingle()];
                t[i % 3] = i % 2;
                Assert.True(part.Shape.Distance(b.Min + b.Size * new Vector3(t[0], t[1], t[2])) >= 0, part.Name);
            }
        }
    }

    [Theory]
    [InlineData(0.6f, 0.35f, 1f)]
    [InlineData(0f, 1.4f, 1.78f)]
    public void Framed_box_is_fully_in_view(float yaw, float pitch, float aspect)
    {
        var box = new Bounds(new(-1, 0, -2), new(3, 1, 2));
        var camera = new OrbitCamera { Yaw = yaw, Pitch = pitch };
        camera.Frame(box, aspect);
        float widest = 0;
        for (int i = 0; i < 8; i++)
        {
            var corner = box.Min + box.Size * new Vector3(i & 1, i >> 1 & 1, i >> 2);
            var clip = Vector4.Transform(new Vector4(corner, 1), camera.ViewProjection(aspect));
            Assert.InRange(clip.Z / clip.W, 0, 1);
            widest = MathF.Max(widest, MathF.Max(MathF.Abs(clip.X), MathF.Abs(clip.Y)) / clip.W);
        }
        Assert.InRange(widest, 0.85f, 1f);
    }

    [Fact]
    public void Png_holds_the_pixels()
    {
        byte[] pixels = [255, 0, 0, 255, 0, 255, 0, 255];
        using var stream = new MemoryStream();
        new Image(2, 1, pixels).WritePng(stream);
        var png = stream.ToArray();
        // Signature 8, IHDR chunk 25, then the IDAT length and type.
        int length = png[33] << 24 | png[34] << 16 | png[35] << 8 | png[36];
        using var zlib = new ZLibStream(new MemoryStream(png, 41, length), CompressionMode.Decompress);
        var row = new byte[9];
        zlib.ReadExactly(row);
        Assert.Equal(pixels, row[1..]);
        // The CRC of an empty IEND chunk is a known constant.
        Assert.Equal([0xAE, 0x42, 0x60, 0x82], png[^4..]);
    }
}

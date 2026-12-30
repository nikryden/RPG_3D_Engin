using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Xunit;

public class MesherTests
{
    public static TheoryData<string, double> Shapes => new()
    {
        // A shape, and its exact volume.
        { "sphere 0.5", 4.0 / 3 * Math.PI * 0.125 },
        { "box 1 0.6 0.4", 0.24 },
        { "cylinder 0.3 0.8", Math.PI * 0.09 * 0.8 },
        { "capsule 0.2 1", Math.PI * 0.04 * 0.6 + 4.0 / 3 * Math.PI * 0.008 },
        { "torus 0.5 0.12", 2 * Math.PI * Math.PI * 0.5 * 0.0144 },
        { "cone 0.4 0.1 0.7", Math.PI * 0.7 / 3 * (0.16 + 0.04 + 0.01) },
        { "prism 6 0.4 0.5", 6 * 0.16 * Math.Tan(Math.PI / 6) * 0.5 },
        { "box 1 0.6 0.4 at 3 -2 5 rot 20 40 60 scale 0.5", 0.24 / 8 },
        { "subtract\n    box 1 1 1\n    box 0.5 0.5 2", 0.75 },
        { "ring 4\n    box 0.2 0.2 0.2 at 0.6 0 0", 4 * 0.008 },
        { "shell 0.1\n    sphere 0.5", 4.0 / 3 * Math.PI * (Math.Pow(0.55, 3) - Math.Pow(0.45, 3)) },
    };

    [Theory, MemberData(nameof(Shapes))]
    public void Mesh_is_closed_faces_outward_and_has_the_right_volume(string shape, double volume)
    {
        var mesh = Build(shape, 0.025f);
        Assert.True(IsClosed(mesh));
        Assert.InRange(Volume(mesh) / volume, 0.985, 1.015);
    }

    [Fact]
    public void Box_corners_stay_sharp()
    {
        var mesh = Build("box 1 0.6 0.4", 0.05f);
        var corner = new Vector3(0.5f, 0.3f, 0.2f);
        Assert.InRange(mesh.Vertices.Min(v => Vector3.Distance(v.Position, corner)), 0, 0.001f);
        // Every normal points straight along one axis: no smeared shading at the edges.
        Assert.All(mesh.Vertices, v => Assert.InRange(
            MathF.Max(MathF.Abs(v.Normal.X), MathF.Max(MathF.Abs(v.Normal.Y), MathF.Abs(v.Normal.Z))), 0.999f, 1.001f));
    }

    [Fact]
    public void Thin_rims_are_shaded_from_the_side_they_face()
    {
        var mesh = Build("cone 0.040 0.012 0.018", 0.004f);
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vertex a = mesh.Vertices[mesh.Indices[i]], b = mesh.Vertices[mesh.Indices[i + 1]], c = mesh.Vertices[mesh.Indices[i + 2]];
            var facing = Vector3.Normalize(Vector3.Cross(b.Position - a.Position, c.Position - a.Position));
            Assert.All([a, b, c], v => Assert.True(Vector3.Dot(v.Normal, facing) > 0.45f));
        }
    }

    [Fact]
    public void Rough_and_blended_shapes_are_closed()
    {
        Assert.True(IsClosed(Build("rough 0.03 6\n    sphere 0.5", 0.02f)));
        Assert.True(IsClosed(Build("smooth 0.1\n    sphere 0.3\n    box 0.8 0.2 0.2", 0.02f)));
    }

    [Fact]
    public void Same_input_gives_the_same_mesh()
    {
        Mesh a = Build("rough 0.03 6\n    sphere 0.5", 0.03f), b = Build("rough 0.03 6\n    sphere 0.5", 0.03f);
        Assert.Equal(a.Vertices, b.Vertices);
        Assert.Equal(a.Indices, b.Indices);
    }

    [Fact]
    public void Too_fine_detail_is_refused() =>
        Assert.Throws<InvalidOperationException>(() => Build("box 100 100 100", 0.01f));

    private static Mesh Build(string shape, float cell) =>
        Mesher.Build(ModelParser.Parse($"material m\npart p m\n  {shape}").Parts[0].Shape, cell);

    /// <summary>In a closed surface every edge is walked equally often in both directions.</summary>
    private static bool IsClosed(Mesh mesh)
    {
        var edges = new Dictionary<(Vector3, Vector3), int>();
        for (int i = 0; i < mesh.Indices.Length; i++)
        {
            int next = i % 3 == 2 ? i - 2 : i + 1;
            Vector3 a = mesh.Vertices[mesh.Indices[i]].Position, b = mesh.Vertices[mesh.Indices[next]].Position;
            edges[(a, b)] = edges.GetValueOrDefault((a, b)) + 1;
            edges[(b, a)] = edges.GetValueOrDefault((b, a)) - 1;
        }
        return edges.Count > 0 && edges.Values.All(v => v == 0);
    }

    private static double Volume(Mesh mesh)
    {
        // Measured from a vertex, to keep precision for shapes far from the origin.
        var origin = mesh.Vertices[0].Position;
        double sum = 0;
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            Vector3 P(int k) => mesh.Vertices[mesh.Indices[i + k]].Position - origin;
            sum += Vector3.Dot(P(0), Vector3.Cross(P(1), P(2))) / 6.0;
        }
        return sum;
    }
}

using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiom.Core.Meshing;

/// <summary>Paint holds four strengths of 0 to 255 and is only used for ground.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct Vertex(Vector3 Position, Vector3 Normal, uint Paint = 0);

/// <summary>Triangles, counter-clockwise when seen from outside.</summary>
public sealed record Mesh(Vertex[] Vertices, uint[] Indices)
{
    public int TriangleCount => Indices.Length / 3;

    /// <summary>The space enclosed by a closed mesh, in cubic meters.</summary>
    public float Volume()
    {
        if (Vertices.Length == 0) return 0;
        // Measured from a vertex, to keep precision for shapes far from the origin.
        var origin = Vertices[0].Position;
        double sum = 0;
        for (int i = 0; i < Indices.Length; i += 3)
            sum += Vector3.Dot(Vertices[Indices[i]].Position - origin, Vector3.Cross(
                Vertices[Indices[i + 1]].Position - origin, Vertices[Indices[i + 2]].Position - origin)) / 6.0;
        return (float)sum;
    }

    public static Mesh Join(IEnumerable<Mesh> meshes)
    {
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        foreach (var mesh in meshes)
        {
            uint first = (uint)vertices.Count;
            vertices.AddRange(mesh.Vertices);
            foreach (uint i in mesh.Indices) indices.Add(first + i);
        }
        return new([.. vertices], [.. indices]);
    }

    public Mesh Transform(Matrix4x4 m) => new(
        [.. Vertices.Select(v => new Vertex(Vector3.Transform(v.Position, m),
            Vector3.Normalize(Vector3.TransformNormal(v.Normal, m))))], Indices);
}

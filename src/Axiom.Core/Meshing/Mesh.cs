using System.Numerics;
using System.Runtime.InteropServices;

namespace Axiom.Core.Meshing;

[StructLayout(LayoutKind.Sequential)]
public readonly record struct Vertex(Vector3 Position, Vector3 Normal);

/// <summary>Triangles, counter-clockwise when seen from outside.</summary>
public sealed record Mesh(Vertex[] Vertices, uint[] Indices)
{
    public int TriangleCount => Indices.Length / 3;
}

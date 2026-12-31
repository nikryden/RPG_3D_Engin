using System.Numerics;

namespace Axiom.Core.Meshing;

/// <summary>
/// The finest leaves: a little folded along the middle and curved. The mesh is only a rough frame around the leaf.
/// Its real outline, with lobes or teeth, is cut out in leaf.hlsl from the places along and across it.
/// </summary>
internal static class LeafBlade
{
    /// <summary>Along, and half the width there. Every outline in leaf.hlsl fits inside.</summary>
    private static readonly (float Along, float Wide)[] Frame = [(0.25f, 0.92f), (0.76f, 1), (1, 0.42f)];
    public const int Vertices = 10;

    /// <summary>Data gets the places along (0 to 1) and across (-1 to 1).</summary>
    public static void Add(List<Vertex> vertices, List<uint> indices, Vector3 foot, Vector3 along, Vector3 side, Vector3 face, Vector3 normal,
        float length, float half, float hang, bool narrow, Func<float, float, ulong> data)
    {
        uint first = (uint)vertices.Count;
        if (narrow)
        {
            // Too thin for a fold.
            Point(0, 0); Point(0.32f, -1); Point(0.32f, 1); Point(0.70f, -0.8f); Point(0.70f, 0.8f); Point(1, 0);
            indices.AddRange([first, first + 2, first + 1, first + 1, first + 2, first + 4, first + 1, first + 4, first + 3, first + 3, first + 4, first + 5]);
            return;
        }
        Point(0, 0);
        foreach (var (t, wide) in Frame)
        {
            Point(t, -wide);
            Point(t, 0);
            Point(t, wide);
        }
        indices.AddRange([first, first + 2, first + 1, first, first + 3, first + 2]);
        for (uint row = first + 1; row < first + 7; row += 3)
            for (uint i = row; i < row + 2; i++) indices.AddRange([i, i + 1, i + 3, i + 1, i + 4, i + 3]);

        void Point(float t, float across)
        {
            float lift = MathF.Abs(across) * half * 0.30f * (1 - t * 0.5f) - 0.10f * length * t * t;
            vertices.Add(new(foot + along * (t * length) + side * (across * half) + face * lift - new Vector3(0, t * t * length * hang, 0),
                Vector3.Normalize(normal - side * (across * 0.28f)), data(t, across)));
        }
    }
}

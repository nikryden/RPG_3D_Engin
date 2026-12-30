using System.Numerics;

namespace Axiom.Core.Meshing;

/// <summary>
/// Small stones with few triangles: some rolled round by a river, others broken and sharp. All are about one meter
/// across, and flatter than they are wide.
/// </summary>
internal static class StoneShapes
{
    public const int Kinds = 10;
    private static readonly Mesh[][] Balls = [.. Enumerable.Range(0, 3).Select(level => Enumerable.Range(0, Kinds).Select(kind => Round(level, kind)).ToArray())];
    private static readonly Mesh[][] Shards = [.. Enumerable.Range(0, 3).Select(level => Enumerable.Range(0, Kinds).Select(kind => Sharp(Math.Max(level, 1), kind)).ToArray())];

    /// <summary>Level 0 has 20 triangles, 1 has 80, and 2 has 320.</summary>
    public static Mesh Get(bool sharp, int level, int kind) => (sharp ? Shards : Balls)[level][kind];

    private static Mesh Round(int level, int kind) => Shape(level, way =>
    {
        float lumps = 1 + 0.20f * Noise.Gradient(way * 1.1f + new Vector3(kind * 7.3f)) + 0.10f * Noise.Gradient(way * 2.3f + new Vector3(kind * 3.1f));
        // Between a ball and a box, as stones that have not rolled for so long.
        var a = Vector3.Abs(way);
        float power = 2.3f + 0.12f * kind, box = MathF.Pow(MathF.Pow(a.X, power) + MathF.Pow(a.Y, power) + MathF.Pow(a.Z, power), -1 / power);
        return way * (lumps * box) * new Vector3(0.52f, 0.30f + 0.012f * kind, 0.41f);
    });

    private static Mesh Sharp(int level, int kind)
    {
        var mesh = Shape(level, way =>
        {
            float far = 1.3f;
            for (int i = 0; i < 11; i++)
            {
                float y = 1 - 2 * (i + 0.5f) / 11, around = i * 2.39996f + kind * 1.7f + 0.5f * MathF.Sin(kind * 5.1f + i * 3.3f), r = MathF.Sqrt(1 - y * y);
                float facing = Vector3.Dot(way, new(r * MathF.Cos(around), y, r * MathF.Sin(around)));
                if (facing > 0.1f) far = MathF.Min(far, (0.72f + 0.25f * MathF.Sin(kind * 9.1f + i * 4.7f)) / facing);
            }
            return way * far * new Vector3(0.54f, 0.32f + 0.02f * (kind % 5), 0.42f);
        });
        // Flat faces: every triangle has its own corners.
        var vertices = new Vertex[mesh.Indices.Length];
        for (int i = 0; i < vertices.Length; i += 3)
        {
            Vector3 a = mesh.Vertices[mesh.Indices[i]].Position, b = mesh.Vertices[mesh.Indices[i + 1]].Position, c = mesh.Vertices[mesh.Indices[i + 2]].Position;
            var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            (vertices[i], vertices[i + 1], vertices[i + 2]) = (new(a, normal), new(b, normal), new(c, normal));
        }
        return new(vertices, [.. Enumerable.Range(0, vertices.Length).Select(i => (uint)i)]);
    }

    /// <summary>Starts from 20 equal triangles, splits each in four a few times, and moves every corner.</summary>
    private static Mesh Shape(int level, Func<Vector3, Vector3> move)
    {
        const float g = 1.618034f;
        List<Vector3> ways = [new(-1, g, 0), new(1, g, 0), new(-1, -g, 0), new(1, -g, 0), new(0, -1, g), new(0, 1, g), new(0, -1, -g), new(0, 1, -g), new(g, 0, -1), new(g, 0, 1), new(-g, 0, -1), new(-g, 0, 1)];
        uint[] triangles = [0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1];
        for (int i = 0; i < ways.Count; i++) ways[i] = Vector3.Normalize(ways[i]);
        for (int n = 0; n < level; n++)
        {
            var middles = new Dictionary<(uint, uint), uint>();
            uint Middle(uint a, uint b)
            {
                var key = (Math.Min(a, b), Math.Max(a, b));
                if (middles.TryGetValue(key, out uint known)) return known;
                ways.Add(Vector3.Normalize(ways[(int)a] + ways[(int)b]));
                return middles[key] = (uint)ways.Count - 1;
            }
            var finer = new List<uint>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                uint a = triangles[i], b = triangles[i + 1], c = triangles[i + 2], ab = Middle(a, b), bc = Middle(b, c), ca = Middle(c, a);
                finer.AddRange([a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca]);
            }
            triangles = [.. finer];
        }
        var points = ways.Select(move).ToArray();
        var normals = new Vector3[points.Length];
        for (int i = 0; i < triangles.Length; i += 3)
        {
            var (a, b, c) = (triangles[i], triangles[i + 1], triangles[i + 2]);
            var facing = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
            normals[a] += facing; normals[b] += facing; normals[c] += facing;
        }
        return new([.. points.Select((p, i) => new Vertex(p, Vector3.Normalize(normals[i])))], triangles);
    }
}

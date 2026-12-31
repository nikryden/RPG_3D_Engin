using System.Numerics;
using Axiom.Core.Sdf;
using Axiom.Core.World;

namespace Axiom.Core.Meshing;

/// <summary>
/// Water lilies: leaves with a notch and a rim that turns up, flowers that open and close, and stems. Sheets this thin
/// are made as formulas, not from .sdf files. Drawn by lily.hlsl. Data says: 1 below the leaf (second byte), the way from
/// the middle to the edge (fifth) and which part it is (sixth: 0 leaf, 1 stem, 2 petal, 3 stamen, times 80).
/// </summary>
public static class LilyShapes
{
    /// <summary>How many different leaves there are, and how many steps from a bud to an open flower.</summary>
    public const int Pads = 8, Blooms = 7;
    private const int Stem = 80, Petal = 160, Stamen = 240;
    private static readonly Material Surface = new("lily", MaterialKind.Lily, new(0.05f, 0.1f, 0.02f), 0.36f);

    private static BakedModel Model(string name, params Mesh[] levels) => new(name, Surface, levels, levels.Length > 1 ? [4.5f, 14] : []);

    /// <summary>A leaf, as wide as <see cref="Lilies.Radius"/> to each side. The notch points along X.</summary>
    public static BakedModel Pad(int shape) => Model($"lilypad{shape}", Pad(shape, 44, [0.2f, 0.42f, 0.62f, 0.78f, 0.88f, 0.95f, 1]), Pad(shape, 22, [0.45f, 0.82f, 1]), Pad(shape, 12, [0.8f, 1]));

    private static Mesh Pad(int shape, int around, float[] rings)
    {
        var random = Chance.At(61, shape, 0);
        float Roll() => random.NextSingle();
        float notch = 0.05f + 0.13f * Roll(), a = Roll() * 6.3f, b = Roll() * 6.3f, c = Roll() * 6.3f, d = Roll() * 6.3f, long_ = 0.03f + 0.07f * Roll();
        float curl = 0.35f + 0.9f * Roll(), fold = shape % 4 == 3 ? 0.9f : 0, lap = 0.5f + Roll();

        Vector3 At(float r, float turn)
        {
            float edge = MathF.Min(turn - notch, MathF.Tau - notch - turn); // the way to the notch
            float wide = 1 - long_ * MathF.Cos(turn) + 0.022f * MathF.Sin(2 * turn + a) + 0.014f * MathF.Sin(5 * turn + b) + 0.008f * MathF.Sin(11 * turn + c) - 0.13f * MathF.Exp(-edge / 0.10f);
            float rim = Terrain.Smooth(0.74f, 1, r), lumps = 0.5f + 0.32f * MathF.Sin(3 * turn + b) + 0.18f * MathF.Sin(7 * turn + d);
            float up = 0.0034f + rim * (0.0012f + 0.0085f * curl * lumps * lumps) + 0.0011f * r * MathF.Sin(4 * turn + d) + 0.0035f * lap * r * r * MathF.Exp(-(turn - notch) / 0.35f);
            // Some have one side folded up.
            float side = MathF.Max(MathF.Cos(turn - 2.2f - 0.3f * shape), 0);
            up += fold * 0.034f * Terrain.Smooth(0.45f, 1.05f, r * side);
            float reach = r * wide * Lilies.Radius * (1 - 0.10f * fold * Terrain.Smooth(0.6f, 1, r * side));
            return new(MathF.Cos(turn) * reach, up, -MathF.Sin(turn) * reach);
        }
        return Sheet(rings.Length + 1, around + 1, (i, j) =>
        {
            float r = i == 0 ? 0.012f : rings[i - 1], turn = notch + (MathF.Tau - 2 * notch) * j / around;
            return (At, r, turn, r < 1 && j > 0 && j < around ? 0.0012f : 0, Data(r, 0));
        });
    }

    /// <summary>A flower, about 13 cm wide when it is open.</summary>
    public static BakedModel Bloom(int step)
    {
        float open = step / (Blooms - 1f);
        return Model($"lily{step}", Bloom(open, 7, 5), Bloom(open, 4, 3));
    }

    private static Mesh Bloom(float open, int along, int across)
    {
        var random = Chance.At(62, 0, 0);
        var parts = new List<Mesh>();
        // Outside in: how many, how long, how wide, and how steep they stand when open and when closed.
        foreach (var (count, length, wide, flat, shut, high) in new[] { (4, 0.066f, 0.0125f, 0.10f, 1.30f, 0.002f), (8, 0.067f, 0.0135f, 0.30f, 1.36f, 0.004f), (8, 0.060f, 0.0120f, 0.66f, 1.42f, 0.006f), (7, 0.048f, 0.0100f, 1.02f, 1.48f, 0.008f) })
            for (int k = 0; k < count; k++)
            {
                float turn = (k + 0.5f * (count == 8 && flat > 0.5f ? 1 : 0) + 0.22f * (random.NextSingle() - 0.5f)) * MathF.Tau / count, own = random.NextSingle() - 0.5f;
                float steep = float.Lerp(shut, flat + 0.14f * own, open), size = length * (1 + 0.12f * own);
                Vector3 At(float u, float v)
                {
                    // Steeper towards the tip while closed, a little up at the tip when open.
                    float bend = float.Lerp(-0.10f, 0.50f, open), out_ = 0.005f, up = high;
                    const int parts = 6;
                    for (int i = 0; i < parts; i++)
                    {
                        float angle = steep + bend * u * (i + 0.5f) / parts;
                        out_ += MathF.Cos(angle) * u * size / parts;
                        up += MathF.Sin(angle) * u * size / parts;
                    }
                    float half = wide * MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow(0.06f + 0.94f * u, 0.82f)), 0.75f) + 0.0004f, hollow = 0.0055f * v * v * MathF.Sin(MathF.PI * MathF.Min(u * 1.1f, 1));
                    out_ -= hollow * MathF.Sin(steep);
                    up += hollow * MathF.Cos(steep);
                    var (sin, cos) = MathF.SinCos(turn);
                    return new(cos * out_ - sin * v * half, up, -sin * out_ - cos * v * half);
                }
                ulong shade = count == 4 ? 255UL << 16 : 0; // the outermost are green outside
                parts.Add(Sheet(along + 1, across, (i, j) => (At, i / (float)along, 2f * j / (across - 1) - 1, i > 0 && i < along && j > 0 && j < across - 1 ? 0.0005f : 0, Data(i / (float)along, Petal) | shade)));
            }
        for (int k = 0; k < 48; k++)
        {
            float turn = k * 2.4f, ring = k % 3, steep = float.Lerp(1.5f, 0.75f + 0.26f * ring, open), length = 0.017f - 0.002f * ring;
            var (sin, cos) = MathF.SinCos(turn);
            Vector3 At(float u, float v)
            {
                float out_ = 0.0045f - 0.001f * ring + MathF.Cos(steep + 0.7f * u) * u * length, up = 0.009f + MathF.Sin(steep + 0.3f * u) * u * length, half = 0.0007f * (1 - 0.5f * u);
                return new(cos * out_ - sin * v * half, up, -sin * out_ - cos * v * half);
            }
            parts.Add(Sheet(3, 2, (i, j) => (At, i / 2f, 2 * j - 1, 0.0001f, Data(i / 2f, Stamen))));
        }
        return Mesh.Join(parts);
    }

    /// <summary>From the water down to the bed, one meter long. It is stretched to fit.</summary>
    public static BakedModel Root()
    {
        static Vector3 At(float u, float turn) =>
            new(0.07f * MathF.Sin(u * MathF.PI * 0.9f) + 0.0032f * MathF.Cos(turn), -u, 0.04f * MathF.Sin(u * 5) - 0.0032f * MathF.Sin(turn));
        return Model("lilystem", Sheet(25, 6, (i, j) => (At, i / 24f, j * MathF.Tau / 5, 0, Data(i / 24f, Stem)), bothSides: false));
    }

    private static ulong Data(float along, int part) => (ulong)(along * 255) << 32 | (ulong)part << 40;

    /// <summary>
    /// A sheet of rows and columns with two sides. For each corner: the formula of the sheet, where on it the corner is,
    /// how thick the sheet is there, and its data. Columns run counter-clockwise when the first number goes outwards.
    /// </summary>
    private static Mesh Sheet(int rows, int columns, Func<int, int, (Func<float, float, Vector3> At, float U, float V, float Thick, ulong Data)> corner, bool bothSides = true)
    {
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        for (int side = 0; side < (bothSides ? 2 : 1); side++)
        {
            uint first = (uint)vertices.Count;
            for (int i = 0; i < rows; i++)
                for (int j = 0; j < columns; j++)
                {
                    var (at, u, v, thick, data) = corner(i, j);
                    const float d = 0.004f;
                    var normal = Vector3.Cross(at(u + d, v) - at(MathF.Max(u - d, 0.001f), v), at(u, v + d) - at(u, v - d));
                    normal = normal.LengthSquared() > 1e-20f ? Vector3.Normalize(normal) : Vector3.UnitY;
                    vertices.Add(side == 0 ? new(at(u, v), normal, data) : new(at(u, v) - normal * thick, -normal, data | 255UL << 8));
                }
            for (uint i = 0; i + 1 < rows; i++)
                for (uint j = 0; j + 1 < columns; j++)
                {
                    uint p = first + i * (uint)columns + j, q = p + 1, r = p + (uint)columns, s = r + 1;
                    indices.AddRange(side == 0 ? [p, r, s, p, s, q] : [p, s, r, p, q, s]);
                }
        }
        return new([.. vertices], [.. indices]);
    }
}

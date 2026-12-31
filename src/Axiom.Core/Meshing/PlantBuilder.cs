using System.Numerics;
using Axiom.Core.Sdf;

namespace Axiom.Core.Meshing;

/// <summary>
/// Turns a grown plant into triangles, with less detail for each level: fewer but larger leaves, and only the
/// thicker branches. The data of each vertex says how wind moves it and how much light the crown takes away.
/// </summary>
public static class PlantBuilder
{
    /// <summary>One in this many leaves is left at each level.</summary>
    private static readonly int[] Thinning = [1, 6, 32, 190];

    public sealed record Result(IReadOnlyList<IReadOnlyList<BakedPart>> Levels, Mesh Trunk, float Volume);

    public static Result Build(Plant plant, bool levels = true)
    {
        var grown = new PlantGrower(plant);
        var shade = new CrownShade(grown.Leaves, plant);
        var result = Enumerable.Range(0, levels ? Thinning.Length : 1).AsParallel().AsOrdered().Select(level =>
            (IReadOnlyList<BakedPart>)[.. ((BakedPart[])[new(plant.Bark, Branches(grown, plant, shade, level)),
                new(plant.Leaf, LeafMesh(grown.Leaves, plant, shade, level)), .. plant.Blossoms.Select((b, i) => new BakedPart(b.Petal, Blooms(grown, plant, b, i, level)))]).Where(p => p.Mesh.TriangleCount > 0)]).ToList();
        var trunk = new Tubes();
        foreach (var stem in grown.Stems.Where(s => s.Generation == 0)) trunk.Add(stem, 6, 3, _ => 0);
        float volume = grown.Stems.Sum(s => MathF.PI * s.Radii[0] * s.Radii[0] * s.Length * 0.4f);
        return new(result, trunk.ToMesh(), volume);
    }

    /// <summary>Eight bytes: shade, sway of the whole tree, phase, tint, along the leaf, across it, swing of the branch, flutter.</summary>
    internal static ulong Pack(float shade, float sway, float phase, float tint, float along, float across, float swing, float flutter)
    {
        static ulong Byte(float v, int at) => (ulong)(byte)(Math.Clamp(v, 0, 1) * 255 + 0.5f) << at * 8;
        return Byte(shade, 0) | Byte(sway, 1) | Byte(phase, 2) | Byte(tint, 3) | Byte(along, 4) | Byte(across, 5) | Byte(swing, 6) | Byte(flutter, 7);
    }

    /// <summary>A tree bends like a rod that is held at its foot.</summary>
    private static float Sway(Plant plant, float y) => MathF.Pow(Math.Clamp(y / plant.Height, 0, 1), 1.7f);

    private static Mesh Branches(PlantGrower grown, Plant plant, CrownShade shade, int level)
    {
        var tubes = new Tubes();
        foreach (var stem in grown.Stems)
        {
            if (stem.Generation > 0 && stem.Radii[0] < level switch { 0 => 0, 1 => 0.006f, 2 => 0.02f, _ => 0.05f }) continue;
            if (level == 3 && stem.Radii[^1] < 0.004f) continue; // the stems of a shrub, too thin to see
            int sides = Math.Max((stem.Generation, stem.Radii[^1]) switch { (0, < 0.0016f) => 4, (0, _) => 12, (_, > 0.02f) => 6, _ => 3 } >> level, 3);
            tubes.Add(stem, sides, 1 << level, i => Pack(shade.At(stem.Points[i]), Sway(plant, stem.Points[i].Y), stem.Phase, 0, 0, 0, stem.Swing[i], 0));
        }
        return tubes.ToMesh();
    }

    private static Mesh LeafMesh(GrownLeaf[] leaves, Plant plant, CrownShade shade, int level)
    {
        int count = Math.Max(leaves.Length / Thinning[level], Math.Min(leaves.Length, 40));
        float thin = leaves.Length / (float)count;
        bool needles = plant.Leaves.Needles, fine = level == 0 && !needles;
        // Fewer leaves have to cover the same area. Needles become tufts, so they grow wider more than longer.
        float length = plant.Leaves.Length * MathF.Pow(thin, needles ? 0.38f : 0.47f);
        float width = plant.Leaves.Width * MathF.Pow(thin, needles ? 0.66f : 0.47f);
        var vertices = new List<Vertex>(count * (fine ? 6 : 4));
        var indices = new List<uint>(count * (fine ? 12 : 6));
        foreach (var leaf in leaves.AsSpan(0, count))
        {
            var face = Vector3.Cross(leaf.Side, leaf.Along);
            if (face.Y < 0) face = -face;
            // Leaves are lit partly as one round crown, which looks softer than thousands of separate mirrors.
            var outward = Vector3.Normalize(new Vector3(plant.Row > 0 ? 0 : leaf.Foot.X, 0, leaf.Foot.Z) + new Vector3(0, 0.25f * plant.Height * 0.4f, 0));
            var normal = Vector3.Normalize(face * (needles ? 0.35f : 0.6f) + outward * 0.8f);
            float dark = shade.At(leaf.Foot), sway = Sway(plant, leaf.Foot.Y), l = length * leaf.Size, w = width * leaf.Size / 2;
            uint first = (uint)vertices.Count;
            void Point(float along, float across, float lift = 0) => vertices.Add(new(
                leaf.Foot + leaf.Along * (along * l) + leaf.Side * (across * w) + face * (lift * w) - new Vector3(0, along * along * l * (needles ? 0 : 0.18f), 0),
                normal, Pack(dark, sway, leaf.Phase, leaf.Tint, along, across * 0.5f + 0.5f, leaf.Swing, along)));
            if (needles)
            {
                Point(0, -1); Point(0, 1); Point(1, 0);
                indices.AddRange([first, first + 1, first + 2]);
            }
            else if (fine)
            {
                Point(0, 0); Point(0.32f, -1, 0.3f); Point(0.32f, 1, 0.3f); Point(0.68f, -0.72f, 0.2f); Point(0.68f, 0.72f, 0.2f); Point(1, 0);
                indices.AddRange([first, first + 2, first + 1, first + 1, first + 2, first + 4, first + 1, first + 4, first + 3, first + 3, first + 4, first + 5]);
            }
            else
            {
                Point(0, 0); Point(0.45f, -1); Point(0.45f, 1); Point(1, 0);
                indices.AddRange([first, first + 2, first + 1, first + 1, first + 2, first + 3]);
            }
        }
        return new([.. vertices], [.. indices]);
    }

    /// <summary>One in this many blossoms is left at each level.</summary>
    private static readonly int[] FewerBlooms = [1, 3, 9, 40], FewerEars = [1, 1, 3, 9];

    private static Mesh Blooms(PlantGrower grown, Plant plant, Blossoms rule, int number, int level)
    {
        var dice = new Dice(plant.Seed * 31 + number);
        var mesh = new BlossomMesh();
        // A few big blossoms, such as heads of cabbage, all stay, and keep their shape longer. Ears are light and stay longer too.
        int total = rule.Count * (rule.Place == BlossomPlace.Twigs ? grown.Twigs.Count : plant.Trunks), index = 0;
        int thin = rule.Shape == BlossomShape.Ear ? FewerEars[level] : Math.Clamp(total / 30, 1, FewerBlooms[level]);
        bool simple = level > (total <= 30 ? 2 : 0);
        foreach (var stem in rule.Place == BlossomPlace.Twigs ? grown.Twigs : grown.Stems.Where(s => s.Generation == 0))
        {
            float tint = dice.Next();
            if (rule.Share < 1 && dice.Next() > rule.Share) continue;
            for (int i = 0; i < rule.Count; i++)
            {
                float t = rule.Place == BlossomPlace.Tips ? 1 : float.Lerp(rule.From, 1, (i + dice.Next()) / rule.Count), turn = i * 2.39996f + dice.Around() * 0.4f;
                var (point, along, radius, swing) = stem.At(t);
                var outward = new Vector3(MathF.Cos(turn), 0, MathF.Sin(turn));
                float size = rule.Size * (0.8f + 0.4f * dice.Next()), up = dice.Around(), own = dice.Next();
                if (rule.Place == BlossomPlace.Tips && rule.Count > 1)
                {
                    // Evenly over a ball.
                    up = 1 - 2 * (i + 0.5f) / rule.Count;
                    outward = new Vector3(outward.X, 0, outward.Z) * MathF.Sqrt(1 - up * up) + new Vector3(0, up, 0);
                }
                else if (rule.Place == BlossomPlace.Tips) outward = Vector3.Normalize(along + outward * 0.35f);
                else if (rule.Place == BlossomPlace.Along)
                {
                    outward = Vector3.Normalize(outward + new Vector3(0, rule.Shape == BlossomShape.Bell ? -0.55f : 0.25f, 0));
                    size *= 1.15f - 0.75f * (t - rule.From) / MathF.Max(1 - rule.From, 0.01f); // buds at the top
                }
                else outward = Vector3.Normalize(outward + new Vector3(0, rule.Shape == BlossomShape.Ball ? -1.2f : 0.7f + 0.5f * up, 0));
                float spread = rule.Place == BlossomPlace.Tips && rule.Count == 1 ? 0 : rule.Spread;
                if (index++ % thin != 0) continue;
                mesh.Add(point + outward * (radius + spread), outward, size * MathF.Pow(thin, 0.45f), rule.Shape, rule.Petals,
                    new(0.1f, Sway(plant, point.Y), stem.Phase, 0.5f * tint + 0.5f * own, swing), turn, simple);
            }
        }
        return mesh.ToMesh();
    }

    private sealed class Tubes
    {
        private readonly List<Vertex> vertices = [];
        private readonly List<uint> indices = [];

        /// <summary>Uses only every so many points of the stem, but always its two ends.</summary>
        public void Add(Stem stem, int sides, int every, Func<int, ulong> data)
        {
            uint first = (uint)vertices.Count;
            int last = stem.Points.Length - 1, rings = (last + every - 1) / every + 1;
            var side = Vector3.UnitX;
            for (int ring = 0; ring < rings; ring++)
            {
                int i = Math.Min(ring * every, last);
                var along = Vector3.Normalize(stem.Points[Math.Min(i + 1, last)] - stem.Points[Math.Max(i - 1, 0)]);
                // Carry the side vector along, so the tube does not twist.
                side -= along * Vector3.Dot(side, along);
                if (side.Length() < 0.1f) side = Vector3.Cross(along, Vector3.UnitZ);
                side = Vector3.Normalize(side);
                var over = Vector3.Cross(along, side);
                ulong paint = data(i);
                for (int s = 0; s < sides; s++)
                {
                    float a = MathF.Tau * s / sides;
                    var normal = side * MathF.Cos(a) - over * MathF.Sin(a);
                    vertices.Add(new(stem.Points[i] + normal * stem.Radii[i], normal, paint));
                }
            }
            for (uint i = 0; i < rings - 1; i++)
                for (uint s = 0; s < sides; s++)
                {
                    uint a = first + i * (uint)sides + s, b = first + i * (uint)sides + (s + 1) % (uint)sides;
                    indices.AddRange([a, a + (uint)sides, b, b, a + (uint)sides, b + (uint)sides]);
                }
        }

        public Mesh ToMesh() => new([.. vertices], [.. indices]);
    }

    /// <summary>Measures how much of the sky the leaves around a point cover. 0 is open sky, 1 is dark.</summary>
    private sealed class CrownShade
    {
        private const int Side = 32;
        private static readonly Vector3[] Ways = [.. new Vector3[] { new(0, 1, 0), new(1, 0.7f, 0), new(-1, 0.7f, 0), new(0, 0.7f, 1),
            new(0, 0.7f, -1), new(0.7f, 0.1f, 0.7f), new(-0.7f, 0.1f, 0.7f), new(0.7f, 0.1f, -0.7f), new(-0.7f, 0.1f, -0.7f) }.Select(Vector3.Normalize)];
        private readonly float[] area = new float[Side * Side * Side];
        private readonly Vector3 min;
        private readonly float cell;

        public CrownShade(GrownLeaf[] leaves, Plant plant)
        {
            Vector3 low = new(float.MaxValue), high = new(float.MinValue);
            foreach (var leaf in leaves) (low, high) = (Vector3.Min(low, leaf.Foot), Vector3.Max(high, leaf.Foot));
            var size = high - low;
            cell = MathF.Max(size.X, MathF.Max(size.Y, size.Z)) / (Side - 2) + 1e-4f;
            min = low - new Vector3(cell);
            float one = plant.Leaves.Length * plant.Leaves.Width * 0.5f / (cell * cell); // seen from any side, about half is covered
            foreach (var leaf in leaves)
                if (Index(leaf.Foot) is var i and >= 0) area[i] += one;
        }

        public float At(Vector3 p)
        {
            float open = 0;
            foreach (var way in Ways)
            {
                float sum = 0;
                for (float t = 0.7f; t < 9; t += 1)
                    if (Index(p + way * (t * cell)) is var i and >= 0) sum += area[i];
                open += MathF.Exp(-sum * 0.8f);
            }
            return 1 - open / Ways.Length;
        }

        private int Index(Vector3 p)
        {
            var c = (p - min) / cell;
            int x = (int)c.X, y = (int)c.Y, z = (int)c.Z;
            return c.X < 0 || c.Y < 0 || c.Z < 0 || x >= Side || y >= Side || z >= Side ? -1 : (z * Side + y) * Side + x;
        }
    }
}

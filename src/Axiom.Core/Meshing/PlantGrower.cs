using System.Numerics;
using Axiom.Core.Sdf;

namespace Axiom.Core.Meshing;

/// <summary>A grown branch: points along its middle. Swing is how far wind moves each point, apart from the whole tree.</summary>
internal sealed record Stem(Vector3[] Points, float[] Radii, float[] Swing, int Generation, float Length, float Phase)
{
    public (Vector3 Point, Vector3 Direction, float Radius, float Swing) At(float t)
    {
        float at = Math.Clamp(t, 0, 1) * (Points.Length - 1);
        int i = Math.Min((int)at, Points.Length - 2);
        float f = at - i;
        return (Vector3.Lerp(Points[i], Points[i + 1], f), Vector3.Normalize(Points[i + 1] - Points[i]),
            float.Lerp(Radii[i], Radii[i + 1], f), float.Lerp(Swing[i], Swing[i + 1], f));
    }
}

internal readonly record struct GrownLeaf(Vector3 Foot, Vector3 Along, Vector3 Side, float Size, float Swing, float Phase, float Tint);

/// <summary>Repeatable random numbers.</summary>
internal sealed class Dice(int seed)
{
    private uint state = (uint)seed * 747796405u + 2891336453u;

    public float Next()
    {
        state = unchecked(state * 747796405u + 2891336453u);
        uint word = unchecked(((state >> (int)((state >> 28) + 4)) ^ state) * 277803737u);
        return ((word >> 22) ^ word) / 4294967296f;
    }

    public float Around() => Next() * 2 - 1;
}

/// <summary>Follows a plant's recipe: grows the trunk, then each generation of branches, then the leaves.</summary>
internal sealed class PlantGrower
{
    private const float Degrees = MathF.PI / 180;
    private readonly Plant plant;
    private readonly Dice dice;
    public List<Stem> Stems { get; } = [];
    /// <summary>In random order, so the first part of the list is a thinner version of the whole crown.</summary>
    public GrownLeaf[] Leaves { get; }
    /// <summary>The last generation of branches.</summary>
    public IReadOnlyList<Stem> Twigs { get; }

    public PlantGrower(Plant plant)
    {
        this.plant = plant;
        dice = new(plant.Seed);
        for (int i = 0; i < plant.Trunks; i++)
        {
            float turn = MathF.Tau * (i + 0.6f * dice.Next()) / plant.Trunks, tilt = plant.Trunks > 1 ? 0.25f + 0.5f * dice.Next() : 0;
            var up = new Vector3(MathF.Cos(turn) * tilt, 1, MathF.Sin(turn) * tilt);
            float height = plant.Height * (plant.Trunks > 1 ? 0.7f + 0.3f * dice.Next() : 1);
            var foot = new Vector3(0, -0.15f, 0);
            if (plant.Row > 0) foot += new Vector3(((i + 0.5f + 0.3f * dice.Around()) / plant.Trunks - 0.5f) * plant.Row, 0, plant.Spread * dice.Around());
            else if (plant.Spread > 0) foot += new Vector3(MathF.Cos(turn), 0, MathF.Sin(turn)) * (plant.Spread * MathF.Sqrt(dice.Next()));
            if (plant.Lean != 1) up = new(up.X * plant.Lean, 1, up.Z * plant.Lean);
            Stems.Add(Grow(foot, up, height, plant.Radius, 0.12f, 14, 6, plant.Wander, 0, 0, 0));
        }
        var parents = Stems.ToList();
        for (int g = 0; g < plant.Branchings.Count; g++)
        {
            var children = parents.SelectMany(p => Branch(p, plant.Branchings[g], g + 1)).ToList();
            Stems.AddRange(children);
            parents = children;
        }
        Twigs = parents;
        Leaves = GrowLeaves(parents);
    }

    private IEnumerable<Stem> Branch(Stem parent, Branching rule, int generation)
    {
        float nominal = generation == 1 ? plant.Height : plant.Branchings[generation - 2].Length;
        float share = parent.Length / nominal;
        // Short branches carry fewer twigs.
        int count = Math.Max(1, (int)MathF.Round(rule.Count * (generation == 1 ? 1 : MathF.Min(share, 1.2f))));
        float spin = dice.Next() * MathF.Tau;
        for (int i = 0; i < count; i++)
        {
            float u = Math.Clamp((i + 0.5f + 0.45f * dice.Around()) / count, 0, 1);
            float t = float.Lerp(rule.From, rule.To, u);
            var (point, along, radius, swing) = parent.At(t);
            float length = rule.Length * MathF.Min(share, 1.2f) * Profile(rule.Shape, u) * (0.8f + 0.4f * dice.Next());
            if (length < rule.Length * 0.04f) continue;

            var side = Vector3.Cross(along, MathF.Abs(along.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY);
            side = Vector3.Normalize(side);
            var over = Vector3.Cross(side, along);
            // The golden angle keeps branches from growing right above each other.
            float turn = rule.Flat ? (i % 2) * MathF.PI + 0.35f * dice.Around() : spin + i * 2.39996f + 0.5f * dice.Around();
            var outward = side * MathF.Cos(turn) + over * MathF.Sin(turn);
            float angle = (rule.Angle + 9 * dice.Around()) * Degrees;
            if (rule.Shape == CrownShape.Cone) angle *= float.Lerp(1.08f, 0.55f, u * u); // the top reaches for the sky
            float phase = generation == 1 ? dice.Next() : parent.Phase;
            float thick = MathF.Min(radius * 0.8f, length * rule.Thickness);
            yield return Grow(point, along * MathF.Cos(angle) + outward * MathF.Sin(angle), length, thick, 0.25f,
                Math.Max(7 - generation * 2, 2), rule.Bend, rule.Wander, generation, phase, swing);
        }
    }

    private Stem Grow(Vector3 start, Vector3 direction, float length, float radius, float tip, int parts,
        float bend, float wander, int generation, float phase, float swing)
    {
        var points = new Vector3[parts + 1];
        var radii = new float[parts + 1];
        var swings = new float[parts + 1];
        direction = Vector3.Normalize(direction);
        for (int i = 0; i <= parts; i++)
        {
            float t = i / (float)parts;
            points[i] = i == 0 ? start : points[i - 1] + direction * (length / parts);
            radii[i] = MathF.Max(radius * float.Lerp(1, tip, t), 0.0015f);
            // Roots spread the foot of a trunk.
            if (generation == 0) radii[i] *= 1 + 0.7f * MathF.Exp(-t * length / 0.3f);
            swings[i] = generation == 0 ? 0 : swing + 0.10f * length * t * t;
            var axis = Vector3.Cross(direction, Vector3.UnitY);
            if (axis.Length() > 0.05f)
                direction = Vector3.Transform(direction, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), bend * Degrees / parts));
            float w = wander * Degrees;
            direction = Vector3.Normalize(direction + new Vector3(dice.Around(), dice.Around(), dice.Around()) * w);
        }
        return new(points, radii, swings, generation, length, phase);
    }

    private GrownLeaf[] GrowLeaves(List<Stem> twigs)
    {
        var rule = plant.Leaves;
        float nominal = plant.Branchings.Count == 0 ? plant.Height : plant.Branchings[^1].Length;
        var leaves = new List<GrownLeaf>();
        foreach (var twig in twigs)
        {
            int count = Math.Max(2, (int)MathF.Round(rule.Count * MathF.Min(twig.Length / nominal, 1.5f)));
            float tint = dice.Next();
            for (int i = 0; i < count; i++)
            {
                float t = float.Lerp(0.06f, 1, (i + dice.Next()) / count);
                var (point, along, _, swing) = twig.At(t);
                var side = Vector3.Normalize(Vector3.Cross(along, MathF.Abs(along.Y) > 0.95f ? Vector3.UnitX : Vector3.UnitY));
                var over = Vector3.Cross(side, along);
                float turn = i * 2.39996f + dice.Around();
                var outward = side * MathF.Cos(turn) + over * MathF.Sin(turn);
                float lean = rule.Needles ? float.Lerp(1.0f, 0.35f, t * t) : 0.95f + 0.3f * dice.Around();
                var direction = along * MathF.Cos(lean) + outward * MathF.Sin(lean);
                // Needles turn up to the light, leaves hang from their stalk.
                direction = Vector3.Normalize(direction + new Vector3(0, rule.Needles ? 0.22f : -0.35f, 0));
                var flat = Vector3.Cross(direction, Vector3.UnitY) + new Vector3(dice.Around(), dice.Around(), dice.Around()) * 0.5f;
                flat = Vector3.Normalize(flat - direction * Vector3.Dot(flat, direction));
                leaves.Add(new(point, direction, flat, 0.75f + 0.5f * dice.Next(), swing, twig.Phase, 0.6f * tint + 0.4f * dice.Next()));
            }
        }
        for (int i = leaves.Count - 1; i > 0; i--)
        {
            int j = (int)(dice.Next() * (i + 1));
            (leaves[i], leaves[j]) = (leaves[j], leaves[i]);
        }
        return [.. leaves];
    }

    private static float Profile(CrownShape shape, float u) => shape switch
    {
        CrownShape.Cone => float.Lerp(1, 0.07f, u) * (0.65f + 0.35f * MathF.Min(u * 7, 1)),
        CrownShape.Dome => MathF.Sqrt(MathF.Max(1 - (u - 0.35f) * (u - 0.35f) / 0.5f, 0.05f)),
        _ => 1,
    };
}

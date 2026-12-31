namespace Axiom.Core.Sdf;

public static partial class ModelParser
{
    private const int MostLeaves = 400_000;

    /// <summary>Reads a plant: a trunk line, one line for each generation of branches, and one for the leaves.</summary>
    private static Plant ReadPlant(List<Line> lines, ref int i, Line start, Dictionary<string, Material> materials)
    {
        var plant = new Plant(Find(start, 1, materials), Find(start, 2, materials), 1);
        foreach (var (key, value) in Settings(start, 3))
            plant = key == "seed" ? plant with { Seed = Whole(start, value, 0, 1_000_000) } : throw Unknown(start, key);

        var branchings = new List<Branching>();
        bool leaves = false;
        while (i < lines.Count && lines[i].Indent > start.Indent)
        {
            var line = lines[i++];
            switch (line.Words[0])
            {
                case "trunk":
                    foreach (var (key, value) in Settings(line, 1))
                        plant = key switch
                        {
                            "height" => plant with { Height = Positive(line, value) },
                            "radius" => plant with { Radius = Positive(line, value) },
                            "wander" => plant with { Wander = Number(line, value) },
                            "count" => plant with { Trunks = Whole(line, value, 1, 300) },
                            "spread" => plant with { Spread = Positive(line, value) },
                            "row" => plant with { Row = Positive(line, value) },
                            "lean" => plant with { Lean = Number(line, value) },
                            _ => throw Unknown(line, key),
                        };
                    break;
                case "blossoms": plant = plant with { Blossoms = [.. plant.Blossoms, ReadBlossoms(line, materials)] }; break;
                case "branches": branchings.Add(ReadBranching(line)); break;
                case "leaves" or "needles":
                    var rule = new Leaves(20, 0.05f, 0.03f, line.Words[0] == "needles");
                    foreach (var (key, value) in Settings(line, 1))
                        rule = key switch
                        {
                            "count" => rule with { Count = Whole(line, value, 1, 1000) },
                            "length" => rule with { Length = Positive(line, value) },
                            "width" => rule with { Width = Positive(line, value) },
                            _ => throw Unknown(line, key),
                        };
                    (plant, leaves) = (plant with { Leaves = rule }, true);
                    break;
                default: throw new ModelException(line.Number, $"unknown '{line.Words[0]}', expected trunk, branches, leaves, needles or blossoms");
            }
        }
        if (!leaves) throw new ModelException(start.Number, "a plant needs a leaves or needles line");
        double total = branchings.Aggregate((double)plant.Trunks * plant.Leaves.Count, (sum, b) => sum * b.Count);
        if (total > MostLeaves) throw new ModelException(start.Number, FormattableString.Invariant($"about {total:0} leaves are too many, the most is {MostLeaves}"));
        if (plant.Leaves.Needles) plant = plant with { Leaf = plant.Leaf with { Leaf = LeafShape.Needle } };
        return plant with { Branchings = branchings };
    }

    private static Branching ReadBranching(Line line)
    {
        var rule = new Branching(10, 1);
        foreach (var (key, value) in Settings(line, 1))
            rule = key switch
            {
                "count" => rule with { Count = Whole(line, value, 1, 500) },
                "length" => rule with { Length = Positive(line, value) },
                "from" => rule with { From = Math.Clamp(Number(line, value), 0, 1) },
                "to" => rule with { To = Math.Clamp(Number(line, value), 0, 1) },
                "angle" => rule with { Angle = Number(line, value) },
                "bend" => rule with { Bend = Number(line, value) },
                "wander" => rule with { Wander = Number(line, value) },
                "thick" => rule with { Thickness = Positive(line, value) },
                "flat" when value is "yes" or "no" => rule with { Flat = value == "yes" },
                "shape" when Enum.TryParse<CrownShape>(value, true, out var shape) && !char.IsDigit(value[0]) => rule with { Shape = shape },
                "flat" => throw new ModelException(line.Number, "flat must be yes or no"),
                "shape" => throw new ModelException(line.Number, "shape must be even, cone or dome"),
                _ => throw Unknown(line, key),
            };
        return rule;
    }

    private static int Whole(Line line, string text, int min, int max) =>
        Number(line, text) is var v && v == MathF.Floor(v) && v >= min && v <= max ? (int)v
            : throw new ModelException(line.Number, $"expected a whole number from {min} to {max}, got '{text}'");

    private static ModelException Unknown(Line line, string key) => new(line.Number, $"unknown setting '{key}'");
}

namespace Axiom.Core.Sdf;

public static partial class ModelParser
{
    /// <summary>Reads leaves or blossoms on a form: the first shape below the line. Any further shapes say where they grow.</summary>
    private static Growth ReadGrowth(List<Line> lines, ref int i, Line line, Dictionary<string, Material> materials)
    {
        bool bloom = line.Words[0] == "bloom";
        string name = Word(line, 1, "a name");
        var material = Find(line, 2, materials);
        var settings = Settings(line, 3).ToList();
        var shapes = ReadChildren(lines, ref i, line);
        var growth = new Growth(name, material, shapes[0], shapes.Count > 1 ? Combine(shapes[1..]) : null) { Shape = bloom ? BlossomShape.Star : null };
        foreach (var (key, value) in settings)
            growth = key switch
            {
                "density" => growth with { Density = Positive(line, value) },
                "length" when !bloom => growth with { Length = Positive(line, value) },
                "width" when !bloom => growth with { Width = Positive(line, value) },
                "size" when bloom => growth with { Length = Positive(line, value) },
                "shape" when bloom => growth with { Shape = ReadBlossomShape(line, value) },
                "petals" when bloom => growth with { Petals = Whole(line, value, 3, 24) },
                "depth" => growth with { Depth = Positive(line, value) },
                "cover" => growth with { Cover = Math.Clamp(Number(line, value), 0, 1) },
                "patch" => growth with { Patch = Positive(line, value) },
                "seed" => growth with { Seed = Whole(line, value, 0, 1_000_000) },
                _ => throw Unknown(line, key),
            };
        var size = growth.Form.Bounds.Size;
        double most = 2.0 * (size.X * size.Y + size.Y * size.Z + size.Z * size.X) * growth.Density * growth.Cover;
        if (most > MostLeaves * 4) throw new ModelException(line.Number, FormattableString.Invariant($"up to {most:0} leaves are too many, the most is {MostLeaves * 4}"));
        return growth;
    }

    /// <summary>blossoms PETAL along|tips|twigs shape= count= size= spread= from= petals= share=</summary>
    private static Blossoms ReadBlossoms(Line line, Dictionary<string, Material> materials)
    {
        var material = Find(line, 1, materials);
        string where = Word(line, 2, "along, tips or twigs");
        if (!Enum.TryParse<BlossomPlace>(where, true, out var place) || char.IsDigit(where[0])) throw new ModelException(line.Number, "expected along, tips or twigs");
        var rule = new Blossoms(material, place);
        foreach (var (key, value) in Settings(line, 3))
            rule = key switch
            {
                "shape" => rule with { Shape = ReadBlossomShape(line, value) },
                "count" => rule with { Count = Whole(line, value, 1, 500) },
                "size" => rule with { Size = Positive(line, value) },
                "spread" => rule with { Spread = Positive(line, value) },
                "from" => rule with { From = Math.Clamp(Number(line, value), 0, 1) },
                "share" => rule with { Share = Math.Clamp(Number(line, value), 0, 1) },
                "petals" => rule with { Petals = Whole(line, value, 3, 24) },
                _ => throw Unknown(line, key),
            };
        return rule;
    }

    private static BlossomShape ReadBlossomShape(Line line, string text) =>
        Enum.TryParse<BlossomShape>(text, true, out var shape) && !char.IsDigit(text[0]) ? shape : throw new ModelException(line.Number, "shape must be star, rose, bell, ball or ear");
}

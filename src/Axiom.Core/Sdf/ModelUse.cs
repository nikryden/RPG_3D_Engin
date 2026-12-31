using System.Numerics;

namespace Axiom.Core.Sdf;

public static partial class ModelParser
{
    /// <summary>Names count from the folder of all models, or from one nearby.</summary>
    private static string? Locate(string? folder, string name)
    {
        for (var at = folder; at is not null; at = Path.GetDirectoryName(at))
            if (File.Exists(Path.Combine(at, name + ".sdf"))) return Path.Combine(at, name + ".sdf");
        return null;
    }

    /// <summary>The files of all models that this one uses, also by way of others.</summary>
    public static IReadOnlyList<string> UsedBy(string path)
    {
        var found = new List<string>();
        void Look(string file)
        {
            foreach (string line in File.ReadLines(file))
                if (line.StartsWith("use ") && line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: > 1 } words
                    && Locate(Path.GetDirectoryName(Path.GetFullPath(file)), words[1]) is { } other && !found.Contains(other)) { found.Add(other); Look(other); }
        }
        Look(path);
        return found;
    }

    /// <summary>Everything that decides how a model looks: its own text and that of the models it uses.</summary>
    internal static string TextOf(string path) => string.Join('\n', UsedBy(path).Prepend(path).Select(File.ReadAllText));

    /// <summary>
    /// use NAME at X Y Z rot X Y Z scale S: puts another model into this one, such as a window into a house.
    /// Parts of all used models that share a name and a material become one part.
    /// </summary>
    private static void ReadUse(Line line, string? folder, int depth, Dictionary<string, Model> known, List<ModelPart> parts, List<Growth> growths, List<Vector3> smokes)
    {
        string name = Word(line, 1, "the name of a model");
        if (depth > 4) throw new ModelException(line.Number, $"'{name}' uses itself");
        if (!known.TryGetValue(name, out var model))
        {
            string path = Locate(folder, name) ?? throw new ModelException(line.Number, $"there is no model '{name}'");
            try { model = Parse(File.ReadAllText(path), Path.GetDirectoryName(path), depth + 1); }
            catch (ModelException e) when (depth == 0) { throw new ModelException(line.Number, $"in {name}, {e.Message}"); }
            if (model.Plant is not null) throw new ModelException(line.Number, "a plant cannot be used in another model");
            known[name] = model;
        }
        int word = 2;
        SdfNode Placed(SdfNode node) { int at = word; return ReadPlace(line, ref at, node); }
        foreach (var part in model.Parts)
        {
            int same = parts.FindIndex(p => p.Name == part.Name && p.Material == part.Material && p.Cell == part.Cell && p.Solid == part.Solid);
            if (same < 0) parts.Add(part with { Shape = new Union([Placed(part.Shape)]) });
            else parts[same] = part with { Shape = parts[same].Shape is Union u ? u.With(Placed(part.Shape)) : new Union([parts[same].Shape, Placed(part.Shape)]) };
        }
        foreach (var growth in model.Growths)
            growths.Add(growth with { Form = Placed(growth.Form), Within = growth.Within is { } within ? Placed(within) : null, Seed = growth.Seed + growths.Count * 17 });
        foreach (var smoke in model.Smokes) smokes.Add(Placed(new Sphere(0.01f)).Bounds.Center);
    }
}

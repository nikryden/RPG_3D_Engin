using System.Globalization;
using System.Numerics;

namespace Axiom.Core.Sdf;

public sealed class ModelException(int line, string message) : Exception($"line {line}: {message}");

/// <summary>Reads the .sdf text format. See docs/sdf-format.md.</summary>
public static partial class ModelParser
{
    private sealed record Line(int Number, int Indent, string[] Words);

    private sealed class Source : List<Line>
    {
        /// <summary>Shapes with a name, to be used again with 'like NAME'.</summary>
        public Dictionary<string, SdfNode> Forms { get; } = [];
    }

    public static Model Load(string path) => Parse(File.ReadAllText(path), Path.GetDirectoryName(Path.GetFullPath(path)));

    /// <summary>Folder is where to look for models that this one uses.</summary>
    public static Model Parse(string text, string? folder = null) => Parse(text, folder, 0);

    private static Model Parse(string text, string? folder, int depth)
    {
        var lines = Split(text);
        var materials = new Dictionary<string, Material>();
        var parts = new List<ModelPart>();
        string name = "unnamed";
        var growths = new List<Growth>();
        var smokes = new List<Vector3>();
        var sheets = new List<World.Sheet>();
        PointLight? light = null;
        var fires = new List<Vector4>();
        Plant? plant = null;
        Vector4? room = null;
        var rises = new List<Rise>();
        Lid? lid = null;
        Vector3? grip = null;
        Vector2? pit = null;
        var used = new Dictionary<string, Model>();
        var bones = new List<Beasts.Bone>();
        var coat = Beasts.Coat.BrownDog;

        for (int i = 0; i < lines.Count;)
        {
            var line = lines[i++];
            if (line.Indent != 0) throw new ModelException(line.Number, "unexpected indent");
            float At(int k) => Number(line, Word(line, k, "a number"));
            switch (line.Words[0])
            {
                case "model": name = Word(line, 1, "a name"); break;
                case "material":
                    var material = ReadMaterial(line);
                    materials[material.Name] = material;
                    break;
                case "light": light = ReadLight(line); break;
                case "fire": fires.Add(new(Number(line, Word(line, 1, "x y z size")), Number(line, Word(line, 2, "x y z size")), Number(line, Word(line, 3, "x y z size")), Positive(line, Word(line, 4, "x y z size")))); break;
                case "smoke": smokes.Add(new(Number(line, Word(line, 1, "x y z")), Number(line, Word(line, 2, "x y z")), Number(line, Word(line, 3, "x y z")))); break;
                case "cloth": sheets.Add(ReadSheet(line, materials)); break;
                case "grow" or "bloom": growths.Add(ReadGrowth(lines, ref i, line, materials)); break;
                case "part": parts.Add(ReadPart(lines, ref i, line, materials)); break;
                case "form": lines.Forms[Word(line, 1, "a name")] = Combine(ReadChildren(lines, ref i, line)); break;
                case "use": ReadUse(line, folder, depth, used, parts, growths, smokes); break;
                case "room": room = new(At(1), At(2), At(3), At(4)); break;
                case "stairs" or "ladder": rises.Add(new(new(At(1), At(2), At(3)), new(At(4), At(5), At(6)), line.Words[0] == "ladder" ? 0.5f : Positive(line, Word(line, 7, "a width")), line.Words[0] == "ladder")); break;
                case "lid": lid = new(Word(line, 1, "the name of a model"), new(At(2), At(3), At(4))); break;
                case "grip": grip = new(At(1), At(2), At(3)); break;
                case "pit": pit = new(Positive(line, Word(line, 1, "a radius")), Positive(line, Word(line, 2, "a depth"))); break;
                case "bone": bones.Add(ReadBone(line, bones)); break;
                case "coat": coat = Enum.TryParse<Beasts.Coat>(Word(line, 1, "a coat"), true, out var c) ? c : throw new ModelException(line.Number, $"unknown coat '{line.Words[1]}', expected {string.Join(", ", Enum.GetNames<Beasts.Coat>()).ToLowerInvariant()}"); break;
                case "mirror": Mirror(bones, parts); break;
                case "plant": plant = ReadPlant(lines, ref i, line, materials); break;
                default: throw new ModelException(line.Number,
                    $"unknown '{line.Words[0]}', expected model, material, light, smoke, fire, cloth, room, stairs, ladder, lid, grip, pit, bone, coat, mirror, form, use, part, grow, bloom or plant");
            }
        }
        if (parts.Count + growths.Count == 0 == plant is null) throw new ModelException(1, "a model needs either parts or a plant");
        return new(name, parts, light, plant) { Growths = growths, Smokes = smokes, Sheets = sheets, Fires = fires, Room = room, Rises = rises, Lid = lid, Grip = grip, Pit = pit, Rig = bones.Count > 0 ? new(bones, coat) : null };
    }

    private static Source Split(string text)
    {
        var result = new Source();
        var raw = text.Split('\n');
        for (int i = 0; i < raw.Length; i++)
        {
            // '#' starts a comment, except inside a color such as color=#ffcc00.
            var words = raw[i].Split((char[])[' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries)
                .TakeWhile(w => w[0] != '#').ToArray();
            if (words.Length == 0) continue;
            string start = raw[i][..(raw[i].Length - raw[i].TrimStart().Length)];
            if (start.Contains('\t')) throw new ModelException(i + 1, "indent with spaces, not tabs");
            result.Add(new(i + 1, start.Length, words));
        }
        return result;
    }

    private static ModelPart ReadPart(Source lines, ref int i, Line line, Dictionary<string, Material> materials)
    {
        string name = Word(line, 1, "a part name");
        var material = Find(line, 2, materials);
        float cell = 0.01f;
        bool solid = true;
        string? bone = null;
        foreach (var (key, value) in Settings(line, 3))
            switch (key, value)
            {
                case ("bone", _): bone = value; break;
                case ("cell", _): cell = Positive(line, value); break;
                case ("solid", "yes" or "no"): solid = value == "yes"; break;
                case ("solid", _): throw new ModelException(line.Number, "solid must be yes or no");
                default: throw new ModelException(line.Number, $"unknown setting '{key}'");
            }
        return new(name, material, cell, Combine(ReadChildren(lines, ref i, line)), solid, bone);
    }

    private static Material Find(Line line, int index, Dictionary<string, Material> materials) =>
        Word(line, index, "a material name") is var name && materials.TryGetValue(name, out var material) ? material
            : throw new ModelException(line.Number, $"material '{name}' is not defined above this line");

    private static List<SdfNode> ReadChildren(Source lines, ref int i, Line parent)
    {
        var children = new List<SdfNode>();
        if (i < lines.Count && lines[i].Indent > parent.Indent)
        {
            int indent = lines[i].Indent;
            while (i < lines.Count && lines[i].Indent > parent.Indent)
            {
                if (lines[i].Indent != indent) throw new ModelException(lines[i].Number, "indent does not match its siblings");
                children.Add(ReadNode(lines, ref i));
            }
        }
        if (children.Count == 0) throw new ModelException(parent.Number, $"'{parent.Words[0]}' needs indented shapes below it");
        return children;
    }

    private static SdfNode Combine(List<SdfNode> nodes) => nodes.Count == 1 ? nodes[0] : new Union(nodes);

    private static SdfNode ReadNode(Source lines, ref int i)
    {
        var line = lines[i++];
        int at = 1;
        float[] Take(int count)
        {
            var values = new float[count];
            for (int k = 0; k < count; k++) values[k] = Number(line, Word(line, at++, $"{count} number(s)"));
            return values;
        }
        float Size() { float v = Take(1)[0]; return v > 0 ? v : throw new ModelException(line.Number, "sizes must be above 0"); }
        Vector2[] Outline()
        {
            var corners = new List<Vector2>();
            while (at < line.Words.Length && line.Words[at] is not ("at" or "rot" or "scale" or "round")) corners.Add(new(Take(1)[0], Take(1)[0]));
            return corners.Count >= 3 ? [.. corners] : throw new ModelException(line.Number, "an outline needs 3 or more corners");
        }
        int Count(int min)
        {
            float v = Take(1)[0];
            return v >= min && v <= 256 && v == MathF.Floor(v) ? (int)v
                : throw new ModelException(line.Number, $"expected a whole number from {min} to 256");
        }

        SdfNode node = line.Words[0] switch
        {
            "sphere" => new Sphere(Size()),
            "box" => new Box(new(Size(), Size(), Size())),
            "cylinder" => new Cylinder(Size(), Size()),
            "log" => new Log(Size(), Size(), Count(0)),
            "capsule" => new Capsule(Size(), Size()),
            "torus" => new Torus(Size(), Size()),
            "limb" => new Limb(new(Take(1)[0], Take(1)[0], Take(1)[0]), Size(), new(Take(1)[0], Take(1)[0], Take(1)[0]), Size()),
            "plate" => new Plate(Size(), Outline()),
            "cone" => new Cone(Size(), MathF.Max(Take(1)[0], 0), Size()),
            "prism" => new Prism(Count(3), Size(), Size()),
            "pebble" => new Pebble(new(Size(), Size(), Size())),
            "rubble" => new Rubble(new(Size(), Size(), Size()), Count(1)),
            "thatch" => new Thatch(Size(), Size(), Size(), Size(), Size()),
            "like" => lines.Forms.TryGetValue(Word(line, at++, "the name of a form"), out var form) ? form : throw new ModelException(line.Number, $"there is no form '{line.Words[1]}' above this line"),
            "boards" => new Boards(Size(), Size(), Size(), Size()),
            "cask" => new Cask(Size(), Size(), Math.Min(Size(), 0.9f), Count(0)),
            "union" => new Union(ReadChildren(lines, ref i, line)),
            "subtract" => new Subtract(ReadChildren(lines, ref i, line)),
            "intersect" => new Intersect(ReadChildren(lines, ref i, line)),
            "smooth" => new SmoothUnion(Size(), ReadChildren(lines, ref i, line)),
            "both" => new Both(Combine(ReadChildren(lines, ref i, line))),
            "ring" => new Ring(Count(2), Combine(ReadChildren(lines, ref i, line))),
            "shell" => new Shell(Size(), Combine(ReadChildren(lines, ref i, line))),
            "rough" => new Rough(Size(), Size(), Combine(ReadChildren(lines, ref i, line))),
            "layers" => new Layered(Size(), Size(), Combine(ReadChildren(lines, ref i, line))),
            "row" => new Row(Count(1), Size(), Combine(ReadChildren(lines, ref i, line))),
            "fieldstone" => new Fieldstone(Size(), Size(), Combine(ReadChildren(lines, ref i, line))),
            "swoop" => new Swoop(Size(), Size(), Size(), Size(), Combine(ReadChildren(lines, ref i, line))),
            "sag" => new Sagging(Size(), Size(), Combine(ReadChildren(lines, ref i, line))),
            "crooked" => new Crooked(Size(), Size(), Combine(ReadChildren(lines, ref i, line))),
            "chips" => new Chipped(Size(), Size(), Combine(ReadChildren(lines, ref i, line))),
            var other => throw new ModelException(line.Number, $"unknown shape '{other}'"),
        };

        return ReadPlace(line, ref at, node);
    }

    /// <summary>at X Y Z rot X Y Z scale S round R</summary>
    private static SdfNode ReadPlace(Line line, ref int next, SdfNode node)
    {
        int at = next;
        float[] Take(int count)
        {
            var values = new float[count];
            for (int k = 0; k < count; k++) values[k] = Number(line, Word(line, at++, $"{count} number(s)"));
            return values;
        }
        float Size() { float v = Take(1)[0]; return v > 0 ? v : throw new ModelException(line.Number, "sizes must be above 0"); }
        Vector3 position = default, degrees = default;
        float scale = 1, round = 0;
        while (at < line.Words.Length)
        {
            string word = line.Words[at++];
            switch (word)
            {
                case "at": var p = Take(3); position = new(p[0], p[1], p[2]); break;
                case "rot": var r = Take(3); degrees = new(r[0], r[1], r[2]); break;
                case "scale": scale = Size(); break;
                case "round": round = Size(); break;
                default: throw new ModelException(line.Number, $"unexpected '{word}', expected at, rot, scale or round");
            }
        }
        next = at;
        if (round > 0) node = new Round(round, node);
        if (position == default && degrees == default && scale == 1) return node;
        var rad = degrees * (MathF.PI / 180);
        // Turn around X first, then Y, then Z.
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, rad.Z)
                     * Quaternion.CreateFromAxisAngle(Vector3.UnitY, rad.Y)
                     * Quaternion.CreateFromAxisAngle(Vector3.UnitX, rad.X);
        return new Placed(position, rotation, scale, node);
    }

    private static Material ReadMaterial(Line line)
    {
        var m = new Material(Word(line, 1, "a material name"), MaterialKind.Plain, new(0.5f));
        float? density = null;
        foreach (var (key, value) in Settings(line, 2))
            m = key switch
            {
                "kind" => Enum.TryParse<MaterialKind>(value, true, out var kind) && !char.IsDigit(value[0])
                    ? m with { Kind = kind }
                    : throw new ModelException(line.Number,
                        $"unknown kind '{value}', expected {string.Join(", ", Enum.GetNames<MaterialKind>()).ToLowerInvariant()}"),
                "color" => m with { Color = ReadColor(line, value) },
                "rough" => m with { Roughness = Math.Clamp(Number(line, value), 0.05f, 1) },
                "scale" => m with { Scale = Positive(line, value) },
                "density" => m with { Density = (density = Positive(line, value)).Value },
                "leaf" => Enum.TryParse<LeafShape>(value, true, out var leaf) && !char.IsDigit(value[0]) ? m with { Leaf = leaf }
                    : throw new ModelException(line.Number, "leaf must be beech, oak, lance, ivy, needle or straw"),
                "autumn" => m with { Autumn = value == "green" ? new(-1) : ReadColor(line, value) },
                "season" => m with { Ripens = value switch { "blossom" => 1, "fruit" => 2, _ => throw new ModelException(line.Number, "season must be blossom or fruit") } },
                "fur" => m with { Glow = MathF.Max(Number(line, value), 0) },
                "glow" => m with { Glow = MathF.Max(Number(line, value), 0) },
                _ => throw new ModelException(line.Number, $"unknown setting '{key}'"),
            };
        return density is null ? m with { Density = TypicalDensity(m.Kind) } : m;
    }

    /// <summary>Kilograms per cubic meter.</summary>
    private static float TypicalDensity(MaterialKind kind) => kind switch
    {
        MaterialKind.Metal => 7800,
        MaterialKind.Wood or MaterialKind.Planks or MaterialKind.Bark => 650,
        MaterialKind.Stone or MaterialKind.Brick or MaterialKind.Plaster or MaterialKind.Rock or MaterialKind.Glass or MaterialKind.Pane => 2500,
        MaterialKind.Leaf or MaterialKind.Cloth => 200,
        _ => 1000,
    };

    private static PointLight ReadLight(Line line)
    {
        float Axis(int k) => Number(line, Word(line, k, "x y z"));
        var light = new PointLight(new(Axis(1), Axis(2), Axis(3)), Vector3.One, 1);
        foreach (var (key, value) in Settings(line, 4))
            light = key switch
            {
                "color" => light with { Color = ReadColor(line, value) },
                "power" => light with { Power = Positive(line, value) },
                _ => throw new ModelException(line.Number, $"unknown setting '{key}'"),
            };
        return light;
    }

    private static IEnumerable<(string Key, string Value)> Settings(Line line, int from)
    {
        foreach (string word in line.Words.Skip(from))
        {
            int eq = word.IndexOf('=');
            if (eq <= 0 || eq == word.Length - 1) throw new ModelException(line.Number, $"expected key=value, got '{word}'");
            yield return (word[..eq], word[(eq + 1)..]);
        }
    }

    /// <summary>Reads #rrggbb and converts it from sRGB to the linear values lighting needs.</summary>
    private static Vector3 ReadColor(Line line, string text)
    {
        if (text.Length != 7 || text[0] != '#' ||
            !int.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb))
            throw new ModelException(line.Number, $"expected a color like #ffcc00, got '{text}'");
        static float Linear(int c) => MathF.Pow((c & 255) / 255f, 2.2f);
        return new(Linear(rgb >> 16), Linear(rgb >> 8), Linear(rgb));
    }

    private static string Word(Line line, int index, string what) => index < line.Words.Length
        ? line.Words[index] : throw new ModelException(line.Number, $"'{line.Words[0]}' is missing {what}");

    private static float Number(Line line, string text) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v)
            ? v : throw new ModelException(line.Number, $"expected a number, got '{text}'");

    private static float Positive(Line line, string text)
    {
        float v = Number(line, text);
        return v > 0 ? v : throw new ModelException(line.Number, "value must be above 0");
    }
}

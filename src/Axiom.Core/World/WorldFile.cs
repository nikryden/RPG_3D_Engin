using System.Globalization;
using System.Numerics;
using System.Text;

namespace Axiom.Core.World;

/// <summary>Reads and writes .world files. The format is described in docs/world-format.md.</summary>
public static class WorldFile
{
    public static void Save(WorldMap map, string path)
    {
        // Write next to the old file first: a crash halfway must not destroy a world.
        string fresh = path + ".new";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(fresh, Write(map));
        File.Move(fresh, path, overwrite: true);
    }

    public static WorldMap Load(string path) => Read(File.ReadAllText(path));

    public static string Write(WorldMap map)
    {
        var text = new StringBuilder();
        void Line(FormattableString line) => text.Append(line.ToString(CultureInfo.InvariantCulture)).Append('\n');
        Line($"world {map.Name}");
        Line($"hour {map.Hour:0.##}");
        Line($"season {World.Year.SeasonAt(map.Year).ToString().ToLowerInvariant()} {World.Year.PartAt(map.Year):0.###}");
        if (map.SeasonDays != 4) Line($"season-days {map.SeasonDays}");
        if (map.Weather != WeatherKind.Sunny) Line($"weather {map.Weather.ToString().ToLowerInvariant()}");
        if (map.Mud != WorldMap.UsualMud) Line($"mud {map.Mud:0.##}");
        Line($"start {map.Start.X:0.##} {map.Start.Y:0.##}");
        foreach (var t in map.Things.Values)
            Line($"thing {t.Model} at {t.X:0.###} {t.Above:0.###} {t.Z:0.###} turn {t.Turn:0.#} scale {t.Scale:0.###} {(t.Loose ? "loose" : "fixed")}");
        foreach (var (name, p) in map.Places) Line($"place {name} at {p.X:0.###} {p.Above:0.###} {p.Z:0.###} turn {p.Turn:0.#}");
        foreach (var n in map.Names.Values) Line($"name {n.Kind.ToString().ToLowerInvariant()} at {n.X:0.##} {n.Z:0.##} turn {n.Turn:0.#} {n.Text}");
        foreach (string name in map.People) Line($"person {name}");
        foreach (var (name, a) in map.Animals) Line($"animal {name} {a.Coat.ToString().ToLowerInvariant()} at {a.X:0.###} {a.Z:0.###} turn {a.Turn:0.#}");
        foreach (var (name, c) in map.Herds) Line($"herd {name} {c.Coat.ToString().ToLowerInvariant()} {c.Count} at {c.X:0.###} {c.Z:0.###} size {c.Width:0.##} {c.Depth:0.##} turn {c.Turn:0.#}");
        foreach (string line in map.Terrain.Land?.Plan.Write() ?? []) text.Append(line).Append('\n');
        foreach (var (x, z) in map.Cleared.Order()) Line($"cleared {x} {z}");
        foreach (var (key, tile) in map.Terrain.Edits.Tiles)
        {
            if (tile.IsEmpty) continue;
            Line($"ground {key.X} {key.Z}");
            Rows(text, "h", tile.Height, h => (int)MathF.Round(h * 1000), v => v.ToString(CultureInfo.InvariantCulture));
            Rows(text, "p", tile.Paint, p => p, v => v.ToString("x"));
            Rows(text, "w", tile.Water, w => w == 0 ? 0 : (int)MathF.Round(w * 1000) is not 0 and var mm ? mm : 1, v => v.ToString(CultureInfo.InvariantCulture));
            Rows(text, "f", tile.Flow, f => f, v => v.ToString("x"));
            Rows(text, "m", tile.Mud, m => m, v => v.ToString("x"));
        }
        return text.ToString();
    }

    /// <summary>One line per row: its number, the first used column, then the values. Empty rows are left out.</summary>
    private static void Rows<T, V>(StringBuilder text, string name, T[] values, Func<T, V> convert, Func<V, string> print) where V : struct
    {
        for (int z = 0; z < GroundTile.Side; z++)
        {
            V[] row = [.. values.Skip(z * GroundTile.Side).Take(GroundTile.Side).Select(convert)];
            int first = Array.FindIndex(row, v => !v.Equals(default(V))), last = Array.FindLastIndex(row, v => !v.Equals(default(V)));
            if (first < 0) continue;
            text.Append("  ").Append(name).Append(' ').Append(z).Append(' ').Append(first);
            for (int x = first; x <= last; x++) text.Append(' ').Append(print(row[x]));
            text.Append('\n');
        }
    }

    public static WorldMap Read(string text)
    {
        var map = new WorldMap();
        GroundTile? tile = null;
        Lands.LandPlan? plan = null;
        int number = 0;
        foreach (string line in text.Split('\n'))
        {
            number++;
            var w = line.Split((char[])[' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
            if (w.Length == 0 || w[0][0] == '#') continue;
            try
            {
                switch (w[0])
                {
                    case "world": map.Name = w[1]; break;
                    case "hour": map.Hour = Number(w[1]); break;
                    case "mud": map.Mud = Math.Clamp(Number(w[1]), 0, 1); break;
                    case "season":
                        map.Year = World.Year.At(Enum.TryParse<Season>(w[1], true, out var season) && !char.IsDigit(w[1][0]) ? season : throw new FormatException($"unknown season '{w[1]}'"), w.Length > 2 ? Number(w[2]) : 0.5f);
                        break;
                    case "season-days": map.SeasonDays = Math.Clamp((int)Number(w[1]), 1, 90); break;
                    case "weather":
                        map.Weather = Enum.TryParse<WeatherKind>(w[1], true, out var kind) && !char.IsDigit(w[1][0]) ? kind
                            : throw new FormatException($"unknown weather '{w[1]}'");
                        break;
                    case "start": map.Start = new(Number(w[1]), Number(w[2])); break;
                    case "thing": map.Things[map.NextId] = ReadThing(w); break;
                    case "place" when w[2] == "at": map.Places[w[1]] = new(Number(w[3]), Number(w[5]), w.Length > 6 ? Number(w[7]) : 0, Number(w[4])); break;
                    case "name" when w[2] == "at" && w[5] == "turn":
                        map.Names[map.Names.Count + 1] = Enum.TryParse<NameKind>(w[1], true, out var sort) && !char.IsDigit(w[1][0])
                            ? new(w.Length > 7 ? string.Join(' ', w[7..]) : throw new FormatException("the name is missing"), Number(w[3]), Number(w[4]), sort, Number(w[6])) : throw new FormatException($"unknown kind of name '{w[1]}'");
                        break;
                    case "person": map.People.Add(w[1]); break;
                    case "animal" when w[3] == "at":
                        map.Animals[w[1]] = Enum.TryParse<Beasts.Coat>(w[2], true, out var coat) && coat <= Beasts.Coat.BlackCat && !char.IsDigit(w[2][0])
                            ? new(coat, Number(w[4]), Number(w[5]), w.Length > 6 ? Number(w[7]) : 0) : throw new FormatException($"'{w[2]}' is not a dog or a cat");
                        break;
                    case "herd" when w[4] == "at" && w[7] == "size" && w[10] == "turn":
                        map.Herds[w[1]] = Enum.TryParse<Beasts.Coat>(w[2], true, out var hide) && hide is Beasts.Coat.RedCow or Beasts.Coat.PiedCow or Beasts.Coat.BrownCow or Beasts.Coat.Sheep or Beasts.Coat.PinkPig or Beasts.Coat.SaddlePig && !char.IsDigit(w[2][0])
                            ? new(hide, Math.Clamp(Whole(w[3]), 1, 40), Number(w[5]), Number(w[6]), Number(w[8]), Number(w[9]), Number(w[11])) : throw new FormatException($"'{w[2]}' is neither a cow, a sheep nor a pig");
                        break;
                    case "land": (plan ??= new()).Read(w); break;
                    case "cleared": map.Cleared.Add((Whole(w[1]), Whole(w[2]))); break;
                    case "ground": map.Terrain.Edits[(Whole(w[1]), Whole(w[2]))] = tile = new(); break;
                    case "h" or "p" or "w" or "f" or "m" when tile is null: throw new FormatException("it must come after a ground line");
                    case "h": ReadRow(w, tile.Height, v => Whole(v) / 1000f); break;
                    case "p": ReadRow(w, tile.Paint, v => ulong.Parse(v, NumberStyles.AllowHexSpecifier)); break;
                    case "w": ReadRow(w, tile.Water, v => Whole(v) / 1000f); break;
                    case "f": ReadRow(w, tile.Flow, v => ushort.Parse(v, NumberStyles.AllowHexSpecifier)); break;
                    case "m": ReadRow(w, tile.Mud, v => byte.Parse(v, NumberStyles.AllowHexSpecifier)); break;
                    default: throw new FormatException($"unknown word '{w[0]}'");
                }
            }
            catch (Exception e) when (e is FormatException or IndexOutOfRangeException or OverflowException)
            {
                throw new InvalidDataException($"line {number}: {(e is FormatException ? e.Message : "a value is missing or out of range")}");
            }
        }
        if (plan is not null) map.Terrain.Follow(plan);
        return map;
    }

    private static Thing ReadThing(string[] w)
    {
        var thing = new Thing(w[1], 0, 0);
        for (int i = 2; i < w.Length; i++)
            thing = w[i] switch
            {
                "at" => thing with { X = Number(w[++i]), Above = Number(w[++i]), Z = Number(w[++i]) },
                "turn" => thing with { Turn = Number(w[++i]) },
                "scale" => thing with { Scale = Number(w[++i]) is > 0 and var s ? s : throw new FormatException("scale must be above 0") },
                "loose" => thing with { Loose = true },
                "fixed" => thing with { Loose = false },
                _ => throw new FormatException($"unknown word '{w[i]}'"),
            };
        return thing;
    }

    private static void ReadRow<T>(string[] w, T[] values, Func<string, T> parse)
    {
        int z = Whole(w[1]), x = Whole(w[2]);
        if (z is < 0 or >= GroundTile.Side || x < 0 || x + w.Length - 3 > GroundTile.Side) throw new FormatException("the row does not fit in its chunk");
        for (int i = 3; i < w.Length; i++) values[z * GroundTile.Side + x + i - 3] = parse(w[i]);
    }

    private static float Number(string s) => float.Parse(s, CultureInfo.InvariantCulture) is var v && float.IsFinite(v) ? v : throw new FormatException($"'{s}' is not a number");
    private static int Whole(string s) => int.Parse(s, CultureInfo.InvariantCulture);
}

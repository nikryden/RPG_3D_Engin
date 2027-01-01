using System.Globalization;
using System.Numerics;

namespace Axiom.Core.World.Lands;

/// <summary>A sea or a lake with an outline. The level is the height of its surface in the world, and the depth that of the middle.</summary>
public sealed record WaterPlan(bool Sea, float Level, float Depth, Vector2[] Shore);
/// <summary>A river from its source to its mouth. Rise is how far a source that is not in a lake lies above the mouth.</summary>
public sealed record RiverPlan(float Width, float Depth, float Rise, Vector2[] Line);
/// <summary>A mountain. Several that stand close to each other become a range.</summary>
public sealed record PeakPlan(Vector2 At, float Height, float Radius);
/// <summary>A forest. Thick is 0 to 1, and Needles the share of pines.</summary>
public sealed record WoodPlan(float Thick, float Needles, Vector2[] Edge);
public sealed record FieldPlan(Vector2[] Edge);
/// <summary>Ground that is worn or paved: a market square, a farm yard, the mud of a pig pen.</summary>
public sealed record YardPlan(Paint Kind, Vector2[] Edge);
/// <summary>A rectangle of level ground for one building. Its depth runs along the way the building looks.</summary>
public sealed record PlotPlan(Vector2 At, Vector2 Size, float Turn);
/// <summary>A road, of beaten earth or of cobble.</summary>
public sealed record RoadPlan(bool Cobble, float Width, Vector2[] Line);
/// <summary>Level ground without trees, for a village or a castle. Lift raises it above the land around, as a hill for a castle.</summary>
public sealed record SitePlan(Vector2 At, float Radius, float Lift);

/// <summary>
/// A whole land in a few lines: seas, lakes, rivers, mountains, forests and roads. <see cref="LandShape"/> makes ground out of it.
/// Without a plan the land is endless hills.
/// </summary>
public sealed class LandPlan
{
    public List<WaterPlan> Waters { get; } = [];
    public List<RiverPlan> Rivers { get; } = [];
    public List<PeakPlan> Peaks { get; } = [];
    public List<WoodPlan> Woods { get; } = [];
    public List<FieldPlan> Fields { get; } = [];
    public List<YardPlan> Yards { get; } = [];
    public List<PlotPlan> Plots { get; } = [];
    public List<RoadPlan> Roads { get; } = [];
    public List<SitePlan> Sites { get; } = [];
    /// <summary>Land in the middle of water: where, and how far to its shore.</summary>
    public List<(Vector2 At, float Radius)> Islands { get; } = [];
    /// <summary>Where the endless hills stay as they were, with all that was built on them: the middle and how far. A radius of 0 is nowhere.</summary>
    public (Vector2 At, float Radius) Old { get; set; }
    /// <summary>What the map shows: the corners in the northwest and the southeast.</summary>
    public (Vector2 Low, Vector2 High) Sheet { get; set; }

    /// <summary>Reads one line of a world file. The first word, "land", is already known.</summary>
    public void Read(string[] w)
    {
        float N(int i) => float.Parse(w[i], CultureInfo.InvariantCulture) is var v && float.IsFinite(v) ? v : throw new FormatException($"'{w[i]}' is not a number");
        Vector2[] Points(int from, int least)
        {
            if ((w.Length - from) % 2 != 0) throw new FormatException("a point needs two numbers");
            if (w.Length - from < least * 2) throw new FormatException($"it needs {least} points or more");
            return [.. Enumerable.Range(0, (w.Length - from) / 2).Select(i => new Vector2(N(from + i * 2), N(from + i * 2 + 1)))];
        }
        switch (w[1])
        {
            case "sheet": Sheet = (new(N(2), N(3)), new(N(4), N(5))); break;
            case "old": Old = (new(N(2), N(3)), N(4)); break;
            case "sea" or "lake": Waters.Add(new(w[1] == "sea", N(2), N(3), Points(4, 3))); break;
            case "island": Islands.Add((new(N(2), N(3)), N(4))); break;
            case "river": Rivers.Add(new(N(2), N(3), N(4), Points(5, 2))); break;
            case "peak": Peaks.Add(new(new(N(2), N(3)), N(4), N(5) is > 1 and var radius ? radius : throw new FormatException("the radius is too small"))); break;
            case "wood": Woods.Add(new(N(2), N(3), Points(4, 3))); break;
            case "field": Fields.Add(new(Points(2, 3))); break;
            case "yard": Yards.Add(new(w[2] switch { "earth" => Paint.Earth, "cobble" => Paint.Cobble, "mud" => Paint.Mud, "meadow" => Paint.Meadow, _ => throw new FormatException($"unknown yard '{w[2]}'") }, Points(3, 3))); break;
            case "plot": Plots.Add(new(new(N(2), N(3)), N(4) > 0 && N(5) > 0 ? new(N(4), N(5)) : throw new FormatException("a plot needs a size"), N(6))); break;
            case "road": Roads.Add(new(w[2] == "cobble" || (w[2] == "earth" ? false : throw new FormatException($"unknown road '{w[2]}'")), N(3), Points(4, 2))); break;
            case "site": Sites.Add(new(new(N(2), N(3)), N(4), w.Length > 5 ? N(5) : 0)); break;
            default: throw new FormatException($"unknown word '{w[1]}'");
        }
    }

    /// <summary>The lines of a world file.</summary>
    public IEnumerable<string> Write()
    {
        static string L(FormattableString s) => "land " + s.ToString(CultureInfo.InvariantCulture);
        static string P(Vector2[] points) => string.Join(' ', points.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.X:0.#} {p.Y:0.#}")));
        yield return L($"sheet {Sheet.Low.X:0.#} {Sheet.Low.Y:0.#} {Sheet.High.X:0.#} {Sheet.High.Y:0.#}");
        if (Old.Radius > 0) yield return L($"old {Old.At.X:0.#} {Old.At.Y:0.#} {Old.Radius:0.#}");
        foreach (var a in Waters) yield return L($"{(a.Sea ? "sea" : "lake")} {a.Level:0.##} {a.Depth:0.##} {P(a.Shore)}");
        foreach (var (at, radius) in Islands) yield return L($"island {at.X:0.#} {at.Y:0.#} {radius:0.#}");
        foreach (var a in Rivers) yield return L($"river {a.Width:0.##} {a.Depth:0.##} {a.Rise:0.##} {P(a.Line)}");
        foreach (var a in Peaks) yield return L($"peak {a.At.X:0.#} {a.At.Y:0.#} {a.Height:0.#} {a.Radius:0.#}");
        foreach (var a in Woods) yield return L($"wood {a.Thick:0.##} {a.Needles:0.##} {P(a.Edge)}");
        foreach (var a in Fields) yield return L($"field {P(a.Edge)}");
        foreach (var a in Yards) yield return L($"yard {a.Kind.ToString().ToLowerInvariant()} {P(a.Edge)}");
        foreach (var a in Plots) yield return L($"plot {a.At.X:0.#} {a.At.Y:0.#} {a.Size.X:0.#} {a.Size.Y:0.#} {a.Turn:0.#}");
        foreach (var a in Roads) yield return L($"road {(a.Cobble ? "cobble" : "earth")} {a.Width:0.##} {P(a.Line)}");
        foreach (var a in Sites) yield return L($"site {a.At.X:0.#} {a.At.Y:0.#} {a.Radius:0.#} {a.Lift:0.#}");
    }
}

using System.Numerics;

namespace Axiom.Core.Charts;

/// <summary>
/// Letters as a hand draws them. Each is a few strokes on a grid 4 wide and 6 high, with two digits for a point: across,
/// then down. Strokes that begin with ~ are round.
/// </summary>
internal static class Letters
{
    private static readonly Dictionary<char, string> Shapes = new()
    {
        ['A'] = "06 20 46|14 34", ['B'] = "00 06|~00 20 31 22 03|~03 33 44 35 06", ['C'] = "~41 20 02 04 26 45", ['D'] = "00 06|~00 20 42 44 26 06",
        ['E'] = "30 00 06 36|03 23", ['F'] = "30 00 06|03 23", ['G'] = "~41 20 02 04 26 45|45 43 23", ['H'] = "00 06|40 46|03 43", ['I'] = "00 06",
        ['J'] = "~30 34 26 05", ['K'] = "00 06|40 03 46", ['L'] = "00 06 36", ['M'] = "06 00 23 40 46", ['N'] = "06 00 46 40",
        ['O'] = "~20 02 04 26 44 42 20", ['P'] = "00 06|~00 20 31 32 23 03", ['Q'] = "~20 02 04 26 44 42 20|34 46", ['R'] = "00 06|~00 20 31 32 23 03|13 46",
        ['S'] = "~41 20 01 12 34 45 26 05", ['T'] = "00 40|20 26", ['U'] = "~00 04 26 44 40", ['V'] = "00 26 40", ['W'] = "00 16 22 36 40", ['X'] = "00 46|40 06",
        ['Y'] = "00 23 40|23 26", ['Z'] = "00 40 06 46", ['0'] = "~20 02 04 26 44 42 20", ['1'] = "01 10 16", ['2'] = "~01 20 41 33 06|06 46",
        ['3'] = "~01 20 41 23|~23 44 26 05", ['4'] = "36 30 04 44", ['5'] = "40 00 03|~03 33 44 26 05", ['6'] = "~30 02 04 26 44 33 04", ['7'] = "00 40 16",
        ['8'] = "~20 01 23 45 26 05 23 41 20", ['9'] = "~42 23 02 20 42 44 26", ['-'] = "03 23", ['\''] = "10 01", ['.'] = "05 06", ['&'] = "~46 11 20 31 04 26 44",
    };

    /// <summary>What stands above Å, Ä, Ö and É, and the letter below.</summary>
    private static readonly Dictionary<char, (char Letter, string Above)> Marks = new()
    {
        ['Å'] = ('A', "ring"), ['Ä'] = ('A', "dots"), ['Ö'] = ('O', "dots"), ['Ü'] = ('U', "dots"), ['É'] = ('E', "line"), ['È'] = ('E', "line"),
    };

    /// <summary>Everything that can be written. Other letters are left out.</summary>
    public static bool Knows(char c) => c == ' ' || Shapes.ContainsKey(char.ToUpperInvariant(c)) || Marks.ContainsKey(char.ToUpperInvariant(c));

    /// <summary>
    /// All strokes of a text. Origin is the middle of its foot, size the height of a capital in pixels. Small letters are
    /// smaller capitals. Lean makes them slant, and wander lets the line go up and down a little.
    /// </summary>
    public static List<Vector2[]> Lay(string text, Vector2 origin, float size, float turn = 0, float lean = 0, float space = 1, float wander = 0)
    {
        var strokes = new List<Vector2[]>();
        float x = 0;
        int number = 0;
        foreach (char c in text)
        {
            char big = char.ToUpperInvariant(c);
            float high = size * (char.IsLower(c) ? 0.76f : 1), step = high / 6;
            number++;
            if (c == ' ') { x += size * 0.55f * space; continue; }
            if (!Knows(c)) continue;
            var (letter, above) = Marks.TryGetValue(big, out var mark) ? mark : (big, "");
            float widest = 0, off = wander * size * MathF.Sin(number * 2.4f + text.Length);
            foreach (string stroke in Shapes[letter].Split('|'))
            {
                var points = stroke.TrimStart('~').Split(' ').Select(p => new Vector2(p[0] - '0', p[1] - '0')).ToArray();
                widest = MathF.Max(widest, points.Max(p => p.X));
                if (stroke[0] == '~') points = Pen.Smooth(points);
                Add(points);
            }
            if (above == "dots") { Add([new(0.9f, -1.5f), new(1.1f, -1.2f)]); Add([new(2.9f, -1.5f), new(3.1f, -1.2f)]); }
            else if (above == "ring") Add(Pen.Smooth([new(2, -0.4f), new(1.2f, -1.1f), new(2, -1.9f), new(2.8f, -1.1f), new(2, -0.4f)]));
            else if (above == "line") Add([new(1.2f, -0.8f), new(2.6f, -1.8f)]);
            x += (widest * 0.92f + 1.9f * space) * step;

            void Add(Vector2[] points)
            {
                for (int i = 0; i < points.Length; i++)
                    points[i] = new(x + points[i].X * step * 0.92f + (6 - points[i].Y) * step * lean, off - (6 - points[i].Y) * step);
                strokes.Add(points);
            }
        }
        float middle = (x - 1.9f * space * size / 6) / 2;
        var spin = Matrix3x2.CreateRotation(turn);
        foreach (var points in strokes)
            for (int i = 0; i < points.Length; i++) points[i] = origin + Vector2.Transform(points[i] - new Vector2(middle, 0), spin);
        return strokes;
    }

    /// <summary>Writes with a bit of clear paper around, so it can be read on top of a drawing.</summary>
    public static void Write(Pen pen, List<Vector2[]> strokes, float wide, Vector3 ink, Vector3 paper, float halo = 0.75f)
    {
        if (halo > 0)
            foreach (var points in strokes)
                for (int i = 1; i < points.Length; i++) pen.Line(points[i - 1], points[i], wide * 4.2f, wide * 4.2f, paper, halo);
        foreach (var points in strokes) pen.Write(points, wide, ink, 0.92f);
    }
}

using System.Numerics;
using Axiom.Core.Imaging;
using Axiom.Core.World;

namespace Axiom.Core.Charts;

public enum ChartStyle
{
    /// <summary>An old map on parchment, for the game.</summary>
    Parchment,
    /// <summary>Heights, a grid and the way water runs, for building.</summary>
    Survey,
}

/// <summary>
/// Draws a world as a map. Nothing is drawn by hand: shores, woods, hills and houses come from the world itself, so the map
/// is always right.
/// </summary>
public sealed partial class Chart
{
    private static readonly Vector3 Ink = new(0.17f, 0.12f, 0.09f), Paper = new(0.90f, 0.83f, 0.66f), Blue = new(0.17f, 0.29f, 0.38f), Red = new(0.62f, 0.17f, 0.10f);

    private readonly Land land;
    private readonly Pen pen;
    private readonly Symbols symbols;
    private readonly ChartStyle style;
    private readonly float unit;

    private Chart(Land land, int width, int height, ChartStyle style)
    {
        (this.land, this.style, unit) = (land, style, height / 1000f);
        pen = new(width, height);
        symbols = new(pen, unit, Ink);
    }

    /// <summary>
    /// Prepares a map. RoomOf tells how large the rooms below a roof are, for floor plans. What is returned draws it, which takes about half a second and may happen on any thread. Height is in
    /// pixels, and the width follows from the area.
    /// </summary>
    public static Func<Image> Prepare(WorldMap map, ChartArea area, int height, ChartStyle style, Func<string, Vector4?>? roomOf = null)
    {
        var land = Land.Of(map, area, roomOf);
        int width = Math.Max((int)(height * area.Wide / area.High), 16);
        return () => new Chart(land, width, height, style).Draw();
    }

    private bool Old => style == ChartStyle.Parchment;

    private Image Draw()
    {
        land.Survey(pen.Width, pen.Height);
        Lay();
        if (Old) ChooseCorner();
        Wash();
        pen.Keep();
        if (!Old) { Grid(); Heights(); }
        Water();
        if (Far) Roads();
        Fences();
        Standing();
        if (!Old) Streams();
        Names();
        if (Old) { Corner(); Tear(); } else Margins();
        return pen.Picture();
    }

    private static float Cloud(float x, float y, float layer) => Noise.Gradient(new(x, y, layer)) + 0.5f * Noise.Gradient(new(x * 2.1f, y * 2.1f, layer + 7)) + 0.25f * Noise.Gradient(new(x * 4.3f, y * 4.3f, layer + 19));

    /// <summary>The paper, and thin colors on it.</summary>
    private void Wash() => Parallel.For(0, pen.Height, y =>
    {
        for (int x = 0; x < pen.Width; x++)
        {
            float u = x / unit, v = y / unit;
            float stain = Cloud(u / 210, v / 210, 3), fiber = Noise.Gradient(new(u / 2.6f, v / 9, 40)) + Noise.Gradient(new(u / 11, v / 2.3f, 60));
            var paper = Paper * (1 + 0.075f * stain + 0.018f * fiber);
            paper = Vector3.Lerp(paper, new(0.78f, 0.66f, 0.45f), Math.Clamp(stain * 0.55f - 0.08f, 0, 0.4f));
            if (!Old) paper = Vector3.Lerp(paper, new(0.95f, 0.92f, 0.83f), 0.65f);
            float depth = land.At(land.Depth, x, y);
            if (land.At(land.Wet, x, y) <= 0)
            {
                // Light comes from the upper left, as on every map.
                var slope = land.Slope(land.Ground, x, y) / land.Meters;
                paper *= 1 - Math.Clamp(Vector2.Dot(slope, new(0.6f, 0.8f)) * -(Old ? 0.30f : 0.42f), -0.05f, 0.16f);
                float blot = 0.8f + 0.5f * Cloud(u / 40, v / 40, 9);
                paper = Vector3.Lerp(paper, new(0.72f, 0.56f, 0.36f), Terrain.Smooth(0.25f, 0.6f, land.At(land.Path, x, y)) * 0.5f * blot);
                paper = Vector3.Lerp(paper, new(0.93f, 0.84f, 0.58f), Terrain.Smooth(0.25f, 0.6f, land.At(land.Sand, x, y)) * 0.5f * blot);
                float field = Terrain.Smooth(0.3f, 0.6f, land.At(land.Field, x, y));
                paper = Vector3.Lerp(paper, new(0.80f, 0.62f, 0.27f), field * 0.5f * blot);
                float furrow = MathF.Abs(MathF.IEEERemainder(v + 0.8f * Noise.Gradient(new(u / 14, v / 14, 5)), 5.2f));
                paper = Vector3.Lerp(paper, Ink, field * 0.55f * Math.Clamp(1.1f - furrow * unit, 0, 1));
            }
            else
            {
                float shore = land.At(land.Shore, x, y) / unit, blot = 1 + 0.35f * Cloud(u / 60, v / 60, 14);
                paper = Vector3.Lerp(paper, new(0.40f, 0.55f, 0.58f), (0.26f + 0.34f * MathF.Exp(-shore / 9) + 0.10f * Math.Clamp(depth / 4, 0, 1)) * blot);
            }
            pen.Sheet[y * pen.Width + x] = new(paper, 1);
        }
    });

    /// <summary>Lines where a value passes a limit. Wide is in units.</summary>
    private float Edge(float[] values, float limit, float x, float y, float wide)
    {
        float value = land.At(values, x, y) - limit;
        float slope = land.Slope(values, x, y).Length();
        return slope < 1e-5f ? 0 : Math.Clamp(wide * unit / 2 + 0.6f - MathF.Abs(value) / slope, 0, 1);
    }

    /// <summary>The line of the shore, with fainter ones following it, and dots where the bottom is near.</summary>
    private void Water()
    {
        Parallel.For(0, pen.Height, y =>
        {
            for (int x = 0; x < pen.Width; x++)
            {
                float u = x / unit, v = y / unit, shake = Noise.Gradient(new(u / 9, v / 9, 21));
                float path = Edge(land.Path, 0.42f, x, y, 0.9f);
                if (path > 0 && land.At(land.Wet, x, y) < -0.1f) pen.Dab(x, y, Ink, path * Math.Clamp(1.4f * Noise.Gradient(new(u / 5, v / 5, 33)) + 0.38f, 0, 0.75f));
                float line = Edge(land.Wet, 0, x, y, 1.9f + 1.2f * shake);
                if (line > 0) pen.Dab(x, y, Old ? Ink : Blue, line * 0.95f);
                float shore = land.At(land.Shore, x, y) / unit;
                if (shore <= 1) continue;
                for (int k = 1; k <= 3; k++)
                {
                    float at = k * 5.2f - 0.6f + shake;
                    pen.Dab(x, y, Blue, Math.Clamp(1 - MathF.Abs(shore - at) * unit, 0, 1) * (0.62f - 0.15f * k) * Math.Clamp(0.75f + 1.6f * Noise.Gradient(new(u / 22, v / 22, 50 + k)), 0, 1));
                }
            }
        });
        Everywhere(6.5f, 71, (at, dice) =>
        {
            float shore = land.At(land.Shore, at) / unit, sand = land.At(land.Wet, at) < -0.05f ? land.At(land.Sand, at) : 0;
            if (sand > 0.35f && dice.NextSingle() < 0.5f || shore is > 17 and < 34 && dice.NextSingle() < 0.16f)
                pen.Line(at, at + new Vector2(0.5f, 0.3f) * unit, 1.3f * unit, 1.1f * unit, Ink, 0.55f);
        });
    }

    /// <summary>A place in every cell of a grid, moved a little. The same sheet always gives the same places.</summary>
    private void Everywhere(float step, int salt, Action<Vector2, Random> draw)
    {
        // The grid belongs to the world and not to the sheet, so nothing jumps when the sheet moves.
        float meters = step * unit * land.Meters;
        var corner = land.Area.Corner / meters;
        for (int j = (int)MathF.Floor(corner.Y); j <= (land.Area.Corner.Y + land.Area.High) / meters; j++)
            for (int i = (int)MathF.Floor(corner.X); i <= (land.Area.Corner.X + land.Area.Wide) / meters; i++)
            {
                var dice = Chance.At(salt, i, j);
                draw(land.Pixel(new Vector2(i + 0.15f + 0.7f * dice.NextSingle(), j + 0.15f + 0.7f * dice.NextSingle()) * meters), dice);
            }
    }

    private void Fences()
    {
        foreach (var thing in land.Things)
        {
            bool wall = thing.Model is "garden/wall", hedge = thing.Model is "garden/hedge", rail = thing.Model is "farm/rail";
            if (!wall && !hedge && !rail && thing.Model is not ("garden/wattle" or "fence")) continue;
            float turn = thing.Turn * MathF.PI / 180;
            var half = new Vector2(MathF.Cos(turn), -MathF.Sin(turn)) * thing.Scale * (rail ? 1.5f : 1) / land.Meters;
            var at = land.Pixel(new(thing.X, thing.Z));
            pen.Line(at - half, at + half, (wall ? 2.4f : 1.2f) * unit, (wall ? 2.4f : 1.2f) * unit, Ink, 0.8f);
            if (!wall && !hedge) pen.Line(at - new Vector2(0, 2) * unit, at + new Vector2(0, 1.6f) * unit, 1.3f * unit, 1.3f * unit, Ink, 0.8f);
        }
    }

    /// <summary>Where names, the compass and the scale will be, so that no tree is half below them.</summary>
    private readonly List<(Vector2 Low, Vector2 High)> kept = [];

    private bool Kept(Vector2 at, float far) => kept.Exists(k => at.X > k.Low.X - far * unit && at.X < k.High.X + far * unit && at.Y > k.Low.Y - 8 * unit && at.Y < k.High.Y + (far + 12) * unit);

    /// <summary>Everything that stands up: hills, trees and houses, from the back to the front, so that they cover each other.</summary>
    private void Standing()
    {
        var all = new List<(Vector2 Foot, Action Draw)>();
        var houses = land.Things.Where(t => t.Model.EndsWith("-roof") && !t.Model.StartsWith("town/church")).Select(t => (Thing: t, At: land.Pixel(new(t.X, t.Z)))).ToList();
        // On a sheet of many kilometers a house is still large enough to be seen.
        float House(Thing t) => MathF.Max((t.Model.Contains("barn") ? 12.5f : 9.5f) * t.Scale / land.Meters / unit, t.Model.Contains("barn") ? 28 : 22);
        // For building it matters where the walls are.
        bool plans = !Old && land.Rooms.Count > 0 && land.Area.High < 420;
        var towns = Far ? Towns(all) : [];
        if (Far) { }
        else if (plans) foreach (var room in land.Rooms) symbols.Plan(Corners(room), Corners(room with { Size = room.Size with { Y = 0 } }));
        else foreach (var (t, at) in houses)
            all.Add((at + new Vector2(0, 0.4f * House(t) * unit), () => symbols.House(at, House(t), MathF.Abs(MathF.Sin(t.Turn * MathF.PI / 180)) > 0.7f, t.Model.Contains("barn"))));
        if (!Far && !plans)
            foreach (var t in land.Things.Where(t => t.Model == "town/church")) all.Add((land.Pixel(new(t.X, t.Z)), () => symbols.Church(land.Pixel(new(t.X, t.Z)), MathF.Max(26 / land.Meters / unit, 34))));
        foreach (var t in land.Things.Where(t => t.Model == "well" && !Far)) all.Add((land.Pixel(new(t.X, t.Z)), () => symbols.Well(land.Pixel(new(t.X, t.Z)))));

        bool Free(Vector2 at, float far) => Far ? !Kept(at, far) && towns.All(t => Vector2.Distance(t.At, at) > (far + t.Size * 0.55f) * unit) : !Kept(at, far) && houses.All(h => Vector2.Distance(h.At, at) > (far + House(h.Thing) * 0.55f) * unit);
        if (Old) Hills(all, Free);
        if (Far) Forests(all, Free); else Trees(all, Free);
        Everywhere(46, 5, (at, dice) =>
        {
            if (Old && dice.NextSingle() < 0.35f && land.At(land.Wet, at) < -0.2f && land.At(land.Path, at) < 0.1f && land.At(land.Field, at) < 0.05f && Free(at, 14)) all.Add((at - new Vector2(0, 9 * unit), () => symbols.Tuft(at, dice)));
        });
        foreach (var (_, draw) in all.OrderBy(a => a.Foot.Y)) draw();
    }

    private Vector2[] Corners(Room room)
    {
        var (sin, cos) = MathF.SinCos(room.Turn);
        return [.. ((ReadOnlySpan<Vector2>)[new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)]).ToArray().Select(c => c * new Vector2(room.Size.X, room.Size.Y) / 2)
            .Select(c => land.Pixel(new(room.At.X + c.X * cos + c.Y * sin, room.At.Z - c.X * sin + c.Y * cos)))];
    }

    private void Hills(List<(Vector2, Action)> all, Func<Vector2, float, bool> free)
    {
        // A hill is what rises above the land around it.
        var around = land.Blur(land.Blur(land.Ground, (int)(38 * unit / Land.Cell)), (int)(38 * unit / Land.Cell));
        float meters = land.Meters * unit, middle = land.Ground.Average(); // meters per unit
        Everywhere(37, 11, (at, dice) =>
        {
            // The highest place nearby.
            for (int i = 0; i < 24; i++)
            {
                var next = at + new Vector2(dice.NextSingle() - 0.5f, dice.NextSingle() - 0.5f) * 24 * unit;
                if (land.At(land.Ground, next) > land.At(land.Ground, at)) at = next;
            }
            // High and steep land counts too, or a long slope would look flat.
            float rise = land.At(land.Ground, at) - land.At(around, at) + 0.16f * MathF.Max(land.At(land.Ground, at) - middle, 0) + 5 * land.Slope(land.Ground, at.X, at.Y).Length() / land.Meters;
            if (rise < 2.0f + 3 * meters) return;
            float high = Math.Clamp(17 + rise * 3.4f / MathF.Max(meters, 0.3f) * 0.3f, 18, 50) * (0.88f + 0.24f * dice.NextSingle()), wide = high * (1.15f + 0.3f * dice.NextSingle());
            var foot = at + new Vector2(0, 0.45f * high * unit);
            for (int i = -2; i <= 2; i++)
                if (land.At(land.Wet, foot + new Vector2(i * 0.27f * wide * unit, 0)) > -0.3f || land.At(land.Wet, foot + new Vector2(i * 0.15f * wide * unit, -0.45f * high * unit)) > -0.3f) return;
            if (land.At(land.Path, foot) > 0.15f || !free(at, 40)) return;
            all.Add((foot, () => symbols.Hill(foot, high, wide, dice)));
        });
    }

    private void Trees(List<(Vector2, Action)> all, Func<Vector2, float, bool> free)
    {
        var taken = new HashSet<(int, int)>();
        bool dots = !Old && land.Area.High > 600;
        float room = Old ? 11.5f : dots ? 5 : 8, size = Old ? 21 : 13;
        void Tree(string kind, float x, float z, float scale)
        {
            var at = land.Pixel(new(x, z));
            if (at.X < -30 || at.Y < -30 || at.X > pen.Width + 30 || at.Y > pen.Height + 60) return;
            if (!taken.Add(((int)(at.X / (room * unit)), (int)(at.Y / (room * unit)))) || !free(at, 5)) return;
            var dice = Chance.At(17, (int)(x * 10), (int)(z * 10));
            float big = size * Math.Clamp(scale, 0.8f, 1.3f) * (0.9f + 0.2f * dice.NextSingle()) * (kind == "great-oak" ? 1.5f : 1);
            all.Add((at, () => { if (dots) symbols.Dot(at, kind == "pine"); else if (kind == "pine") symbols.Needles(at, big, dice); else symbols.Leafy(at, big * (kind == "birch" ? 0.85f : 1), dice); }));
        }
        foreach (var t in land.Things) if (t.Model is "oak" or "great-oak" or "birch" or "pine") Tree(t.Model, t.X, t.Z, t.Scale);
        var (low, high) = (WorldMap.ChunkOf(land.Area.Corner.X, land.Area.Corner.Y), WorldMap.ChunkOf(land.Area.From(Vector2.One).X, land.Area.From(Vector2.One).Y));
        // Over many kilometers one tree of many is enough.
        int step = Math.Max((high.Z - low.Z) / 48, 1);
        var keys = new List<(int X, int Z)>();
        for (int z = low.Z; z <= high.Z; z += step)
            for (int x = low.X; x <= high.X; x += step) keys.Add((x, z));
        foreach (var items in keys.AsParallel().AsOrdered().Select(k => Scenery.ForChunk(land.Terrain, k.X, k.Z)))
            foreach (var item in items)
                if (item.Kind < SceneryKind.Shrub && !land.Cleared.Contains(item.Cell) && land.At(land.Wet, land.Pixel(new(item.Position.X, item.Position.Z))) < -0.1f)
                    Tree(item.Model, item.Position.X, item.Position.Z, item.Scale);
    }

    /// <summary>Lays out all names before anything is drawn.</summary>
    private void Lay()
    {
        foreach (var name in land.Names)
        {
            var (size, ink, lean, space) = name.Kind switch
            {
                NameKind.Water => (15f, Blue, 0.22f, 1.25f), NameKind.Wood => (15f, new Vector3(0.20f, 0.29f, 0.15f), 0.1f, 1.3f),
                NameKind.Hill => (15f, Ink, 0f, 1.2f), NameKind.Land => (25f, Red, 0f, 3.2f), NameKind.Farm => (12.5f, new Vector3(0.36f, 0.22f, 0.10f), 0.08f, 1.15f), _ => (21f, Ink, 0f, 1.1f),
            };
            var strokes = Letters.Lay(name.Text, land.Pixel(new(name.X, name.Z)) + new Vector2(0, size / 2 * unit), size * unit, -name.Turn * MathF.PI / 180, lean, space, Old ? 0.05f : 0);
            // From far away only villages, farms and whole lands have names.
            if (strokes.Count == 0 || land.Area.High > 900 && name.Kind is not (NameKind.Town or NameKind.Land or NameKind.Farm)) continue;
            names.Add((strokes, size, ink, name.Kind == NameKind.Land ? 0.35f : 0.8f));
            // The names of whole lands are wide, and trees may stand in between.
            if (name.Kind == NameKind.Land) continue;
            var all = strokes.SelectMany(p => p).ToList();
            if (MathF.Abs(name.Turn) < 20) kept.Add((all.Aggregate(Vector2.Min), all.Aggregate(Vector2.Max)));
        }
    }

    private readonly List<(List<Vector2[]> Strokes, float Size, Vector3 Ink, float Halo)> names = [];

    private void Names()
    {
        foreach (var (strokes, size, ink, halo) in names)
            Letters.Write(pen, strokes, size * 0.105f * unit, ink, pen.At(strokes[0][0]) * 0.3f + Paper * 0.72f, halo);
    }
}

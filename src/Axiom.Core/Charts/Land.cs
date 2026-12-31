using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Core.Charts;

/// <summary>A part of the world on a sheet of paper. North (-Z) is up and east (+X) is right.</summary>
public readonly record struct ChartArea(Vector2 Middle, float Wide, float High)
{
    public Vector2 Corner => Middle - new Vector2(Wide, High) / 2;
    /// <summary>From a place in the world to the sheet, where (0, 0) is the top left corner and (1, 1) the lower right.</summary>
    public Vector2 On(Vector2 place) => (place - Corner) / new Vector2(Wide, High);
    public Vector2 From(Vector2 on) => Corner + on * new Vector2(Wide, High);

    /// <summary>The part of a world that somebody shaped, and some land around it.</summary>
    public static ChartArea Of(WorldMap map, float shape = 0.88f)
    {
        // Somebody who planned a land also said what belongs on its map.
        if (map.Terrain.Land?.Plan.Sheet is { } sheet && sheet.High.X > sheet.Low.X) return new((sheet.Low + sheet.High) / 2, sheet.High.X - sheet.Low.X, sheet.High.Y - sheet.Low.Y);
        Vector2 low = map.Start - new Vector2(40), high = map.Start + new Vector2(40);
        void Take(float x, float z) => (low, high) = (Vector2.Min(low, new(x, z)), Vector2.Max(high, new(x, z)));
        foreach (var thing in map.Things.Values) Take(thing.X, thing.Z);
        foreach (var name in map.Names.Values) Take(name.X, name.Z);
        foreach (var (key, tile) in map.Terrain.Edits.Tiles)
            for (int i = 0; i < tile.Water.Length; i += 5)
                if (tile.Water[i] != 0 || tile.Paint[i] != 0) Take(key.X * GroundTile.Side + i % GroundTile.Side, key.Z * GroundTile.Side + i / GroundTile.Side);
        var size = high - low + new Vector2(80);
        float tall = MathF.Max(MathF.Max(size.Y, size.X / shape), 260);
        return new((low + high) / 2, tall * shape, tall);
    }
}

/// <summary>
/// What a chart shows, taken from the world at one moment. The things are copied, so that it can be drawn on another thread
/// while the world goes on.
/// </summary>
internal sealed class Land
{
    /// <summary>The side of a cell in pixels. In between, values are mixed.</summary>
    public const int Cell = 2;

    public required ChartArea Area { get; init; }
    public required Terrain Terrain { get; init; }
    public required Thing[] Things { get; init; }
    public required PlaceName[] Names { get; init; }
    public required (string Name, Place Place)[] Places { get; init; }
    public required HashSet<(int X, int Z)> Cleared { get; init; }
    public required List<Room> Rooms { get; init; }
    public int Across { get; private set; }
    public int Down { get; private set; }
    /// <summary>Meters per pixel.</summary>
    public float Meters { get; private set; }

    public float[] Ground { get; private set; } = [];
    /// <summary>How deep the water is. Below 0 is land.</summary>
    public float[] Depth { get; private set; } = [];
    /// <summary>Above 0 in water, with a softer edge than <see cref="Depth"/>, which has steps where the water ends in the banks.</summary>
    public float[] Wet { get; private set; } = [];
    /// <summary>How far it is to the shore, in pixels, over water.</summary>
    public float[] Shore { get; private set; } = [];
    /// <summary>How much of each paint there is, 0 to 1. Earth and cobble together are the paths.</summary>
    public float[] Path { get; private set; } = [];
    public float[] Field { get; private set; } = [];
    public float[] Sand { get; private set; } = [];

    public static Land Of(WorldMap map, ChartArea area, Func<string, Vector4?>? roomOf) => new()
    {
        Area = area, Terrain = map.Terrain, Things = [.. map.Things.Values], Names = [.. map.Names.Values],
        Places = [.. map.Places.Select(p => (p.Key, p.Value))], Cleared = [.. map.Cleared],
        Rooms = roomOf is null ? [] : Room.In(map, roomOf),
    };

    /// <summary>Asks the world about every cell. This is the slow part.</summary>
    public void Survey(int width, int height)
    {
        (Across, Down, Meters) = (width / Cell + 2, height / Cell + 2, Area.High / height);
        int count = Across * Down;
        (Ground, Depth, Path, Field, Sand) = (new float[count], new float[count], new float[count], new float[count], new float[count]);
        Parallel.For(0, Down, j =>
        {
            for (int i = 0; i < Across; i++)
            {
                var p = Area.Corner + new Vector2(i, j) * Cell * Meters;
                int k = j * Across + i;
                Ground[k] = Terrain.Height(p.X, p.Y);
                Depth[k] = Terrain.WaterAt(p.X, p.Y) is { } water ? Math.Clamp(water.Level - Ground[k], -2, 20) : -2;
                ulong paint = Terrain.Edits.PaintAt((int)MathF.Round(p.X), (int)MathF.Round(p.Y));
                float Of(Paint kind) => (paint >> (int)kind * 8 & 255) / 255f;
                (Path[k], Field[k], Sand[k]) = (MathF.Min(Of(Paint.Earth) + Of(Paint.Cobble), 1), Of(Paint.Field), Of(Paint.Sand));
            }
        });
        int soft = Math.Clamp((int)(0.9f / (Cell * Meters)), 1, 4);
        (Path, Field, Sand) = (Blur(Blur(Path, soft), soft), Blur(Field, soft), Blur(Sand, soft));
        Wet = Blur(Blur([.. Depth.Select(d => Math.Clamp(d, -0.35f, 0.35f))], soft), soft);
        Shore = Blur(Far(), 1);
    }

    /// <summary>A value between the cells, for a place in pixels.</summary>
    public float At(float[] values, float x, float y)
    {
        (x, y) = (Math.Clamp(x / Cell, 0, Across - 1.01f), Math.Clamp(y / Cell, 0, Down - 1.01f));
        int i = (int)x, j = (int)y, k = j * Across + i;
        return float.Lerp(float.Lerp(values[k], values[k + 1], x - i), float.Lerp(values[k + Across], values[k + Across + 1], x - i), y - j);
    }

    public float At(float[] values, Vector2 p) => At(values, p.X, p.Y);

    /// <summary>How fast a value changes, per pixel.</summary>
    public Vector2 Slope(float[] values, float x, float y) =>
        new Vector2(At(values, x + Cell, y) - At(values, x - Cell, y), At(values, x, y + Cell) - At(values, x, y - Cell)) / (2 * Cell);

    public Vector2 Pixel(Vector2 place) => (place - Area.Corner) / Meters;
    public Vector2 World(Vector2 pixel) => Area.Corner + pixel * Meters;

    private float[] Far()
    {
        var far = Wet.Select(d => d > 0 ? 1e6f : 0).ToArray();
        for (int j = 1; j < Down; j++)
            for (int i = 1; i < Across - 1; i++) Take(j * Across + i, -1, -Across, -Across - 1, -Across + 1);
        for (int j = Down - 2; j >= 0; j--)
            for (int i = Across - 2; i > 0; i--) Take(j * Across + i, 1, Across, Across + 1, Across - 1);
        return far;

        void Take(int k, int a, int b, int c, int d) =>
            far[k] = MathF.Min(far[k], MathF.Min(MathF.Min(far[k + a], far[k + b]) + Cell, MathF.Min(far[k + c], far[k + d]) + Cell * 1.414f));
    }

    /// <summary>The middle over a square, which takes the steps out of what is stored per meter.</summary>
    public float[] Blur(float[] values, int reach)
    {
        var half = new float[values.Length];
        var whole = new float[values.Length];
        Parallel.For(0, Down, j =>
        {
            float sum = 0;
            for (int i = -reach; i <= reach; i++) sum += values[j * Across + Math.Clamp(i, 0, Across - 1)];
            for (int i = 0; i < Across; i++)
            {
                half[j * Across + i] = sum / (2 * reach + 1);
                sum += values[j * Across + Math.Min(i + reach + 1, Across - 1)] - values[j * Across + Math.Max(i - reach, 0)];
            }
        });
        Parallel.For(0, Across, i =>
        {
            float sum = 0;
            for (int j = -reach; j <= reach; j++) sum += half[Math.Clamp(j, 0, Down - 1) * Across + i];
            for (int j = 0; j < Down; j++)
            {
                whole[j * Across + i] = sum / (2 * reach + 1);
                sum += half[Math.Min(j + reach + 1, Down - 1) * Across + i] - half[Math.Max(j - reach, 0) * Across + i];
            }
        });
        return whole;
    }
}

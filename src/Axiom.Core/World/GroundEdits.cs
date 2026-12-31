using System.Collections.Concurrent;

namespace Axiom.Core.World;

/// <summary>Surfaces that can be painted on the ground.</summary>
public enum Paint { Earth, Rock, Sand, Meadow, Mud, Cobble, Field }

/// <summary>Hand-made changes to one chunk of ground, one value per meter. Never changed once it is in use.</summary>
public sealed class GroundTile
{
    public const int Side = Terrain.ChunkSize;
    /// <summary>Meters added to the height formula.</summary>
    public float[] Height { get; } = new float[Side * Side];
    /// <summary>Strengths of 0 to 255, one byte for each <see cref="Paint"/>. There is room for eight.</summary>
    public ulong[] Paint { get; } = new ulong[Side * Side];

    /// <summary>Height of the water surface in the world. 0 is dry.</summary>
    public float[] Water { get; } = new float[Side * Side];
    /// <summary>How the water flows, see <see cref="WaterSpot.Pack"/>.</summary>
    public ushort[] Flow { get; } = new ushort[Side * Side];

    /// <summary>How muddy the water is: 0 like all water in the world, 1 to 255 for clear to muddy.</summary>
    public byte[] Mud { get; } = new byte[Side * Side];

    public GroundTile() { }

    public GroundTile(GroundTile? copy)
    {
        copy?.Height.CopyTo(Height, 0);
        copy?.Paint.CopyTo(Paint, 0);
        copy?.Water.CopyTo(Water, 0);
        copy?.Flow.CopyTo(Flow, 0);
        copy?.Mud.CopyTo(Mud, 0);
    }

    public bool HasMud => Mud.AsSpan().ContainsAnyExcept((byte)0);
    public bool HasWater => Water.AsSpan().ContainsAnyExcept(0);
    public bool IsEmpty => !HasWater && !Height.AsSpan().ContainsAnyExcept(0) && !Paint.AsSpan().ContainsAnyExcept(0ul);
}

/// <summary>
/// All hand-made changes to the ground. Tiles are replaced and never modified, so chunks can be
/// built on other threads while the editor works, and undo only has to put the old tile back.
/// </summary>
public sealed class GroundEdits
{
    private readonly ConcurrentDictionary<(int X, int Z), GroundTile> tiles = [];
    private volatile bool any;

    public IEnumerable<KeyValuePair<(int X, int Z), GroundTile>> Tiles => tiles.OrderBy(t => t.Key);

    public GroundTile? this[(int X, int Z) key]
    {
        get => tiles.GetValueOrDefault(key);
        set
        {
            if (value is null) tiles.TryRemove(key, out _); else tiles[key] = value;
            any = !tiles.IsEmpty;
        }
    }

    /// <summary>The tile that holds a grid point, and the place of the point in it.</summary>
    public static ((int X, int Z) Key, int Index) Locate(int x, int z)
    {
        int cx = x >> 6, cz = z >> 6; // 64 points per side
        return ((cx, cz), (z - (cz << 6)) * GroundTile.Side + x - (cx << 6));
    }

    public float HeightAt(int x, int z)
    {
        var (key, index) = Locate(x, z);
        return tiles.TryGetValue(key, out var tile) ? tile.Height[index] : 0;
    }

    public ulong PaintAt(int x, int z)
    {
        if (!any) return 0;
        var (key, index) = Locate(x, z);
        return tiles.TryGetValue(key, out var tile) ? tile.Paint[index] : 0;
    }

    public (float Level, ushort Flow) WaterAt(int x, int z)
    {
        if (!any) return default;
        var (key, index) = Locate(x, z);
        return tiles.TryGetValue(key, out var tile) ? (tile.Water[index], tile.Flow[index]) : default;
    }

    /// <summary>How muddy the water at a point was made, 0 to 1, or null when it is like all water in the world.</summary>
    public float? MudAt(int x, int z)
    {
        var (key, index) = Locate(x, z);
        return tiles.TryGetValue(key, out var tile) && tile.Mud[index] is not 0 and var mud ? (mud - 1) / 254f : null;
    }

    /// <summary>Whether a chunk has any water, its shared border included.</summary>
    public bool HasTile(int chunkX, int chunkZ)
    {
        for (int i = 0; i < 9; i++)
            if (tiles.ContainsKey((chunkX + i % 3 - 1, chunkZ + i / 3 - 1))) return true;
        return false;
    }

    public bool HasWater(int chunkX, int chunkZ)
    {
        if (!any) return false;
        for (int i = 0; i < 4; i++)
            if (tiles.TryGetValue((chunkX + (i & 1), chunkZ + (i >> 1)), out var tile) && tile.HasWater) return true;
        return false;
    }

    public float Height(float x, float z)
    {
        if (!any) return 0;
        int x0 = (int)MathF.Floor(x), z0 = (int)MathF.Floor(z);
        float fx = x - x0, fz = z - z0;
        float near = HeightAt(x0, z0);
        if (fx == 0 && fz == 0) return near;
        return float.Lerp(float.Lerp(near, HeightAt(x0 + 1, z0), fx),
            float.Lerp(HeightAt(x0, z0 + 1), HeightAt(x0 + 1, z0 + 1), fx), fz);
    }
}

using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Mesh = Axiom.Core.Meshing.Mesh;

namespace Axiom.Sim;

/// <summary>
/// The ice on lakes around the player, as solid ground. It is made again when the edge of what carries has moved. Only the
/// middle of this many chunks is kept, because nothing else moves far away.
/// </summary>
internal sealed class IceSheet(Physics physics, Terrain terrain)
{
    private const int Side = Terrain.ChunkSize + 1, Far = 2;

    /// <summary>The water of a chunk, one point per meter. Depth is below 0 on land.</summary>
    private sealed class Pond
    {
        public required float[] Level, Depth, Flow;
        public int Shape;
        public object? Body;
    }

    private readonly Dictionary<(int, int), Pond?> ponds = [];
    private (int, int, int, int) known;

    /// <summary>Forgets everything, after the ground was cleared or changed.</summary>
    public void Clear()
    {
        ponds.Clear();
        known = default;
    }

    /// <summary>Returns true when ice that carried something is gone or moved.</summary>
    public bool Advance(Climate climate, Vector3 around)
    {
        if (climate.Ice < Ice.Holds && ponds.Count == 0) return false;
        var (cx, cz) = WorldMap.ChunkOf(around.X, around.Z);
        // Half a centimeter of ice more or less moves the edge.
        var now = (cx, cz, (int)(climate.Ice * 400), (int)(climate.Thaw * 12));
        if (now == known) return false;
        known = now;
        bool changed = false;
        foreach (var key in ponds.Keys.Where(k => Math.Max(Math.Abs(k.Item1 - cx), Math.Abs(k.Item2 - cz)) > Far).ToList())
        {
            if (ponds[key]?.Body is { } body) physics.RemoveGround(body);
            ponds.Remove(key);
        }
        for (int z = cz - 1; z <= cz + 1; z++)
            for (int x = cx - 1; x <= cx + 1; x++)
            {
                if (!ponds.TryGetValue((x, z), out var pond)) ponds[(x, z)] = pond = Look(x, z);
                if (pond is not null) changed |= Freeze(pond, climate, x, z);
            }
        if (climate.Ice < Ice.Holds) ponds.Clear();
        return changed;
    }

    private Pond? Look(int x, int z)
    {
        if (!terrain.Edits.HasWater(x, z)) return null;
        var pond = new Pond { Level = new float[Side * Side], Depth = new float[Side * Side], Flow = new float[Side * Side] };
        for (int i = 0; i < Side * Side; i++)
        {
            float px = x * Terrain.ChunkSize + i % Side, pz = z * Terrain.ChunkSize + i / Side;
            var water = terrain.WaterAt(px, pz);
            (pond.Level[i], pond.Depth[i], pond.Flow[i]) = water is { } w ? (w.Level, w.Level - terrain.Height(px, pz), w.Flow.Length()) : (float.NaN, -1, 0);
        }
        return pond;
    }

    private bool Freeze(Pond pond, Climate climate, int x, int z)
    {
        // A square is solid where all its corners carry or lie on land, and at least one is over water.
        var solid = new List<int>();
        var shape = new HashCode();
        bool Carries(int i) => pond.Depth[i] <= 0 || Ice.Thickness(climate, pond.Depth[i], pond.Flow[i]) >= Ice.Holds;
        for (int i = 0; i < Side * (Side - 1); i++)
        {
            if (i % Side == Side - 1 || pond.Depth[i] <= 0 && pond.Depth[i + 1] <= 0 && pond.Depth[i + Side] <= 0 && pond.Depth[i + Side + 1] <= 0) continue;
            if (!Carries(i) || !Carries(i + 1) || !Carries(i + Side) || !Carries(i + Side + 1)) continue;
            solid.Add(i);
            shape.Add(i);
        }
        int looks = solid.Count == 0 ? 0 : shape.ToHashCode();
        if (looks == pond.Shape) return false;
        pond.Shape = looks;
        if (pond.Body is { } old) physics.RemoveGround(old);
        pond.Body = null;
        if (solid.Count == 0) return true;
        var (points, corners) = (new Vertex[solid.Count * 4], new uint[solid.Count * 6]);
        for (int k = 0; k < solid.Count; k++)
        {
            int i = solid[k];
            ReadOnlySpan<int> four = [i, i + 1, i + Side, i + Side + 1];
            float level = float.MinValue;
            foreach (int c in four) if (pond.Depth[c] > 0) level = MathF.Max(level, pond.Level[c]);
            for (int c = 0; c < 4; c++) points[k * 4 + c] = new(new(x * Terrain.ChunkSize + four[c] % Side, level, z * Terrain.ChunkSize + four[c] / Side), Vector3.UnitY);
            uint first = (uint)k * 4;
            ((ReadOnlySpan<uint>)[first, first + 2, first + 1, first + 1, first + 2, first + 3]).CopyTo(corners.AsSpan(k * 6));
        }
        pond.Body = physics.AddGround(Physics.PrepareGround(new Mesh(points, corners)), friction: 0.06f);
        return true;
    }
}

using System.Numerics;

namespace Axiom.Core.World;

/// <summary>
/// Heights and paint of the ground around one place, one point per meter, ready for the graphics card, which
/// grows grass on it. Four numbers per point: the height, then in 8 bits each how bare and how much meadow it is
/// painted, how near the water is (see <see cref="Terrain.Shore"/>), and how fast it flows (64 per m/s). The third is
/// how far paths and houses are, 0 to 255 for 9 meters, because grass is short where people walk, then how close below a tree
/// that sheds its leaves the point is, and how high that tree is, 16 per meter. The last is free.
/// </summary>
public sealed record GroundGrid(int X, int Z, uint[] Data)
{
    public const int Side = 160, Numbers = 4;
    private const ulong BareLow = 0x00FF_FFFF_00FF_FFFF; // everything but meadow

    /// <summary>How far a place is from the middle, in meters.</summary>
    public float Away(float x, float z) => MathF.Max(MathF.Abs(x - X - Side / 2), MathF.Abs(z - Z - Side / 2));

    /// <summary>Says whether a tree that sheds its leaves stands over a square of the grid.</summary>
    public bool HasTrees(int x, int z, int size)
    {
        for (int j = z; j <= z + size; j += 2)
            for (int i = x; i <= x + size; i += 2)
                if ((Data[(j * Side + i) * Numbers + 2] >> 8 & 255) > 0) return true;
        return false;
    }

    /// <summary>Trees are given by their place, the width of the crown and the height. Where herd graze, grass is short.</summary>
    public static GroundGrid Around(Terrain terrain, float centerX, float centerZ, IReadOnlyList<(Vector2 At, float Crown, float Height)>? trees = null, IEnumerable<Livestock>? grazing = null)
    {
        int x0 = (int)MathF.Floor(centerX) - Side / 2, z0 = (int)MathF.Floor(centerZ) - Side / 2;
        var data = new uint[Side * Side * Numbers];
        Parallel.For(0, Side, j =>
        {
            for (int i = 0; i < Side; i++)
            {
                int at = (j * Side + i) * Numbers;
                float height = terrain.Height(x0 + i, z0 + j);
                data[at] = BitConverter.SingleToUInt32Bits(height);
                data[at + 1] = terrain.Shore(x0 + i, z0 + j, height) << 16
                    | (uint)Math.Min(WaterSpot.Unpack(terrain.Edits.WaterAt(x0 + i, z0 + j).Flow).Length() * 64, 255) << 24;
                ulong paint = terrain.Edits.PaintAt(x0 + i, z0 + j), bare = paint & BareLow;
                if (paint == 0) continue;
                uint sum = 0;
                for (; bare != 0; bare >>= 8) sum += (uint)(bare & 255);
                data[at + 1] |= Math.Min(sum, 255) | (uint)(paint >> 24 & 255) << 8;
            }
        });
        // Distances to trodden ground, spread in two sweeps.
        var away = new float[Side * Side];
        for (int i = 0; i < away.Length; i++)
        {
            ulong paint = terrain.Edits.PaintAt(x0 + i % Side, z0 + i / Side);
            away[i] = (paint & 255) + (paint >> (int)Paint.Cobble * 8 & 255) + (paint >> (int)Paint.Field * 8 & 255) > 90 ? 0 : 99;
        }
        foreach (var herd in grazing ?? [])
        {
            var (sin, cos) = MathF.SinCos(herd.Turn * MathF.PI / 180);
            if (MathF.Max(MathF.Abs(herd.X - centerX), MathF.Abs(herd.Z - centerZ)) > Side / 2 + herd.Width + herd.Depth) continue;
            for (int i = 0; i < away.Length; i++)
            {
                float dx = x0 + i % Side - herd.X, dz = z0 + i / Side - herd.Z;
                if (MathF.Abs(dx * cos - dz * sin) < herd.Width / 2 && MathF.Abs(dx * sin + dz * cos) < herd.Depth / 2) away[i] = MathF.Min(away[i], 2.4f);
            }
        }
        for (int i = 0; i < away.Length; i++) Spread(i, -1);
        for (int i = away.Length - 1; i >= 0; i--) Spread(i, 1);
        for (int i = 0; i < away.Length; i++) data[i * Numbers + 2] = (uint)(Terrain.Smooth(1.5f, 9, away[i]) * 255);
        foreach (var (at, crown, high) in trees ?? [])
        {
            // The wind carries some of them further than the twigs reach.
            float reach = crown * 1.35f + 1.2f;
            for (int j = Math.Max((int)(at.Y - reach) - z0, 0); j < Math.Min((int)(at.Y + reach) - z0 + 1, Side); j++)
                for (int i = Math.Max((int)(at.X - reach) - x0, 0); i < Math.Min((int)(at.X + reach) - x0 + 1, Side); i++)
                {
                    uint below = (uint)(255 * Terrain.Smooth(reach, crown * 0.6f, Vector2.Distance(at, new(x0 + i, z0 + j))));
                    ref uint point = ref data[(j * Side + i) * Numbers + 2];
                    if (below > (point >> 8 & 255)) point = point & 255 | below << 8 | (uint)Math.Min(high * 16, 255) << 16;
                }
        }
        return new(x0, z0, data);

        void Spread(int i, int way)
        {
            int x = i % Side, z = i / Side;
            Take(way, 0, 1);
            Take(0, way, 1);
            Take(way, way, 1.414f);
            Take(-way, way, 1.414f);
            void Take(int dx, int dz, float step)
            {
                if (x + dx is >= 0 and < Side && z + dz is >= 0 and < Side) away[i] = MathF.Min(away[i], away[(z + dz) * Side + x + dx] + step);
            }
        }
    }
}

namespace Axiom.Core.World;

/// <summary>
/// Heights and paint of the ground around one place, one point per meter, ready for the graphics card, which
/// grows grass on it. Two numbers per point: the height, then in 8 bits each how bare and how much meadow it is
/// painted, how near the water is (see <see cref="Terrain.Shore"/>), and how fast it flows (64 per m/s).
/// </summary>
public sealed record GroundGrid(int X, int Z, uint[] Data)
{
    public const int Side = 160;
    private const ulong BareLow = 0x0000_FFFF_00FF_FFFF; // earth, rock, sand, mud and cobble

    /// <summary>How far a place is from the middle, in meters.</summary>
    public float Away(float x, float z) => MathF.Max(MathF.Abs(x - X - Side / 2), MathF.Abs(z - Z - Side / 2));

    public static GroundGrid Around(Terrain terrain, float centerX, float centerZ)
    {
        int x0 = (int)MathF.Floor(centerX) - Side / 2, z0 = (int)MathF.Floor(centerZ) - Side / 2;
        var data = new uint[Side * Side * 2];
        Parallel.For(0, Side, j =>
        {
            for (int i = 0; i < Side; i++)
            {
                int at = (j * Side + i) * 2;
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
        return new(x0, z0, data);
    }
}

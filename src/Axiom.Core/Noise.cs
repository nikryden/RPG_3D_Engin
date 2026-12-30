using System.Numerics;

namespace Axiom.Core;

/// <summary>Repeatable 3D gradient noise, roughly in the range -1..1.</summary>
public static class Noise
{
    public static float Gradient(Vector3 p)
    {
        int xi = (int)MathF.Floor(p.X), yi = (int)MathF.Floor(p.Y), zi = (int)MathF.Floor(p.Z);
        float x = p.X - xi, y = p.Y - yi, z = p.Z - zi;
        float u = Fade(x), v = Fade(y), w = Fade(z);

        float Corner(int dx, int dy, int dz) =>
            Vector3.Dot(Direction(xi + dx, yi + dy, zi + dz), new(x - dx, y - dy, z - dz));

        float near = float.Lerp(
            float.Lerp(Corner(0, 0, 0), Corner(1, 0, 0), u),
            float.Lerp(Corner(0, 1, 0), Corner(1, 1, 0), u), v);
        float far = float.Lerp(
            float.Lerp(Corner(0, 0, 1), Corner(1, 0, 1), u),
            float.Lerp(Corner(0, 1, 1), Corner(1, 1, 1), u), v);
        return float.Lerp(near, far, w);
    }

    private static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);

    private static Vector3 Direction(int x, int y, int z)
    {
        uint h = unchecked((uint)x * 0x8DA6B343u ^ (uint)y * 0xD8163841u ^ (uint)z * 0xCB1AB31Fu);
        h = unchecked((h ^ (h >> 15)) * 0x2C1B3C6Du);
        h = unchecked((h ^ (h >> 12)) * 0x297A2D39u);
        h ^= h >> 15;
        float a = (h & 1) == 0 ? 1 : -1, b = (h & 2) == 0 ? 1 : -1;
        return ((h >> 2) % 3) switch
        {
            0 => new(a, b, 0),
            1 => new(a, 0, b),
            _ => new(0, a, b),
        };
    }
}

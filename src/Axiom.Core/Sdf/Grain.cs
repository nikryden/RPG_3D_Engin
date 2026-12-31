using System.Numerics;

namespace Axiom.Core.Sdf;

/// <summary>
/// The piece of material at a place: a beam, a board or a stone. Along is the way wood grew, Own a number of this piece
/// from 0 to 1 that gives it a tone, and Gap is 1 in the joint to the next piece, and
/// below 0 when the shape has no pieces.
/// </summary>
public readonly record struct Grain(Vector3 Along, float Own, float Gap)
{
    /// <summary>In a log: how far from its heart, across it, where the bark is at a distance of 1.</summary>
    public Vector2 Heart { get; init; }

    /// <summary>Another number for each copy or part.</summary>
    public Grain Part(int number) => this with { Own = Frac(Own + number * 0.61803f) };

    /// <summary>For the shader: direction, own number, gap. A direction is never zero, so data of zero means no grain.</summary>
    public ulong Pack()
    {
        // Wood has no front and back: the largest part of the direction is always positive.
        var a = Vector3.Abs(Along);
        float largest = a.X >= a.Y && a.X >= a.Z ? Along.X : a.Y >= a.Z ? Along.Y : Along.Z;
        var way = largest < 0 ? -Along : Along;
        static ulong Byte(float v, int at) => (ulong)(byte)(Math.Clamp(v, 0, 1) * 255 + 0.5f) << at * 8;
        return Byte(way.X * 0.5f + 0.5f, 0) | Byte(way.Y * 0.5f + 0.5f, 1) | Byte(way.Z * 0.5f + 0.5f, 2) | Byte(Own, 3) | Byte(Gap, 4);
    }

    internal static float Frac(float v) => v - MathF.Floor(v);

    /// <summary>Dice for numbered things, 0 to 1.</summary>
    internal static float Dice(int x, int y = 0, int z = 0, int which = 0)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + z * 1440662683 + which * 1274126177);
        h = (h ^ h >> 13) * 1274126177;
        h = (h ^ h >> 16) * 2246822519;
        return ((h ^ h >> 15) & 0xffffff) / 16777216f;
    }
}

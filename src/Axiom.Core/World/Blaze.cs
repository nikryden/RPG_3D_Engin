using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiom.Core.World;

/// <summary>
/// A fire that is worked out instead of drawn: the gas above burning logs, in a box of small cells. Every step the gas
/// carries itself and its heat along, hot gas is lighter and rises, cold air streams in from the sides and makes it roll
/// up into eddies, and what burns cools down until it is dark. Lengths are in widths of the fire, as in a 'fire' line.
/// </summary>
public sealed class Blaze
{
    /// <summary>Cells across, and up.</summary>
    public const int Wide = 32, High = 52;
    /// <summary>The box in widths of the fire. It stands on the logs.</summary>
    public const float Across = 2.6f, Up = Across * High / Wide;
    /// <summary>Seconds of one step.</summary>
    public const float Step = 1 / 60f;
    private const int Row = Wide, Floor = Wide * Wide, Size = Floor * High;
    private const float Lift = 78, Cooling = 2.1f, Swirl = 16, Calm = 0.55f, Blow = 7;
    private const int Rounds = 9;

    private float[] heat = new float[Size], heatNext = new float[Size], x = new float[Size], y = new float[Size], z = new float[Size], xNext = new float[Size], yNext = new float[Size], zNext = new float[Size];
    private readonly float[] pressure = new float[Size], spin = new float[Size], spinX = new float[Size], spinY = new float[Size], spinZ = new float[Size], divergence = new float[Size];
    private readonly (float X, float Z, float Radius, float Own)[] mouths;
    private float time;

    /// <summary>How hot each cell is: 0 is air and 1 the gas that leaves the wood. The order is x, then z, then up.</summary>
    public ReadOnlySpan<float> Heat => heat;
    /// <summary>All light together, where 1 is usual. The room flickers with it.</summary>
    public float Glow { get; private set; } = 1;
    private float usual = -1;
    /// <summary>The temperature of what glows, in kelvin.</summary>
    public float Kelvin { get; private set; } = 1900;
    /// <summary>How far the middle of the light is from its usual place, in widths of the fire.</summary>
    public Vector3 Shift { get; private set; }
    private Vector3 middle;
    /// <summary>How rough the wind is that blows into the fire, from 0 to 1. It tears at the flames.</summary>
    public float Rough { get; set; }

    public Blaze(int seed = 5)
    {
        // Gas comes out of the wood in a few places, and not evenly.
        var dice = new Random(seed);
        mouths = [.. Enumerable.Range(0, 9).Select(i =>
        {
            float turn = i * 2.4f + 0.5f * dice.NextSingle(), far = i == 0 ? 0 : 0.20f + 0.34f * dice.NextSingle();
            return (MathF.Cos(turn) * far * 1.25f, MathF.Sin(turn) * far * 0.8f, 0.15f + 0.10f * dice.NextSingle(), dice.NextSingle() * 50);
        })];
    }

    private static int At(int i, int k, int j) => j * Floor + k * Row + i;

    /// <summary>Goes on for one step.</summary>
    public void Advance()
    {
        time += Step;
        Feed();
        Rise();
        Curl();
        Press();
        Carry();
        float sum = 0, hot = 0, mx = 0, my = 0, mz = 0;
        for (int at = 0, j = 0; j < High; j++)
            for (int k = 0; k < Wide; k++)
                for (int i = 0; i < Wide; i++, at++)
                {
                    float bright = Bright(heat[at]);
                    if (bright <= 0) continue;
                    sum += bright;
                    hot += bright * heat[at];
                    mx += bright * i; my += bright * j; mz += bright * k;
                }
        if (sum > 1e-3f)
        {
            // The soot in a wood fire is between 1200 and 1700 K, and what the eye sees of it with the coals looks like 1500 to 2500.
            Kelvin = 1500 + 1000 * Math.Clamp((hot / sum - 0.54f) / 0.4f, 0, 1);
            var now = new Vector3(mx, my, mz) / sum * (Across / Wide);
            middle = time < 1 ? now : middle + (now - middle) * Step / 4;
            Shift = now - middle;
        }
        // Compared with the last seconds.
        usual = usual < 0 || time < 1 ? sum : usual + (sum - usual) * Step / 3;
        Glow = Math.Clamp(sum / MathF.Max(usual, 1e-3f), 0.4f, 1.7f);
    }

    private static float Bright(float h) => h < 0.15f ? 0 : h * h * h;

    /// <summary>Hot gas streams out of the wood, now more and now less.</summary>
    private void Feed()
    {
        const float cell = Across / Wide;
        foreach (var (mx, mz, radius, own) in mouths)
        {
            float strong = 0.72f + 0.30f * MathF.Sin(time * 2.1f + own) + 0.22f * MathF.Sin(time * 5.3f + own * 3) + 0.14f * MathF.Sin(time * 11.7f + own * 7);
            float wander = 0.06f * MathF.Sin(time * 1.3f + own * 2);
            for (int j = 0; j < 3; j++)
                for (int k = 1; k < Wide - 1; k++)
                    for (int i = 1; i < Wide - 1; i++)
                    {
                        float dx = (i + 0.5f) * cell - Across / 2 - mx - wander, dz = (k + 0.5f) * cell - Across / 2 - mz;
                        float near = 1 - (dx * dx + dz * dz) / (radius * radius);
                        if (near <= 0) continue;
                        int at = At(i, k, j);
                        heat[at] = MathF.Max(heat[at], MathF.Min(near * 2.2f, 1) * Math.Clamp(strong, 0, 1.1f));
                        y[at] = MathF.Max(y[at], Blow * strong * near);
                    }
        }
    }

    /// <summary>Warm gas is lighter than the air around it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Rise()
    {
        for (int i = 0; i < Size; i++) y[i] += heat[i] * Lift * Step;
        if (Rough <= 0) return;
        for (int j = 2; j < High - 2; j++)
        {
            // Gusts from changing sides, a few cells high, that climb with the gas.
            float a = Rough * 26 * Step * (Airflow.Noise2(new(time * 3.1f - j * 0.16f, 3)) - 0.5f) * 2, b = Rough * 26 * Step * (Airflow.Noise2(new(time * 2.7f - j * 0.16f, 77)) - 0.5f) * 2;
            for (int i = j * Floor; i < (j + 1) * Floor; i++) { x[i] += a; z[i] += b; }
        }
    }

    /// <summary>Small eddies get lost between the cells. This gives them back where the gas already turns.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Curl()
    {
        int lane = Vector<float>.Count;
        var half = new Vector<float>(0.5f);
        for (int j = 1; j < High - 1; j++)
            for (int k = 1; k < Wide - 1; k++)
                for (int at = At(0, k, j), end = at + Wide; at < end; at += lane)
                {
                    var a = (Load(z, at + Floor) - Load(z, at - Floor) - Load(y, at + Row) + Load(y, at - Row)) * half;
                    var b = (Load(x, at + Row) - Load(x, at - Row) - Load(z, at + 1) + Load(z, at - 1)) * half;
                    var c = (Load(y, at + 1) - Load(y, at - 1) - Load(x, at + Floor) + Load(x, at - Floor)) * half;
                    a.CopyTo(spinX, at);
                    b.CopyTo(spinY, at);
                    c.CopyTo(spinZ, at);
                    Vector.SquareRoot(a * a + b * b + c * c).CopyTo(spin, at);
                }
        // They turn around the place where the gas turns most.
        var strong = new Vector<float>(Swirl * Step);
        for (int j = 2; j < High - 2; j++)
            for (int k = 2; k < Wide - 2; k++)
                for (int at = At(0, k, j), end = at + Wide; at < end; at += lane)
                {
                    Vector<float> tx = Load(spin, at + 1) - Load(spin, at - 1), ty = Load(spin, at + Floor) - Load(spin, at - Floor), tz = Load(spin, at + Row) - Load(spin, at - Row);
                    var size = strong / (Vector.SquareRoot(tx * tx + ty * ty + tz * tz) + new Vector<float>(1e-3f));
                    Vector<float> a = Load(spinX, at), b = Load(spinY, at), c = Load(spinZ, at);
                    (Load(x, at) + (ty * c - tz * b) * size).CopyTo(x, at);
                    (Load(y, at) + (tz * a - tx * c) * size).CopyTo(y, at);
                    (Load(z, at) + (tx * b - ty * a) * size).CopyTo(z, at);
                }
    }

    private static Vector<float> Load(float[] from, int at) => new(from, at);

    /// <summary>Gas is neither made nor lost on its way: what flows into a cell has to flow out of it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Press()
    {
        for (int i = 0; i < Floor; i++) y[i] = MathF.Max(y[i], 0);
        int lane = Vector<float>.Count;
        var half = new Vector<float>(0.5f);
        for (int j = 1; j < High - 1; j++)
            for (int k = 1; k < Wide - 1; k++)
                for (int at = At(0, k, j), end = at + Wide; at < end; at += lane)
                    ((Load(x, at + 1) - Load(x, at - 1) + Load(z, at + Row) - Load(z, at - Row) + Load(y, at + Floor) - Load(y, at - Floor)) * half).CopyTo(divergence, at);
        // The pressure of the last step is a good guess. Row after row uses what the rows before it found out.
        Vector<float> sixth = new(1 / 6f), more = new(1.25f);
        for (int round = 0; round < Rounds; round++)
            for (int j = 1; j < High - 1; j++)
                for (int k = 1; k < Wide - 1; k++)
                {
                    int start = At(0, k, j);
                    for (int at = start; at < start + Wide; at += lane)
                    {
                        // The ground lets nothing through: below it is the same pressure.
                        Vector<float> own = Load(pressure, at), below = j == 1 ? own : Load(pressure, at - Floor);
                        var wanted = (Load(pressure, at - 1) + Load(pressure, at + 1) + Load(pressure, at - Row) + Load(pressure, at + Row) + below + Load(pressure, at + Floor) - Load(divergence, at)) * sixth;
                        (own + more * (wanted - own)).CopyTo(pressure, at);
                    }
                    (pressure[start], pressure[start + Wide - 1]) = (0, 0);
                }
        for (int j = 1; j < High - 1; j++)
            for (int k = 1; k < Wide - 1; k++)
                for (int at = At(0, k, j), end = at + Wide; at < end; at += lane)
                {
                    (Load(x, at) - half * (Load(pressure, at + 1) - Load(pressure, at - 1))).CopyTo(x, at);
                    (Load(z, at) - half * (Load(pressure, at + Row) - Load(pressure, at - Row))).CopyTo(z, at);
                    (Load(y, at) - half * (Load(pressure, at + Floor) - Load(pressure, at - Floor))).CopyTo(y, at);
                }
    }

    /// <summary>Every cell looks back where its gas came from, and takes speed and heat from there. On the way it cools down.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void Carry()
    {
        float keep = MathF.Exp(-Calm * Step);
        for (int j = 0; j < High; j++)
            for (int k = 0; k < Wide; k++)
                for (int i = 0; i < Wide; i++)
                {
                    int at = At(i, k, j);
                    float fx = Math.Clamp(i - x[at] * Step, 0, Wide - 1.001f), fz = Math.Clamp(k - z[at] * Step, 0, Wide - 1.001f), fy = Math.Clamp(j - y[at] * Step, 0, High - 1.001f);
                    int ix = (int)fx, iz = (int)fz, iy = (int)fy, from = At(ix, iz, iy);
                    (fx, fy, fz) = (fx - ix, fy - iy, fz - iz);
                    float a = (1 - fx) * (1 - fz) * (1 - fy), b = fx * (1 - fz) * (1 - fy), c = (1 - fx) * fz * (1 - fy), d = fx * fz * (1 - fy);
                    float e = (1 - fx) * (1 - fz) * fy, f = fx * (1 - fz) * fy, g = (1 - fx) * fz * fy, h = fx * fz * fy;
                    float Mix(float[] q) => q[from] * a + q[from + 1] * b + q[from + Row] * c + q[from + Row + 1] * d + q[from + Floor] * e + q[from + Floor + 1] * f + q[from + Floor + Row] * g + q[from + Floor + Row + 1] * h;
                    (xNext[at], yNext[at], zNext[at]) = (Mix(x) * keep, Mix(y) * keep, Mix(z) * keep);
                    float hot = Mix(heat);
                    // Flames go out at the edge of the box, which is never seen.
                    bool edge = i == 0 || k == 0 || i == Wide - 1 || k == Wide - 1 || j == High - 1;
                    heatNext[at] = edge ? 0 : MathF.Max(hot - Cooling * Step * (0.55f + 0.75f * hot), 0);
                }
        (x, xNext, y, yNext, z, zNext, heat, heatNext) = (xNext, x, yNext, y, zNext, z, heatNext, heat);
    }
}

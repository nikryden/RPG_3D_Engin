using System.Numerics;

namespace Axiom.Core.World;

/// <summary>
/// How soft ground behaves under a foot. Give is how deep a foot sinks in, in meters. Heap is the share of what is
/// pushed away that piles up around it; the rest is pressed together. Repose is the steepest slope that holds, as
/// height by width: dry sand slides, wet mud and snow stand. Fading is the share that disappears each second. Loose is
/// how many meters a print is wider than the shoe, because the ground around it gives way too.
/// </summary>
public readonly record struct Soil(float Give, float Heap, float Repose, float Fading, float Loose = 0)
{
    public static readonly Soil Sand = new(0.055f, 0.9f, 0.62f, 0.0035f, 0.018f), DampSand = new(0.026f, 0.6f, 1.4f, 0.003f, 0.003f), Mud = new(0.050f, 0.75f, 1.5f, 0.0025f, 0.004f),
        Tilled = new(0.045f, 0.55f, 0.95f, 0.002f, 0.012f), Earth = new(0.010f, 0.4f, 0.9f, 0.006f), Snow = new(0.090f, 0.22f, 2.2f, 0.0008f, 0.012f);

    /// <summary>What lies on the ground at a place. Snow is how much of it lies there, 0 to 1.</summary>
    public static Soil At(Terrain terrain, float x, float z, Weather weather)
    {
        ulong paint = terrain.Edits.PaintAt((int)MathF.Round(x), (int)MathF.Round(z));
        float Part(Paint p) => (paint >> (int)p * 8 & 255) / 255f;
        var soil = Earth;
        if (Part(Paint.Sand) > 0.4f) soil = terrain.Shore((int)MathF.Round(x), (int)MathF.Round(z), terrain.Height(x, z)) > 85 || weather.Wet > 0.5f ? DampSand : Sand;
        else if (Part(Paint.Mud) > 0.4f) soil = Mud;
        else if (Part(Paint.Field) > 0.4f) soil = weather.Wet > 0.5f ? Mud : Tilled;
        else if (Part(Paint.Rock) > 0.5f || Part(Paint.Cobble) > 0.4f) soil = Earth with { Give = 0 };
        if (weather.Snow > 0.3f) soil = Snow with { Give = MathF.Max(Snow.Give * weather.Snow, soil.Give) };
        return soil with { Fading = soil.Fading + 0.012f * weather.Rain + 0.030f * weather.Snowfall + (soil == Sand ? 0.010f * weather.Wind : 0) };
    }
}

/// <summary>
/// Footprints, as a real relief: soft ground around the player as small squares, each with its own height. A foot
/// presses them down and pushes the soil aside, and what is too steep slides down until it rests. Squares lie in
/// blocks, and a block that is left behind is used again on the other side.
/// </summary>
public sealed class Traces
{
    /// <summary>Squares and blocks per side. A square is 1/64 m, so everything covers 32 by 32 m.</summary>
    public const int Side = 2048, Block = 32, Blocks = Side / Block, PerMeter = 64;
    private const float Cell = 1f / PerMeter;

    private sealed class Slide { public int X, Z, Left; public float Repose; }

    private readonly float[] height = new float[Side * Side];
    private readonly (int X, int Z)[] owner = new (int, int)[Blocks * Blocks];
    private readonly float[] fading = new float[Blocks * Blocks];
    private readonly bool[] used = new bool[Blocks * Blocks];
    private readonly HashSet<int> changed = [];
    private readonly List<Slide> slides = [];
    private const int Reach = 40; // half the squares that slide around one foot
    private readonly float[] moving = new float[Reach * Reach * 4];
    private (int X, int Z) middle;
    private int turn;

    /// <summary>The middle of the ground that is remembered.</summary>
    public Vector2 Center => new((middle.X + 0.5f) * Block * Cell, (middle.Z + 0.5f) * Block * Cell);

    /// <summary>Which blocks changed since the last time. Numbered row by row, as they lie in memory.</summary>
    public IReadOnlyCollection<int> Changed => changed;
    public void Seen(IEnumerable<int> blocks) => changed.ExceptWith(blocks.ToList());
    public ReadOnlySpan<float> Row(int block, int row) => height.AsSpan(((block / Blocks) * Block + row) * Side + block % Blocks * Block, Block);

    public void Clear()
    {
        for (int i = 0; i < used.Length; i++) if (used[i]) Forget(i);
        slides.Clear();
    }

    /// <summary>Meters above (or below, when negative) the untouched ground.</summary>
    public float At(float x, float z)
    {
        int i = (int)MathF.Floor(x * PerMeter), j = (int)MathF.Floor(z * PerMeter);
        return Inside(i, j) ? height[Index(i, j)] : 0;
    }

    private static int Index(int i, int j) => (j & Side - 1) * Side + (i & Side - 1);
    private static int SlotOf(int x, int z) => (z & Blocks - 1) * Blocks + (x & Blocks - 1);
    private bool Inside(int i, int j) => Math.Abs((i >> 5) - middle.X) < Blocks / 2 - 1 && Math.Abs((j >> 5) - middle.Z) < Blocks / 2 - 1;

    /// <summary>One step of 1/60 s. Soil keeps sliding, old prints get softer, and what is far away is forgotten.</summary>
    public void Advance(Vector3 center)
    {
        var now = ((int)MathF.Floor(center.X * PerMeter / Block), (int)MathF.Floor(center.Z * PerMeter / Block));
        if (now != middle)
        {
            middle = now;
            for (int i = 0; i < used.Length; i++)
                if (used[i] && !Inside(owner[i].X * Block, owner[i].Z * Block)) Forget(i);
        }
        for (int i = slides.Count - 1; i >= 0; i--)
        {
            Settle(slides[i]);
            if (--slides[i].Left <= 0) slides.RemoveAt(i);
        }
        // Every block has its turn once in about 8 seconds.
        for (int n = 0; n < 8; n++, turn = (turn + 1) % used.Length)
            if (used[turn]) Fade(turn);
    }

    private void Forget(int slot)
    {
        for (int row = 0; row < Block; row++) height.AsSpan((slot / Blocks * Block + row) * Side + slot % Blocks * Block, Block).Clear();
        used[slot] = false;
        changed.Add(slot);
    }

    private void Fade(int slot)
    {
        float keep = MathF.Exp(-fading[slot] * used.Length / 8 / 60), most = 0;
        for (int row = 0; row < Block; row++)
            foreach (ref float h in height.AsSpan((slot / Blocks * Block + row) * Side + slot % Blocks * Block, Block)) most = MathF.Max(most, MathF.Abs(h *= keep));
        changed.Add(slot);
        if (most < 0.0012f) Forget(slot);
    }

    private void Touch(int i, int j, float fade)
    {
        int slot = SlotOf(i >> 5, j >> 5);
        (owner[slot], fading[slot], used[slot]) = ((i >> 5, j >> 5), fade, true);
        changed.Add(slot);
    }

    /// <summary>
    /// A shoe lands: at the middle of the sole, looking along Facing. Side is 1 for the left foot and -1 for the right.
    /// Push is how hard it kicks soil backwards, from 0 for walking to 1 for running.
    /// </summary>
    public void Step(Vector2 at, float facing, int side, in Soil soil, float push)
    {
        int ci = (int)MathF.Floor(at.X * PerMeter), cj = (int)MathF.Floor(at.Y * PerMeter);
        if (soil.Give < 0.002f || !Inside(ci - Reach, cj - Reach) || !Inside(ci + Reach, cj + Reach)) return;
        float sin = MathF.Sin(facing), cos = MathF.Cos(facing), volume = 0, share = 0;
        const int wide = 20;
        Span<float> around = stackalloc float[(2 * wide + 1) * (2 * wide + 1)];
        for (int pass = 0; pass < 2; pass++)
            for (int j = -wide; j <= wide; j++)
                for (int i = -wide; i <= wide; i++)
                {
                    float dx = (ci + i + 0.5f) * Cell - at.X, dz = (cj + j + 0.5f) * Cell - at.Y;
                    float across = (dx * cos - dz * sin) * side, along = dx * sin + dz * cos, edge = Sole(across, along) - soil.Loose;
                    ref float h = ref height[Index(ci + i, cj + j)];
                    ref float ring = ref around[(j + wide) * (2 * wide + 1) + i + wide];
                    if (pass == 0)
                    {
                        // Deepest under the heel and the ball of the foot. Running digs in with the toes.
                        float deep = soil.Give * Math.Clamp(-edge / (0.011f + soil.Loose), 0, 1) * (0.84f + (0.10f + 0.5f * push) * Math.Clamp(along / 0.1f, -0.8f, 1) - 0.18f * MathF.Exp(-(along + 0.02f) * (along + 0.02f) * 700));
                        if (deep > 0 && -deep < h) (volume, h) = (volume + h + deep, -deep);
                        ring = edge > 0 ? MathF.Exp(-edge * 52) * (1 + push * 2.2f * Math.Clamp(-along / 0.1f, -0.4f, 1)) : 0;
                        share += ring;
                    }
                    else if (ring > 0.01f && share > 0) h += volume * soil.Heap * ring / share;
                }
        for (int j = -Reach; j <= Reach; j += Reach)
            for (int i = -Reach; i <= Reach; i += Reach) Touch(ci + i, cj + j, soil.Fading);
        if (slides.Count > 24) slides.RemoveAt(0);
        slides.Add(new() { X = ci, Z = cj, Left = 45, Repose = soil.Repose });
    }

    /// <summary>Meters outside the edge of a sole of 28 cm, negative inside. Across grows to the outer side.</summary>
    private static float Sole(float across, float along)
    {
        static float Oval(float x, float z, float rx, float rz)
        {
            float d = MathF.Sqrt(x * x / (rx * rx) + z * z / (rz * rz));
            return (d - 1) * MathF.Min(rx, rz);
        }
        float heel = Oval(across, along + 0.088f, 0.034f, 0.052f), ball = Oval(across - 0.003f, along - 0.050f, 0.049f, 0.090f), waist = Oval(across - 0.006f, along + 0.03f, 0.029f, 0.080f);
        return MathF.Min(MathF.Min(heel, ball), waist);
    }

    /// <summary>What is steeper than the soil can hold moves to the lower square beside it. Nothing gets lost.</summary>
    private void Settle(Slide s)
    {
        const int n = Reach * 2;
        float most = s.Repose * Cell;
        int i0 = s.X - Reach, j0 = s.Z - Reach;
        if (!Inside(i0, j0) || !Inside(i0 + n, j0 + n)) { s.Left = 0; return; }
        Array.Clear(moving);
        bool any = false;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float h = height[Index(i0 + i, j0 + j)];
                if (i + 1 < n) Exchange(j * n + i, j * n + i + 1, h - height[Index(i0 + i + 1, j0 + j)]);
                if (j + 1 < n) Exchange(j * n + i, (j + 1) * n + i, h - height[Index(i0 + i, j0 + j + 1)]);
            }
        if (!any) { s.Left = 0; return; }
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++) height[Index(i0 + i, j0 + j)] += moving[j * n + i];
        for (int j = -Reach; j <= Reach; j += Reach)
            for (int i = -Reach; i <= Reach; i += Reach) changed.Add(SlotOf(s.X + i >> 5, s.Z + j >> 5));

        void Exchange(int a, int b, float drop)
        {
            float over = MathF.Abs(drop) - most;
            if (over <= 1e-5f) return;
            float move = MathF.Sign(drop) * over * 0.2f;
            moving[a] -= move;
            moving[b] += move;
            any = true;
        }
    }
}

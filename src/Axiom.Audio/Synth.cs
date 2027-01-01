namespace Axiom.Audio;

/// <summary>Makes sounds from formulas. Every clip is mono, 48 kHz, and the same for the same seed.</summary>
public static class Synth
{
    public const int Rate = 48000;

    /// <summary>A soft crunch: two short puffs of filtered noise, heel then toe.</summary>
    public static float[] Footstep(int seed)
    {
        var random = new Random(seed);
        float pitch = 0.85f + 0.3f * random.NextSingle(), toe = 0.055f + 0.02f * random.NextSingle();
        float low = 0, band = 0;
        return Normalize(Make(0.22f, t =>
        {
            float noise = random.NextSingle() * 2 - 1;
            low += 0.05f * pitch * (noise - low);
            band += 0.35f * pitch * (noise - band);
            float heel = MathF.Exp(-t * 55), push = t > toe ? MathF.Exp(-(t - toe) * 38) : 0;
            return low * 3.2f * heel + (band - low) * (0.25f * heel + 0.55f * push);
        }), 0.6f);
    }

    /// <summary>A hollow wooden knock: a few ringing tones that die out fast, and a click.</summary>
    public static float[] Knock(int seed)
    {
        var random = new Random(seed);
        float root = 105 + 35 * random.NextSingle();
        (float Ratio, float Fade, float Level)[] tones = [(1, 16, 1), (2.32f, 24, 0.55f), (3.85f, 34, 0.35f), (6.1f, 52, 0.2f)];
        float low = 0;
        return Normalize(Make(0.45f, t =>
        {
            float sum = 0;
            foreach (var (ratio, fade, level) in tones)
                sum += level * MathF.Exp(-t * fade) * MathF.Sin(MathF.Tau * root * ratio * t);
            low += 0.3f * (random.NextSingle() * 2 - 1 - low);
            return sum + low * 1.5f * MathF.Exp(-t * 90);
        }), 0.8f);
    }

    /// <summary>A hammer on hot iron: bright tones that do not fit together, and under them the block of the anvil.</summary>
    public static float[] Clang(int seed)
    {
        var random = new Random(seed);
        float root = 760 + 60 * random.NextSingle(), low = 0;
        (float Ratio, float Fade, float Level)[] tones = [(1, 7, 0.7f), (2.76f, 9, 1), (4.07f, 13, 0.55f), (5.4f, 18, 0.45f), (8.93f, 30, 0.25f)];
        return Normalize(Make(0.9f, t =>
        {
            float sum = 0.9f * MathF.Exp(-t * 45) * MathF.Sin(MathF.Tau * 130 * t);
            foreach (var (ratio, fade, level) in tones)
                sum += level * MathF.Exp(-t * fade) * MathF.Sin(MathF.Tau * root * ratio * t);
            low += 0.6f * (random.NextSingle() * 2 - 1 - low);
            return sum + low * 1.2f * MathF.Exp(-t * 140);
        }), 0.6f);
    }

    /// <summary>A church bell of a good half ton. Its tones are those of real bells: a hum an octave below, a minor third, a fifth and an octave above.</summary>
    public static float[] Bell(int seed)
    {
        float root = 312 + 7 * (seed % 5);
        (float Ratio, float Fade, float Level)[] tones = [(0.5f, 0.55f, 0.55f), (1, 0.9f, 0.9f), (1.19f, 1.1f, 0.75f), (1.5f, 1.9f, 0.35f), (2, 1.5f, 0.85f), (2.51f, 3.2f, 0.25f), (3.01f, 3.6f, 0.25f), (4.1f, 6, 0.18f), (5.4f, 10, 0.12f)];
        return Normalize(Make(5.5f, t =>
        {
            float sum = 0.35f * MathF.Exp(-t * 60) * MathF.Sin(MathF.Tau * 1900 * t);
            // Two tones that are almost the same make it beat slowly.
            foreach (var (ratio, fade, level) in tones)
                sum += level * MathF.Exp(-t * fade) * (MathF.Sin(MathF.Tau * root * ratio * t) + 0.45f * MathF.Sin(MathF.Tau * (root * ratio + 0.7f * ratio) * t));
            return sum * MathF.Min(t / 0.002f, 1) * MathF.Min((5.5f - t) / 0.6f, 1);
        }), 0.7f);
    }

    /// <summary>A blade that is drawn over a wet stone: bright noise that rises, with a thin ring in it.</summary>
    public static float[] Whet(int seed)
    {
        var random = new Random(seed);
        float root = 2300 + 500 * random.NextSingle(), low = 0, band = 0;
        return Normalize(Make(1.45f, t =>
        {
            float shape = MathF.Pow(MathF.Sin(MathF.PI * MathF.Min(t / 1.45f, 1)), 0.7f), noise = random.NextSingle() * 2 - 1;
            low += 0.16f * (noise - low);
            band += (0.45f + 0.25f * t) * (noise - band);
            return shape * ((band - low) * (0.75f + 0.25f * MathF.Sin(MathF.Tau * 31 * t)) + 0.10f * MathF.Sin(MathF.Tau * (root + 260 * t) * t));
        }), 0.3f);
    }

    /// <summary>An iron hinge under load: it sticks and slips many times a second, and wood carries the sound.</summary>
    public static float[] Creak(int seed)
    {
        var random = new Random(seed);
        float root = 310 + 90 * random.NextSingle(), slow = 24 + 8 * random.NextSingle(), phase = 0, since = 0, kick = 1;
        return Normalize(Make(0.85f, t =>
        {
            float shape = MathF.Sin(MathF.PI * MathF.Pow(t / 0.85f, 0.7f));
            // Every slip rings shortly. They come faster in the middle of the movement.
            phase += (slow + 46 * shape) / Rate;
            since += 1f / Rate;
            if (phase >= 1) (phase, since, kick) = (phase - 1, 0, 0.6f + 0.8f * random.NextSingle());
            float tone = root * (1 + 0.35f * shape), ring = 0;
            foreach (var (ratio, fade, level) in (ReadOnlySpan<(float, float, float)>)[(1, 60, 1), (2.7f, 95, 0.55f), (4.9f, 140, 0.35f)])
                ring += level * MathF.Exp(-since * fade) * MathF.Sin(MathF.Tau * tone * ratio * since);
            return ring * kick * shape;
        }), 0.35f);
    }

    /// <summary>Air rushing past: noise that swells and fades while its tone rises.</summary>
    public static float[] Whoosh(int seed)
    {
        var random = new Random(seed);
        float low = 0, lower = 0;
        return Normalize(Make(0.35f, t =>
        {
            float shape = MathF.Sin(MathF.PI * t / 0.35f);
            low += (0.05f + 0.12f * shape) * (random.NextSingle() * 2 - 1 - low);
            lower += 0.02f * (low - lower);
            return (low - lower) * shape * shape;
        }), 0.4f);
    }

    /// <summary>Something falls into water: a slap of noise, then bubbles that rise in tone.</summary>
    public static float[] Splash(int seed)
    {
        var random = new Random(seed);
        var bubbles = Bubbles(random, 14, 0.04f, 0.5f);
        float low = 0, lower = 0;
        return Normalize(Make(0.75f, t =>
        {
            low += (0.45f * MathF.Exp(-t * 9) + 0.04f) * (random.NextSingle() * 2 - 1 - low);
            lower += 0.03f * (low - lower);
            return (low - lower) * MathF.Min(t * 90, 1) * MathF.Exp(-t * 8) + bubbles(t) * 0.35f;
        }), 0.7f);
    }

    /// <summary>A leg pushing through shallow water.</summary>
    public static float[] Wade(int seed)
    {
        var random = new Random(seed);
        var bubbles = Bubbles(random, 9, 0.05f, 0.35f);
        float low = 0, lower = 0;
        return Normalize(Make(0.5f, t =>
        {
            float shape = MathF.Sin(MathF.PI * MathF.Min(t / 0.42f, 1));
            low += (0.06f + 0.16f * shape) * (random.NextSingle() * 2 - 1 - low);
            lower += 0.03f * (low - lower);
            return (low - lower) * shape * shape + bubbles(t) * 0.22f;
        }), 0.45f);
    }

    /// <summary>A loop of a babbling stream: a soft rush with many small bubbles.</summary>
    public static float[] Stream(int seed)
    {
        var random = new Random(seed);
        var bubbles = Bubbles(random, 420, 0, 7.4f);
        float a = 0, b = 0, c = 0;
        return Normalize(Loop(7, t =>
        {
            a += 0.22f * (random.NextSingle() * 2 - 1 - a);
            b += 0.035f * (a - b);
            c += 0.006f * (a - c);
            return (a - b) * 0.16f + (b - c) * 0.7f + bubbles(t) * 0.16f;
        }), 0.45f);
    }

    /// <summary>A loop of falling water: a deep roar below a bright hiss, both never quite steady.</summary>
    public static float[] Waterfall(int seed)
    {
        const float length = 9;
        var random = new Random(seed);
        float a = 0, b = 0, c = 0, d = 0;
        return Normalize(Loop(length, t =>
        {
            float turn = MathF.Tau * t / length, noise = random.NextSingle() * 2 - 1;
            a += 0.5f * (noise - a);
            b += 0.10f * (a - b);
            c += 0.022f * (a - c);
            d += 0.004f * (a - d);
            float swell = 1 + 0.18f * MathF.Sin(turn * 3) * MathF.Sin(turn * 5 + 1);
            return (a - b) * 0.20f + (b - c) * 0.9f + (c - d) * 2.6f * swell;
        }), 0.6f);
    }

    /// <summary>A loop of small waves that reach a shore one after the other.</summary>
    public static float[] Lapping(int seed)
    {
        const float length = 11;
        var random = new Random(seed);
        var bubbles = Bubbles(random, 60, 0, length);
        float a = 0, b = 0;
        return Normalize(Loop(length, t =>
        {
            float turn = MathF.Tau * t / length;
            float wave = MathF.Pow(0.5f + 0.5f * MathF.Sin(turn * 5 + MathF.Sin(turn * 2) * 1.1f), 3) + 0.5f * MathF.Pow(0.5f + 0.5f * MathF.Sin(turn * 7 + 2), 4);
            a += (0.03f + 0.10f * wave) * (random.NextSingle() * 2 - 1 - a);
            b += 0.012f * (a - b);
            return (a - b) * (0.12f + wave) + bubbles(t) * 0.05f * wave;
        }), 0.4f);
    }

    /// <summary>Bubbles are short tones that slide up while they fade.</summary>
    private static Func<float, float> Bubbles(Random random, int count, float from, float to)
    {
        var all = Enumerable.Range(0, count).Select(_ => (Start: from + (to - from) * random.NextSingle(),
            Pitch: 380 + 1500 * MathF.Pow(random.NextSingle(), 2), Fade: 28 + 50 * random.NextSingle(), Level: 0.2f + 0.8f * random.NextSingle()))
            .OrderBy(b => b.Start).ToArray();
        int first = 0;
        return t =>
        {
            float sum = 0;
            while (first < all.Length && t - all[first].Start > 0.2f) first++;
            for (int i = first; i < all.Length && all[i].Start <= t; i++)
            {
                float age = t - all[i].Start;
                sum += all[i].Level * MathF.Exp(-age * all[i].Fade) * MathF.Sin(MathF.Tau * all[i].Pitch * age * (1 + age * 5)) * MathF.Min(age * 400, 1);
            }
            return sum;
        };
    }

    /// <summary>A loop of wind with slow gusts.</summary>
    public static float[] Wind(int seed)
    {
        const float length = 12;
        var random = new Random(seed);
        float a = 0, b = 0;
        return Normalize(Loop(length, t =>
        {
            // Whole numbers of gusts per loop, so the end meets the start.
            float turn = MathF.Tau * t / length;
            float gust = 0.55f + 0.25f * MathF.Sin(turn * 2) + 0.2f * MathF.Sin(turn * 5 + 1.3f);
            a += (0.008f + 0.022f * gust) * (random.NextSingle() * 2 - 1 - a);
            b += 0.05f * (a - b);
            return b * gust;
        }), 0.5f);
    }

    /// <summary>A loop of a few crickets, each with its own pitch and rhythm.</summary>
    public static float[] Crickets(int seed)
    {
        const float length = 8;
        var random = new Random(seed);
        var singers = Enumerable.Range(0, 5).Select(_ => (Pitch: 3900 + 900 * random.NextSingle(),
            Songs: random.Next(9, 15), Start: random.NextSingle(), Level: 0.3f + 0.7f * random.NextSingle())).ToArray();
        return Normalize(Make(length, t =>
        {
            float sum = 0;
            foreach (var s in singers)
            {
                float phase = (t / length * s.Songs + s.Start) % 1;
                if (phase > 0.42f) continue;
                float pulse = MathF.Max(MathF.Sin(MathF.Tau * phase / 0.42f * 4 - MathF.PI / 2), 0);
                sum += s.Level * pulse * pulse * MathF.Sin(MathF.Tau * s.Pitch * t);
            }
            return sum;
        }), 0.3f);
    }

    internal static float[] Make(float seconds, Func<float, float> wave)
    {
        var clip = new float[(int)(seconds * Rate)];
        for (int i = 0; i < clip.Length; i++) clip[i] = wave(i / (float)Rate);
        int fade = Math.Min(240, clip.Length);
        for (int i = 0; i < fade; i++) clip[^(i + 1)] *= i / (float)fade;
        return clip;
    }

    /// <summary>Runs past the end and blends the extra part into the start.</summary>
    private static float[] Loop(float seconds, Func<float, float> wave)
    {
        int length = (int)(seconds * Rate), blend = Rate / 2;
        var longer = new float[length + blend];
        for (int i = 0; i < longer.Length; i++) longer[i] = wave(i / (float)Rate);
        for (int i = 0; i < blend; i++)
        {
            float t = i / (float)blend;
            longer[i] = longer[i] * MathF.Sqrt(t) + longer[length + i] * MathF.Sqrt(1 - t);
        }
        return longer[..length];
    }

    internal static float[] Normalize(float[] clip, float peak)
    {
        float highest = clip.Max(MathF.Abs);
        for (int i = 0; i < clip.Length; i++) clip[i] *= peak / highest;
        return clip;
    }
}

namespace Axiom.Audio;

/// <summary>
/// The voices of animals. As in a real throat there is a source, a row of harmonics that may be hoarse, and a mouth that
/// makes some of them louder and changes while it opens.
/// </summary>
public static class Voices
{
    /// <summary>A frog: some ten short pulses that ring in its throat.</summary>
    public static float[] Croak(int seed)
    {
        var random = new Random(seed);
        const float length = 0.42f;
        float rate = 27 + 5 * random.NextSingle(), tone = 640 + 120 * random.NextSingle();
        return Synth.Normalize(Synth.Make(length, t =>
        {
            float shape = MathF.Sin(MathF.PI * MathF.Pow(t / length, 0.8f)), beat = t * rate * (1 + 0.25f * t / length), since = (beat - MathF.Floor(beat)) / rate;
            float ring = MathF.Sin(MathF.Tau * tone * since) * MathF.Exp(-since * 130) + 0.6f * MathF.Sin(MathF.Tau * tone * 2.1f * since) * MathF.Exp(-since * 190);
            return ring * shape * (0.85f + 0.3f * random.NextSingle());
        }), 0.5f);
    }

    /// <summary>One bark: a hoarse tone that jumps up and falls, cut off by the jaws.</summary>
    public static float[] Bark(int seed)
    {
        var random = new Random(seed);
        float length = 0.17f + 0.05f * random.NextSingle(), root = 330 + 70 * random.NextSingle(), phase = 0, rough = 0;
        return Synth.Normalize(Synth.Make(length + 0.05f, t =>
        {
            float along = MathF.Min(t / length, 1), pitch = root * (0.72f + 0.55f * MathF.Sin(MathF.PI * MathF.Pow(along, 0.55f)));
            rough += 0.08f * (random.NextSingle() * 2 - 1 - rough);
            phase += pitch * (1 + rough * 0.9f) / Synth.Rate;
            float mouth = 620 + 620 * MathF.Sin(MathF.PI * MathF.Pow(along, 0.7f));
            float shape = MathF.Min(t / 0.008f, 1) * MathF.Pow(1 - along, 0.7f);
            return (Throat(phase, pitch, mouth, 260, 12) + 0.35f * Throat(phase, pitch, 2100, 500, 12) + (random.NextSingle() - 0.5f) * 0.35f) * shape;
        }), 0.7f);
    }

    /// <summary>A cat: it opens its mouth and closes it again, and the tone rises and falls with it.</summary>
    public static float[] Meow(int seed)
    {
        var random = new Random(seed);
        float length = 0.55f + 0.3f * random.NextSingle(), root = 480 + 120 * random.NextSingle(), phase = 0;
        return Synth.Normalize(Synth.Make(length, t =>
        {
            float along = t / length, open = MathF.Sin(MathF.PI * MathF.Pow(along, 0.62f));
            float pitch = root * (0.86f + 0.34f * MathF.Sin(MathF.PI * MathF.Pow(along, 0.75f)) + 0.012f * MathF.Sin(t * 38));
            phase += pitch / Synth.Rate;
            float shape = MathF.Min(t / 0.05f, 1) * MathF.Pow(1 - along, 0.55f);
            return (Throat(phase, pitch, 560 + 900 * open, 320, 14) + 0.45f * Throat(phase, pitch, 2300 + 500 * open, 450, 14)) * shape;
        }), 0.4f);
    }

    /// <summary>A child that giggles: short bright sounds, one after the other, each a little lower and softer.</summary>
    public static float[] Giggle(int seed)
    {
        var random = new Random(seed);
        int count = 4 + random.Next(4);
        float every = 0.125f + 0.03f * random.NextSingle(), root = 430 + 120 * random.NextSingle(), phase = 0, breath = 0;
        return Synth.Normalize(Synth.Make(every * count + 0.1f, t =>
        {
            int i = Math.Min((int)(t / every), count - 1);
            float along = (t - i * every) / every, shape = along < 0.62f ? MathF.Pow(MathF.Sin(MathF.PI * along / 0.62f), 0.8f) : 0, fall = 1 - 0.45f * i / count;
            float pitch = root * (1.25f - 0.30f * i / count) * (1.10f - 0.22f * along);
            phase += pitch / Synth.Rate;
            breath += 0.35f * (random.NextSingle() * 2 - 1 - breath);
            return shape * fall * (Throat(phase, pitch, 1050, 380, 12) + 0.5f * Throat(phase, pitch, 2900, 500, 12)) + 0.05f * breath * MathF.Max(1 - along * 2, 0) * fall;
        }), 0.35f);
    }

    /// <summary>A cow: a low hum with the mouth closed, which opens, rises and sinks again.</summary>
    public static float[] Moo(int seed)
    {
        var random = new Random(seed);
        float length = 1.5f + 0.7f * random.NextSingle(), root = 118 + 30 * random.NextSingle(), phase = 0, rough = 0;
        return Synth.Normalize(Synth.Make(length, t =>
        {
            float along = t / length, open = MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow(along, 0.85f)), 1.5f);
            rough += 0.05f * (random.NextSingle() * 2 - 1 - rough);
            float pitch = root * (0.82f + 0.34f * MathF.Sin(MathF.PI * MathF.Pow(along, 0.8f)) + 0.006f * MathF.Sin(t * 33));
            phase += pitch * (1 + rough * 0.25f) / Synth.Rate;
            float shape = MathF.Min(t / 0.14f, 1) * MathF.Pow(1 - along, 0.45f);
            return (Throat(phase, pitch, 220 + 330 * open, 130 + 90 * open, 20) + 0.28f * open * Throat(phase, pitch, 1050, 260, 20) + 0.10f * open * (random.NextSingle() - 0.5f)) * shape;
        }), 0.55f);
    }

    /// <summary>A sheep: a hoarse tone that trembles some eight times a second.</summary>
    public static float[] Bleat(int seed)
    {
        var random = new Random(seed);
        float length = 0.75f + 0.45f * random.NextSingle(), root = 250 + 60 * random.NextSingle(), shake = 7.5f + 1.5f * random.NextSingle(), phase = 0, rough = 0;
        return Synth.Normalize(Synth.Make(length, t =>
        {
            float along = t / length, tremble = MathF.Sin(MathF.Tau * shake * t);
            rough += 0.07f * (random.NextSingle() * 2 - 1 - rough);
            float pitch = root * (1.05f - 0.16f * along + 0.035f * tremble);
            phase += pitch * (1 + rough * 0.5f) / Synth.Rate;
            float shape = MathF.Min(t / 0.03f, 1) * MathF.Pow(1 - along, 0.5f) * (0.66f + 0.34f * tremble);
            return (Throat(phase, pitch, 820, 260, 16) + 0.55f * Throat(phase, pitch, 1900, 380, 16) + 0.3f * (random.NextSingle() - 0.5f)) * shape;
        }), 0.45f);
    }

    /// <summary>A pig: two or three short rough grunts through the nose.</summary>
    public static float[] Grunt(int seed)
    {
        var random = new Random(seed);
        int times = 2 + seed % 2;
        float each = 0.20f + 0.05f * random.NextSingle(), root = 92 + 30 * random.NextSingle(), phase = 0, rough = 0;
        return Synth.Normalize(Synth.Make(each * times + 0.05f, t =>
        {
            float beat = t / each, along = MathF.Min((beat - MathF.Floor(beat)) / 0.72f, 1);
            rough += 0.10f * (random.NextSingle() * 2 - 1 - rough);
            float pitch = root * (1.12f - 0.25f * along);
            phase += pitch * (1 + rough * 1.6f) / Synth.Rate;
            float shape = beat >= times ? 0 : MathF.Min(along / 0.12f, 1) * (1 - along);
            return (Throat(phase, pitch, 330, 130, 16) + 0.4f * Throat(phase, pitch, 1100, 300, 16) + 0.5f * (random.NextSingle() - 0.5f)) * shape;
        }), 0.45f);
    }

    /// <summary>Harmonics of a tone, loudest around the note of the mouth.</summary>
    private static float Throat(float phase, float pitch, float mouth, float width, int harmonics)
    {
        float sum = 0;
        for (int k = 1; k <= harmonics; k++)
        {
            float away = (pitch * k - mouth) / width;
            sum += MathF.Sin(MathF.Tau * phase * k) / (1 + away * away);
        }
        return sum;
    }
}

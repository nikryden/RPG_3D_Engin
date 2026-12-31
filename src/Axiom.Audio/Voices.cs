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

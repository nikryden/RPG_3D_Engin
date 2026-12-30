using System.Numerics;
using Axiom.Audio;
using Axiom.Core.World;
using Axiom.Sim;

/// <summary>Turns what happens in the world into sound.</summary>
internal sealed class SoundBoard
{
    private readonly Random random = new(7);
    private readonly float[][] steps = Variations(Synth.Footstep, 6), knocks = Variations(Synth.Knock, 5), whooshes = Variations(Synth.Whoosh, 3);
    private readonly Action<float> wind, crickets;

    public Mixer Mixer { get; } = new();

    public SoundBoard()
    {
        wind = Mixer.PlayLoop(Synth.Wind(1));
        crickets = Mixer.PlayLoop(Synth.Crickets(2));
    }

    public void Play(IReadOnlyList<SoundEvent> sounds)
    {
        foreach (var s in sounds)
        {
            float vary = 0.92f + 0.16f * random.NextSingle();
            // Heavy things sound deeper.
            float weight = s.Mass > 0 ? Math.Clamp(MathF.Pow(20 / s.Mass, 0.3f), 0.6f, 2) : 1;
            switch (s.Kind)
            {
                case SoundKind.Step: Mixer.Play(Pick(steps), s.Position, s.Strength * 0.55f, vary); break;
                case SoundKind.Land: Mixer.Play(Pick(steps), s.Position, s.Strength * 1.2f, vary * 0.75f); break;
                case SoundKind.Knock: Mixer.Play(Pick(knocks), s.Position, s.Strength * 1.3f, vary * weight); break;
                case SoundKind.Throw: Mixer.Play(Pick(whooshes), s.Position, s.Strength, vary * weight); break;
                case SoundKind.PickUp: Mixer.Play(Pick(knocks), s.Position, 0.25f, vary * weight * 1.2f); break;
            }
        }
    }

    public void Update(Vector3 ear, Vector3 right, float height, Daylight light)
    {
        Mixer.Listen(ear, right);
        wind(Math.Clamp(0.16f + height * 0.008f, 0.1f, 0.6f));
        crickets(0.12f * light.Stars);
    }

    private float[] Pick(float[][] clips) => clips[random.Next(clips.Length)];
    private static float[][] Variations(Func<int, float[]> make, int count) =>
        [.. Enumerable.Range(1, count).AsParallel().AsOrdered().Select(make)];
}

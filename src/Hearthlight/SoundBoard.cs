using System.Numerics;
using Axiom.Audio;
using Axiom.Core.World;
using Axiom.Sim;

/// <summary>Turns what happens in the world into sound.</summary>
internal sealed class SoundBoard
{
    private readonly Random random = new(7);
    private readonly float[][] steps = Variations(Synth.Footstep, 6), knocks = Variations(Synth.Knock, 5), whooshes = Variations(Synth.Whoosh, 3),
        splashes = Variations(Synth.Splash, 4), wading = Variations(Synth.Wade, 5), creaks = Variations(Synth.Creak, 3), clangs = Variations(Synth.Clang, 5), whets = Variations(Synth.Whet, 4), bells = Variations(Synth.Bell, 1), giggles = Variations(Voices.Giggle, 6),
        croaks = Variations(Voices.Croak, 4), barks = Variations(Voices.Bark, 4), meows = Variations(Voices.Meow, 4), moos = Variations(Voices.Moo, 5), bleats = Variations(Voices.Bleat, 5), grunts = Variations(Voices.Grunt, 6);
    private readonly Action<float> wind, crickets, stream, lapping, falling;
    private Vector3 waterHeardAt = new(float.MaxValue);
    private (float Stream, float Lake) water;

    public Mixer Mixer { get; } = new();

    public SoundBoard()
    {
        wind = Mixer.PlayLoop(Synth.Wind(1));
        crickets = Mixer.PlayLoop(Synth.Crickets(2));
        stream = Mixer.PlayLoop(Synth.Stream(3));
        falling = Mixer.PlayLoop(Synth.Waterfall(5));
        lapping = Mixer.PlayLoop(Synth.Lapping(4));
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
                case SoundKind.Wade: Mixer.Play(Pick(wading), s.Position, 0.15f + s.Strength * 0.35f, vary); break;
                case SoundKind.Splash: Mixer.Play(Pick(splashes), s.Position, 0.2f + s.Strength, vary * MathF.Sqrt(weight)); break;
                case SoundKind.Creak: Mixer.Play(Pick(creaks), s.Position, s.Strength, vary); break;
                case SoundKind.Clang: Mixer.Play(Pick(clangs), s.Position, s.Strength, 0.97f + 0.06f * random.NextSingle()); break;
                case SoundKind.Whet: Mixer.Play(Pick(whets), s.Position, s.Strength, vary); break;
                case SoundKind.Bell: Mixer.Play(Pick(bells), s.Position, s.Strength * 2.2f); break;
                case SoundKind.Giggle: Mixer.Play(Pick(giggles), s.Position, s.Strength, vary / MathF.Sqrt(s.Mass / 0.75f)); break;
                // The mass of an animal is how deep its voice is: 1 is usual.
                case SoundKind.Croak: Mixer.Play(Pick(croaks), s.Position, s.Strength, vary / s.Mass); break;
                case SoundKind.Bark: Mixer.Play(Pick(barks), s.Position, s.Strength, vary / s.Mass); break;
                case SoundKind.Meow: Mixer.Play(Pick(meows), s.Position, s.Strength, vary / s.Mass); break;
                case SoundKind.Moo: Mixer.Play(Pick(moos), s.Position, s.Strength, vary / MathF.Sqrt(s.Mass)); break;
                case SoundKind.Bleat: Mixer.Play(Pick(bleats), s.Position, s.Strength, vary / MathF.Sqrt(s.Mass)); break;
                case SoundKind.Grunt: Mixer.Play(Pick(grunts), s.Position, s.Strength, vary / MathF.Sqrt(s.Mass)); break;
                case SoundKind.PickUp: Mixer.Play(Pick(knocks), s.Position, 0.25f, vary * weight * 1.2f); break;
            }
        }
    }

    public void Update(Vector3 ear, Vector3 right, float height, Daylight light, Terrain terrain, float windy, float warmth, IReadOnlyList<Waterfall> falls, float gust)
    {
        Mixer.Listen(ear, right);
        wind(Math.Clamp(0.06f + height * 0.008f + 0.055f * gust, 0.05f, 0.9f));
        crickets(0.12f * light.Stars * Terrain.Smooth(9, 14, warmth));
        if (Vector3.DistanceSquared(ear, waterHeardAt) > 1) (water, waterHeardAt) = (Waters.Loudness(terrain, ear), ear);
        stream(water.Stream * 0.55f);
        falling(Waterfalls.Roar(falls, ear) * 0.8f);
        lapping(water.Lake * (0.12f + 0.25f * windy));
    }

    private float[] Pick(float[][] clips) => clips[random.Next(clips.Length)];
    private static float[][] Variations(Func<int, float[]> make, int count) =>
        [.. Enumerable.Range(1, count).AsParallel().AsOrdered().Select(make)];
}

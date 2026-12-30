using System.Numerics;

namespace Axiom.Audio;

/// <summary>Blends playing sounds into stereo. Safe to use from the game and the sound thread together.</summary>
public sealed class Mixer
{
    private const int MaxVoices = 48;

    private sealed class Voice
    {
        public required float[] Clip;
        public double At;
        public float Speed = 1, Left, Right, TargetLeft, TargetRight;
        public bool Loop;
    }

    private readonly Lock guard = new();
    private readonly List<Voice> voices = [];
    private Vector3 ear, right = Vector3.UnitX;

    public float Volume { get; set; } = 0.8f;
    public int Playing { get { lock (guard) return voices.Count; } }

    /// <summary>Places the listener.</summary>
    public void Listen(Vector3 position, Vector3 rightward)
    {
        lock (guard) (ear, right) = (position, rightward);
    }

    /// <summary>Plays a clip once at a place in the world. Speed changes its pitch.</summary>
    public void Play(float[] clip, Vector3 position, float volume = 1, float speed = 1)
    {
        lock (guard)
        {
            if (voices.Count >= MaxVoices) return;
            var to = position - ear;
            float distance = to.Length();
            float level = volume / (1 + distance * distance / 40);
            if (level < 0.002f) return;
            float pan = distance > 0.1f ? Vector3.Dot(to / distance, right) * MathF.Min(distance / 2, 1) * 0.8f : 0;
            float l = level * MathF.Sqrt((1 - pan) / 2), r = level * MathF.Sqrt((1 + pan) / 2);
            voices.Add(new() { Clip = clip, Speed = speed, Left = l, Right = r, TargetLeft = l, TargetRight = r });
        }
    }

    /// <summary>Starts a background loop, silent at first. The result sets its volume.</summary>
    public Action<float> PlayLoop(float[] clip)
    {
        var voice = new Voice { Clip = clip, Loop = true };
        lock (guard) voices.Add(voice);
        return volume => { lock (guard) voice.TargetLeft = voice.TargetRight = volume * 0.7f; };
    }

    /// <summary>Fills a buffer with left and right samples in turn.</summary>
    public void Mix(Span<float> output)
    {
        output.Clear();
        lock (guard)
        {
            for (int v = voices.Count - 1; v >= 0; v--)
            {
                var voice = voices[v];
                for (int i = 0; i + 1 < output.Length; i += 2)
                {
                    int at = (int)voice.At;
                    if (at >= voice.Clip.Length)
                    {
                        if (!voice.Loop) { voices.RemoveAt(v); break; }
                        voice.At -= voice.Clip.Length;
                        at = (int)voice.At;
                    }
                    float next = at + 1 < voice.Clip.Length ? voice.Clip[at + 1] : voice.Loop ? voice.Clip[0] : 0;
                    float sample = float.Lerp(voice.Clip[at], next, (float)(voice.At - at));
                    voice.Left += (voice.TargetLeft - voice.Left) * 0.0002f;
                    voice.Right += (voice.TargetRight - voice.Right) * 0.0002f;
                    output[i] += sample * voice.Left;
                    output[i + 1] += sample * voice.Right;
                    voice.At += voice.Speed;
                }
            }
        }
        // Rounds off loud moments instead of clipping them.
        for (int i = 0; i < output.Length; i++) output[i] = MathF.Tanh(output[i] * Volume);
    }
}

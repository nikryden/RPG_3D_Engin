using System.Numerics;
using Axiom.Audio;
using Xunit;

public class AudioTests
{
    [Fact]
    public void Generated_sounds_are_clean_and_repeatable()
    {
        foreach (var make in (Func<int, float[]>[])[Synth.Footstep, Synth.Knock, Synth.Whoosh, Synth.Wind, Synth.Crickets, Synth.Splash, Synth.Wade, Synth.Stream, Synth.Lapping, Synth.Waterfall])
        {
            var clip = make(3);
            Assert.Equal(clip, make(3));
            Assert.All(clip, s => Assert.InRange(s, -1, 1));
            Assert.InRange(clip.Average(), -0.05f, 0.05f);
            Assert.True(clip.Max(MathF.Abs) > 0.2f);
        }
    }

    [Fact]
    public void Loops_have_no_click_at_the_seam()
    {
        foreach (var make in (Func<int, float[]>[])[Synth.Wind, Synth.Stream, Synth.Lapping, Synth.Waterfall]) CheckSeam(make(1));
    }

    private static void CheckSeam(float[] clip)
    {
        float largest = clip.Zip(clip.Skip(1), (a, b) => MathF.Abs(a - b)).Max();
        Assert.True(MathF.Abs(clip[^1] - clip[0]) <= largest * 1.5f);
    }

    [Fact]
    public void Sounds_come_from_their_side_fade_with_distance_and_end()
    {
        var clip = Synth.Knock(1);
        (float Left, float Right) Hear(Vector3 from)
        {
            var mixer = new Mixer();
            mixer.Listen(Vector3.Zero, Vector3.UnitX);
            mixer.Play(clip, from);
            var buffer = new float[clip.Length * 2 + 8];
            mixer.Mix(buffer);
            Assert.Equal(0, mixer.Playing);
            float Energy(int side) => buffer.Where((_, i) => i % 2 == side).Sum(s => s * s);
            return (Energy(0), Energy(1));
        }
        var right = Hear(new(4, 0, 0));
        Assert.True(right.Right > 3 * right.Left);
        Assert.True(Hear(new(0, 0, 30)).Left < 0.05f * Hear(new(0, 0, 2)).Left);
    }
}

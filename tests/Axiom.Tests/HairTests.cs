using System.Numerics;
using Axiom.Core.People;
using Xunit;

namespace Axiom.Tests;

/// <summary>Hair that swings, and the traits that bodies are made from.</summary>
public class HairTests
{
    private static Vector3 After(Tresses hair, Vector3 head, Vector3 speed, Vector3 air, float seconds, float frames = 60)
    {
        for (int i = 1; i <= seconds * frames; i++) hair.Advance(head + speed * (i / frames), default, air, 0, 1 / frames);
        return hair.Away;
    }

    [Fact]
    public void HairStaysBehindWhenTheHeadStartsAndComesToRest()
    {
        var hair = new Tresses();
        After(hair, new(0, 1.7f, 0), default, default, 0.5f);
        Assert.True(hair.Away.Length() < 0.001f);
        var start = After(hair, new(0, 1.7f, 0), new(0, 0, 3), default, 0.15f);
        Assert.True(start.Z < -0.015f, $"{start}");
        // Whoever stops has the hair come forward, and then it hangs still.
        var stop = After(hair, new(0, 1.7f, 0.45f), default, default, 3);
        Assert.True(stop.Length() < 0.006f, $"{stop}");
    }

    [Fact]
    public void WindLiftsHairAndNeverTearsItOff()
    {
        var breeze = After(new(), new(0, 1.7f, 0), default, new(3, 0, 0), 4);
        var storm = After(new(), new(0, 1.7f, 0), default, new(14, 0, 0), 4);
        Assert.True(breeze.X > 0.003f && storm.X > breeze.X, $"{breeze} {storm}");
        Assert.InRange(storm.Length(), 0.10f, 0.20f);
        // It does not depend on how many pictures a second are drawn.
        Assert.True(Vector3.Distance(After(new(), new(0, 1.7f, 0), new(0, 0, 2), new(4, 0, 0), 1, 30), After(new(), new(0, 1.7f, 0), new(0, 0, 2), new(4, 0, 0), 1, 144)) < 0.012f);
        // Nobody who appears somewhere else pulls the hair along.
        var hair = new Tresses();
        After(hair, default, default, default, 1);
        hair.Advance(new(50, 0, 0), default, default, 0, 1 / 60f);
        Assert.True(hair.Away.Length() < 0.001f);
    }

    [Fact]
    public void TheShaderKnowsHowManyJointsThereAre() =>
        Assert.Contains($"static const uint Joints = {Skeleton.Count};", File.ReadAllText(Path.Combine(Repo.Root, "src", "Axiom.Render", "Shaders", "vertex.hlsl")));

    [Fact]
    public void ChildrenOfAflynHaveParents()
    {
        string folder = Path.Combine(Repo.Root, "content", "people");
        int children = 0;
        foreach (string file in Directory.GetFiles(folder, "*.look"))
            if (File.ReadLines(file).FirstOrDefault(l => l.StartsWith("child of ")) is { } line)
            {
                children++;
                var parents = line.Split(' ')[2..4];
                Assert.Contains(parents, p => p != "?");
                Assert.All(parents.Where(p => p != "?"), p => Assert.True(File.Exists(Path.Combine(folder, p + ".look")), $"{file}: no {p}"));
            }
        Assert.True(children >= 6);
    }
}

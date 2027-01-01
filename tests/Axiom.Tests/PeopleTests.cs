using System.Numerics;
using Axiom.Core.Imaging;
using Axiom.Core.People;
using Xunit;

namespace Axiom.Tests;

public class PeopleTests
{
    [Theory]
    [InlineData(Act.Forge), InlineData(Act.Heat), InlineData(Act.Grind), InlineData(Act.Wipe), InlineData(Act.Write), InlineData(Act.Drink), InlineData(Act.Whet), InlineData(Act.Preach), InlineData(Act.Shop), InlineData(Act.Kindle)]
    public void ToolsStayInTheHandAndDoNotJump(Act act)
    {
        var s = Body.Load(Path.Combine(Repo.Root, "content", "people", "ragna.body"), _ => null!).Skeleton;
        var before = new Dictionary<int, Matrix4x4>();
        // Iron changes its color, but it lies in the same tongs. So the order tells which tool it is.
        for (float time = 0; time < 30; time += 1 / 60f)
        {
            var pose = new Pose(s);
            Acts.At(s, act, time).Solve(pose);
            pose.Place();
            Vector3 left = pose.At(Joint.LeftHand).Translation, right = pose.At(Joint.RightHand).Translation;
            foreach (var (i, tool) in Crafts.Tools(s, act, time).Index())
            {
                float far = MathF.Min(Away(left, tool.Place), Away(right, tool.Place));
                Assert.True(far < 0.16f, $"{tool.Model} is {far:0.00} m away from the hands at {time:0.0} s");
                var now = tool.Place.Place;
                // The whole work begins anew after a while, which the smith never reaches.
                if (before.TryGetValue(i, out var last) && (act is not (Act.Forge or Act.Heat) || time < 6.9f))
                {
                    Assert.True(Vector3.Distance(now.Translation, last.Translation) < 0.12f, $"{tool.Model} jumps at {time:0.00}");
                    Assert.True(Vector3.Dot(new(now.M11, now.M12, now.M13), new(last.M11, last.M12, last.M13)) > 0.9f, $"{tool.Model} flips at {time:0.00}");
                }
                before[i] = now;
            }
        }

        static float Away(Vector3 hand, Acts.Shaft tool)
        {
            var along = tool.Head - tool.Butt;
            float t = Math.Clamp(Vector3.Dot(hand - tool.Butt, along) / along.LengthSquared(), 0, 1);
            return Vector3.Distance(hand, tool.Butt + along * t);
        }
    }

    private static readonly Image Dot = new(1, 1, [255, 255, 255, 255]);
    private static string File(string name) => Path.Combine(Repo.Root, "content", "people", name);
    private static readonly Lazy<Body> Traveller = new(() => Body.Load(File("traveller.body"), _ => Dot));
    internal static Skeleton Bones => Traveller.Value.Skeleton;

    public static TheoryData<string> Everybody => [.. Directory.GetFiles(Path.Combine(Repo.Root, "content", "people"), "*.body").Select(f => Path.GetFileNameWithoutExtension(f)!)];

    [Theory, MemberData(nameof(Everybody))]
    public void BodiesAreWhole(string name)
    {
        var body = Body.Load(File(name + ".body"), p => { Assert.True(System.IO.File.Exists(File(p)), p); return Dot; });
        Assert.InRange(body.Model.Bounds.Size.Y, 1.5f, 2);
        Assert.InRange(body.Model.Bounds.Min.Y, -0.03f, 0.03f);
        Assert.Equal(3, body.Model.Levels.Count);
        Assert.True(body.Skeleton[Joint.LeftHand].X > 0.3f && body.Skeleton[Joint.RightHand].X < -0.3f);
        foreach (var part in body.Model.Levels.SelectMany(l => l))
        {
            Assert.All(part.Mesh.Indices, i => Assert.True(i < part.Mesh.Vertices.Length));
            Assert.All(part.Mesh.Vertices, v => Assert.True((v.Data & 255) < (ulong)Skeleton.Count && (v.Data >> 8 & 255) < (ulong)Skeleton.Count && (v.Data >> 16 & 255) < (ulong)Skeleton.Count));
        }
    }

    [Fact]
    public void ReadsWhatItWrites()
    {
        var bytes = new byte[37 * 21 * 4];
        new Random(3).NextBytes(bytes);
        using var file = new MemoryStream();
        new Image(37, 21, bytes).WritePng(file);
        var read = PngReader.Read(file.ToArray());
        Assert.Equal((37, 21), (read.Width, read.Height));
        for (int i = 0; i < bytes.Length; i++)
            if (i % 4 != 3) Assert.Equal(bytes[i], read.Rgba[i]);
    }

    [Theory, InlineData(1.3f), InlineData(2.6f), InlineData(6f)]
    public void FeetStandStillOnTheGround(float speed)
    {
        // While a foot is flat on the ground, it moves back exactly as fast as the body moves forward.
        float length = Gait.StrideLength(speed), down = Gait.Standing(speed);
        float? spot = null;
        for (float phase = 0.2f * down; phase < 0.48f * down; phase += 0.01f)
        {
            var foot = Gait.At(Bones, phase, speed).Left.Foot;
            spot ??= foot.Z + phase * length;
            Assert.Equal(spot.Value, foot.Z + phase * length, 0.002f);
            Assert.Equal(Bones[Joint.LeftFoot].Y, foot.Y, 0.002f);
        }
    }

    [Theory, InlineData(1.3f), InlineData(2.6f), InlineData(6f)]
    public void WalkingIsSmoothAndReachesItsFeet(float speed)
    {
        var pose = new Pose(Bones);
        Vector3? before = null;
        const float step = 0.005f;
        for (float stride = 0; stride < 1.01f; stride += step)
        {
            var stance = Gait.At(Bones, stride, speed);
            stance.Solve(pose);
            pose.Place();
            var ankle = pose.At(Joint.LeftFoot).Translation;
            Assert.True(ankle.Y > Bones[Joint.LeftFoot].Y - 0.03f, "a foot is below the ground");
            // On the ground the leg must reach. In the air it may fall short a little.
            if (stride % 1 < Gait.Standing(speed)) Assert.True(Vector3.Distance(ankle, stance.Left.Foot) < 0.02f, $"the leg is too short at {stride:0.00}: {Vector3.Distance(ankle, stance.Left.Foot):0.000}");
            if (before is { } b) Assert.True(Vector3.Distance(b, ankle) < step * Gait.StrideLength(speed) * 4 + 0.004f, $"a foot jumps at {stride:0.00}");
            before = ankle;
        }
    }

    [Theory, InlineData(Act.Stand), InlineData(Act.Sit), InlineData(Act.Knead), InlineData(Act.Hoe), InlineData(Act.Chop), InlineData(Act.Warm), InlineData(Act.Talk), InlineData(Act.Mend), InlineData(Act.Sleep), InlineData(Act.Pick), InlineData(Act.Put), InlineData(Act.Cover)]
    public void WorkIsWithinReach(Act act)
    {
        var pose = new Pose(Bones);
        for (float time = 0; time < 9; time += 0.05f)
        {
            var stance = Acts.At(Bones, act, time);
            stance.Solve(pose);
            pose.Place();
            foreach (int side in (int[])[1, -1])
            {
                var half = side > 0 ? stance.Left : stance.Right;
                Assert.InRange(Vector3.Distance(pose.At(Skeleton.Side(Joint.LeftFoot, side)).Translation, half.Foot), 0, 0.03f);
                if (stance.HandsFixed < 1) continue;
                float off = Vector3.Distance(pose.At(Skeleton.Side(Joint.LeftHand, side)).Translation, half.Hand);
                Assert.True(off < 0.06f, $"hand {side} is {off:0.000} m away at {time:0.00} s");
            }
        }
    }

    /// <summary>Everything except lying down, which nobody does while swimming.</summary>
    private static readonly Act[] Work = [.. Enum.GetValues<Act>().Where(a => a != Act.Sleep)];

    [Theory, InlineData(Act.Sit), InlineData(Act.Knead), InlineData(Act.Mend)]
    public void PeopleAreBusyFromTheFirstMoment(Act act)
    {
        var first = new Mover(Bones, 1).Update(new Motion(default, 0) { Act = act, ActTime = 2 }, 0);
        var plan = new Pose(Bones);
        Acts.At(Bones, act, 2).Solve(plan);
        first.Place();
        plan.Place();
        foreach (var joint in (Joint[])[Joint.Hips, Joint.LeftHand, Joint.RightHand, Joint.LeftFoot])
            Assert.InRange(Vector3.Distance(first.At(joint).Translation, plan.At(joint).Translation), 0, 0.02f);
    }

    [Fact]
    public void GettingUpIsSmooth()
    {
        var mover = new Mover(Bones, 1);
        Vector3? before = null;
        for (int i = 0; i < 480; i++)
        {
            var pose = mover.Update(new Motion(default, 0) { Act = i / 120 % 2 == 0 ? Act.Sleep : Act.Stand, ActTime = i / 60f, LookAt = new(1, 1.6f, 2) }, 1 / 60f);
            pose.Place();
            var head = pose.At(Joint.Head).Translation;
            if (before is { } b) Assert.InRange(Vector3.Distance(b, head), 0, 0.09f);
            before = head;
        }
    }

    [Fact]
    public void BodiesNeverTearWhateverHappens()
    {
        // Everything changes at once, as in play: no joint may jump far within one frame.
        var mover = new Mover(Bones, 5);
        var random = new Random(8);
        Vector3? before = null;
        var motion = new Motion(default, 0);
        for (int i = 0; i < 4000; i++)
        {
            if (i % 45 == 0)
                motion = motion with
                {
                    Speed = random.Next(3) * 2.5f, Swimming = random.Next(5) == 0, Airborne = random.Next(5) == 0, Act = Work[random.Next(Work.Length)],
                    Speaking = random.Next(2) == 0, LookAt = random.Next(2) == 0 ? new(random.Next(-5, 5), 1.5f, 3) : null, Carried = random.Next(3) == 0 ? new(0, 1, 0.6f, 0.2f) : null,
                };
            motion = motion with { Stride = motion.Stride + motion.Speed / 60 / Gait.StrideLength(motion.Speed), ActTime = motion.ActTime + 1 / 60f };
            var pose = mover.Update(motion, 1 / 60f);
            pose.Place();
            var head = pose.At(Joint.Head).Translation;
            Assert.True(float.IsFinite(head.X + head.Y + head.Z));
            if (before is { } b) Assert.True(Vector3.Distance(b, head) < 0.12f, $"the head jumps {Vector3.Distance(b, head):0.00} m at {i}");
            before = head;
        }
    }

    [Fact]
    public void PersonFilesSayWhatIsWrong()
    {
        var card = PersonCard.Read("person Ann\nwork miller\nat 6 stand mill\nat 21:30 sleep bed\nsay hello 5-10: Early! See the [wheel].\nsay hello: Good day.\nsay wheel: It turns.\nsay rest 22-4: Late.\n");
        Assert.Equal(("Ann", "miller"), (card.Name, card.Work));
        Assert.Equal(Act.Sleep, card.DutyAt(3)!.Act);
        Assert.Equal(Act.Stand, card.DutyAt(12)!.Act);
        Assert.Equal(21.5f, card.Day[1].Hour);
        Assert.Equal("Good day.", card.AnswerTo("hello", 12));
        Assert.Equal(["wheel"], PersonCard.TopicsIn(card.AnswerTo("hello", 6)!));
        Assert.Equal("Early! See the wheel.", PersonCard.Plain(card.AnswerTo("hello", 6)!));
        Assert.NotNull(card.AnswerTo("rest", 1));
        Assert.Null(card.AnswerTo("rest", 12));

        string Wrong(string text) => Assert.Throws<InvalidDataException>(() => PersonCard.Read(text)).Message;
        Assert.Contains("line 2", Wrong("person A\nat 6 juggle mill"));
        Assert.Contains("say wheel", Wrong("person A\nsay hello: The [wheel]."));
        Assert.Contains("person NAME", Wrong("work miller"));
        Assert.Contains("line 2", Wrong("person A\nat 25 stand mill"));
    }
}

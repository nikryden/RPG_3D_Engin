using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.People;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>Feet stand on what is seen: on boards, on the steps of stairs and on the rungs of a ladder.</summary>
public class FootingTests
{
    private static readonly Skeleton Bones = Body.Load(Path.Combine(Repo.Root, "content", "people", "traveller.body"), _ => new(1, 1, [255, 255, 255, 255])).Skeleton;

    /// <summary>How high the soles are above what is below them, one per foot. Below 0 they are in it.</summary>
    private static IEnumerable<(float Gap, Vector3 At)> Soles(GameWorld world, Pose pose)
    {
        var walker = world.Player;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, walker.Facing);
        foreach (int side in (int[])[1, -1])
        {
            // The ball of the foot, which is what stands on a step.
            var toes = Skeleton.Side(Joint.LeftToes, side);
            var at = walker.Position + Vector3.Transform(pose.At(toes).Translation, turn);
            yield return (at.Y - Bones[toes].Y - world.FootingAt(at.X, at.Z, at.Y), at);
        }
    }

    private static Motion See(GameWorld world)
    {
        var w = world.Player;
        var at = w.Position;
        return new(at, w.Facing)
        {
            Stride = w.Stride, Speed = w.Speed, Airborne = !w.OnGround && w.Climbing is null, Rise = w.Velocity.Y, Climb = w.Climbing,
            Ground = (x, z) => world.FootingAt(x, z, at.Y), Flight = world.FlightAt(at, w.Facing),
        };
    }

    [Theory, InlineData(false), InlineData(true)]
    public void FeetStandOnBoardsAndSteps(bool run)
    {
        var (world, place, rise) = UpstairsTests.In("cottage");
        using var _ = world;
        var mover = new Mover(Bones, 3);
        float speed = run ? 5.6f : 1.9f, deepest = 0, highest = 0, lowKnee = 10;
        int climbing = 0;
        var upright = new List<float>();
        for (int k = 0; k < 2; k++)
        {
            var goal = Vector3.Transform(k == 0 ? rise.Top + new Vector3(0, 0, -0.3f) : rise.Foot + new Vector3(0, 0, 0.5f), place);
            for (int i = 0; i < 60 * 10; i++)
            {
                var gap = (goal - world.Player.Position) with { Y = 0 };
                if (gap.Length() < 0.15f) break;
                world.Advance(new(Vector3.Normalize(gap) * speed));
                var motion = See(world);
                var pose = mover.Update(motion, 1 / 60f);
                pose.Place();
                if (i < 30) continue;
                var soles = Soles(world, pose).ToList();
                deepest = MathF.Min(deepest, soles.Min(s => s.Gap));
                highest = MathF.Max(highest, soles.Min(s => s.Gap));
                if (motion.Flight is null) continue;
                climbing++;
                upright.Add(Vector3.Normalize(pose.At(Joint.Head).Translation - pose.At(Joint.Hips).Translation).Y);
                // The knees are in front of the body, not beside it like those of a frog.
                foreach (var knee in (ReadOnlySpan<Joint>)[Joint.LeftKnee, Joint.RightKnee]) lowKnee = MathF.Min(lowKnee, 0.24f - MathF.Abs(pose.At(knee).Translation.X));
            }
        }
        Assert.True(climbing > 60, "it takes a while to climb stairs");
        Assert.InRange(deepest, -0.035f, 0);
        Assert.InRange(highest, 0, run ? 0.16f : 0.06f);
        Assert.True(lowKnee > 0, "knees point ahead");
        Assert.InRange(upright.Min(), 0.94f, 1);
    }

    [Fact]
    public void OnALadderFeetAreOnRungsAndNobodyDropsAtTheTop()
    {
        var (world, place, rise) = UpstairsTests.In("fisher-cottage");
        using var _ = world;
        var mover = new Mover(Bones, 3);
        var goal = Vector3.Transform(rise.Top + new Vector3(-1.2f, 0, 0), place);
        Vector3 foot = Vector3.Transform(rise.Foot, place), up = Vector3.Normalize(Vector3.Transform(rise.Top, place) - foot);
        float highest = 0, lowest = 10, off = 0, wide = 0;
        int held = 0, there = 0;
        for (int i = 0; i < 60 * 10; i++)
        {
            var gap = (goal - world.Player.Position) with { Y = 0 };
            world.Advance(new(gap.Length() < 0.1f ? default : Vector3.Normalize(gap) * 1.9f));
            var pose = mover.Update(See(world), 1 / 60f);
            pose.Place();
            float hips = world.Player.Position.Y + pose.At(Joint.Hips).Translation.Y;
            highest = MathF.Max(highest, hips);
            if (world.Player.Climbing is null && world.Player.Position.Y > 5 && ++there > 0) lowest = MathF.Min(lowest, hips);
            if (world.Player.Climbing is not { Time: 0 } climb || climb.Reach is < 0.6f or > 4.5f) continue;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, world.Player.Facing);
            foreach (int side in (ReadOnlySpan<int>)[1, -1])
            {
                wide = MathF.Max(wide, MathF.Abs(pose.At(Skeleton.Side(Joint.LeftKnee, side)).Translation.X));
                // While a foot holds, it is just above a rung.
                float p = climb.Reach + (side > 0 ? 0.5f : 0);
                if (p - MathF.Floor(p) is < 0.05f or > 0.62f) continue;
                var toes = Skeleton.Side(Joint.LeftToes, side);
                var at = world.Player.Position + Vector3.Transform(pose.At(toes).Translation - new Vector3(0, Bones[toes].Y, 0), turn) - foot;
                float along = Vector3.Dot(at, up) / Climbing.Rung;
                off = MathF.Max(off, MathF.Abs(along - MathF.Round(along)) * Climbing.Rung);
                held++;
            }
        }
        Assert.True(held > 100);
        Assert.InRange(off, 0, 0.09f);
        Assert.InRange(wide, 0, 0.30f);
        Assert.True(there > 30);
        Assert.True(lowest > highest - 0.12f, $"hips dropped from {highest} to {lowest}");
    }
}

using System.Numerics;
using Axiom.Core;
using Axiom.Core.Beasts;

/// <summary>Shows one round of what an animal can do, from 0 to 1.</summary>
internal sealed class BeastShow(Rig rig, string act)
{
    private readonly bool legs = rig.Bones.Any(b => b.Name == "tail4"), cat = rig.Coat is Coat.GrayTabby or Coat.RedTabby or Coat.BlackCat;

    /// <summary>Room for the movement around the animal.</summary>
    public Bounds Space(Bounds b) => new(b.Min - b.Size * 0.10f, b.Max + b.Size * 0.10f);

    public RigPose At(float t) => legs ? FourLegs(t) : rig.Coat switch
    {
        Coat.Perch or Coat.Roach or Coat.Pike => Swim(t),
        Coat.Frog => Frog(t),
        _ => Fly(t),
    };

    private RigPose Frog(float t)
    {
        var pose = new RigPose(rig);
        var what = act switch { "hop" => FrogAct.Hop, "swim" => FrogAct.Swim, "float" => FrogAct.Float, _ => FrogAct.Sit };
        FrogStance.At(what, t * (what == FrogAct.Hop ? FrogStance.Push + 0.3f + FrogStance.Settle : FrogStance.Kick)).Pose(pose, 0, act == "croak" ? MathF.Abs(MathF.Sin(t * MathF.PI)) : 0);
        return pose;
    }

    private RigPose Fly(float t)
    {
        var pose = new RigPose(rig);
        if (act == "fly") Flutter.Pose(pose, Flutter.Beat(t), Flutter.Body(t, 1).Nose);
        return pose;
    }

    private RigPose Swim(float t)
    {
        var pose = new RigPose(rig);
        FishSwim.Pose(pose, act switch { "stand" => new(t, 0, 0, 1, t), "turn" => new(t, 0.5f, 1.6f), _ => new(t, 1) });
        return pose;
    }

    private RigPose FourLegs(float t)
    {
        var body = new BeastBody(rig);
        float height = body.Height, unit = MathF.Sqrt(9.81f * height);
        (float speed, float prowl) = act switch { "walk" => (0.45f * unit, 0f), "trot" => (1.05f * unit, 0), "gallop" => (2.4f * unit, 0), "prowl" => (0.24f * unit, 1), "sniffing" => (0.3f * unit, 0), _ => (0, 0) };
        var mover = new BeastMover(body, cat, 0.3f);
        var motion = new BeastMotion(default, 0) { Speed = speed, Prowl = prowl, Stride = t, Sniffing = act == "sniffing", Panting = act == "trot", Wag = act == "glad" ? 1 : 0, Flies = act == "flies" };
        if (speed == 0 && act is not ("glad" or "flies")) motion = act == "leap" ? motion with { Air = t } : motion with { Act = Enum.Parse<BeastAct>(act, true), ActTime = 1 + t * 4.6f };
        // Long enough for tails and heads to settle.
        for (int i = 0; i < 200; i++) mover.Update(motion, 1 / 60f);
        return mover.Update(motion, 0.0001f + t * 0.22f);
    }
}

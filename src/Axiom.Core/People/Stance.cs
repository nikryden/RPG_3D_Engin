using System.Numerics;

namespace Axiom.Core.People;

/// <summary>One leg and one arm. Places are in the space of the body, in meters.</summary>
public struct SideStance
{
    /// <summary>Where the ankle is.</summary>
    public Vector3 Foot;
    /// <summary>Toes down is positive.</summary>
    public float FootPitch, Toes;
    /// <summary>The way the knee points.</summary>
    public Vector3 Knee;
    public Vector3 Hand;
    /// <summary>The way the elbow points.</summary>
    public Vector3 Elbow;
    /// <summary>0 is a stretched hand, 1.5 a fist.</summary>
    public float Curl;
    /// <summary>The shoulder: up, and forward.</summary>
    public Vector2 Shoulder;
    /// <summary>The hand bends towards the palm.</summary>
    public float Wrist;
    /// <summary>1: the palm looks down and the fingers forward, whatever the arm does. They point up by Raised, in radians.</summary>
    public float Flat, Raised;
    /// <summary>1: the hand closes around something upright, with the thumb on top.</summary>
    public float Post;

    public static SideStance Mix(in SideStance a, in SideStance b, float t) => new()
    {
        Foot = Vector3.Lerp(a.Foot, b.Foot, t), FootPitch = float.Lerp(a.FootPitch, b.FootPitch, t), Toes = float.Lerp(a.Toes, b.Toes, t),
        Knee = Vector3.Lerp(a.Knee, b.Knee, t), Hand = Vector3.Lerp(a.Hand, b.Hand, t), Elbow = Vector3.Lerp(a.Elbow, b.Elbow, t), Curl = float.Lerp(a.Curl, b.Curl, t),
        Shoulder = Vector2.Lerp(a.Shoulder, b.Shoulder, t), Wrist = float.Lerp(a.Wrist, b.Wrist, t), Flat = float.Lerp(a.Flat, b.Flat, t), Post = float.Lerp(a.Post, b.Post, t), Raised = float.Lerp(a.Raised, b.Raised, t),
    };
}

/// <summary>
/// The plan for a body: where hips, hands and feet are. Stances can be mixed, and only then are the arms and legs bent
/// to reach, so feet stay on the ground while one movement turns into another.
/// </summary>
public struct Stance
{
    /// <summary>How far the hips are from where they were made.</summary>
    public Vector3 Shift;
    /// <summary>Pitch forward, yaw to the left and roll to the right.</summary>
    public Vector3 Hips, Spine, Chest;
    /// <summary>Head: yaw to the left and pitch down, seen from the body as a whole.</summary>
    public Vector2 Look;
    /// <summary>The head leans to the right.</summary>
    public float Tilt;
    /// <summary>0: hands move along with the chest. 1: they stay where they are.</summary>
    public float HandsFixed;
    public SideStance Left, Right;

    public static Stance Mix(in Stance a, in Stance b, float t) => t <= 0 ? a : t >= 1 ? b : new()
    {
        Shift = Vector3.Lerp(a.Shift, b.Shift, t), Hips = Vector3.Lerp(a.Hips, b.Hips, t), Spine = Vector3.Lerp(a.Spine, b.Spine, t), Chest = Vector3.Lerp(a.Chest, b.Chest, t),
        Look = Vector2.Lerp(a.Look, b.Look, t), Tilt = float.Lerp(a.Tilt, b.Tilt, t), HandsFixed = float.Lerp(a.HandsFixed, b.HandsFixed, t),
        Left = SideStance.Mix(a.Left, b.Left, t), Right = SideStance.Mix(a.Right, b.Right, t),
    };

    /// <summary>Standing still with hanging arms.</summary>
    public static Stance Standing(Skeleton s)
    {
        var stance = new Stance { Shift = new(0, -0.006f, 0), Left = Side(1), Right = Side(-1) };
        return stance;

        SideStance Side(int side)
        {
            var ankle = s[Skeleton.Side(Joint.LeftFoot, side)];
            return new()
            {
                Foot = new(s[Joint.LeftLeg].X * 1.05f * side, ankle.Y, s[Joint.Hips].Z + (side > 0 ? 0.035f : -0.03f)),
                Knee = new(0.18f * side, 0, 1),
                Hand = Arm(s, side, 0.02f, 0.24f, 0.15f, 0),
                Elbow = new(0.5f * side, 0, -1),
                Curl = 0.32f,
            };
        }
    }

    /// <summary>Where the hand is when the upper arm swings forward by an angle and the elbow is bent by another.</summary>
    public static Vector3 Arm(Skeleton s, int side, float forward, float bend, float apart, float inward)
    {
        float upper = s.Length(Joint.LeftArm, Joint.LeftElbow), lower = s.Length(Joint.LeftElbow, Joint.LeftHand);
        var shoulder = s[Skeleton.Side(Joint.LeftArm, side)];
        var first = Vector3.Normalize(new(apart * side, -MathF.Cos(forward), MathF.Sin(forward)));
        var second = Vector3.Normalize(new((apart * 0.4f - inward) * side, -MathF.Cos(forward + bend), MathF.Sin(forward + bend)));
        return shoulder + new Vector3(0.012f * side, -0.018f, 0) + first * upper + second * lower;
    }

    /// <summary>Bends a pose so that hands and feet are where they should be.</summary>
    public readonly void Solve(Pose pose)
    {
        var s = pose.Skeleton;
        pose.Shift = Shift;
        pose[Joint.Hips] = Pose.Turn(Hips.X, Hips.Y, Hips.Z);
        pose[Joint.Spine] = Pose.Turn(Spine.X, Spine.Y, Spine.Z);
        pose[Joint.Chest] = Pose.Turn(Chest.X, Chest.Y, Chest.Z);
        // The head keeps its own direction, whatever the chest does. The neck takes a part of the turn.
        var head = Pose.Turn(Look.Y, Look.X, Tilt);
        var toHead = Quaternion.Conjugate(pose.Total(Joint.Chest)) * head;
        pose[Joint.Neck] = Quaternion.Slerp(Quaternion.Identity, toHead, 0.45f);
        pose[Joint.Head] = Quaternion.Conjugate(pose[Joint.Neck]) * toHead;
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
            pose[Skeleton.Side(Joint.LeftCollar, side)] = Pose.Turn(0, -(side > 0 ? Left : Right).Shoulder.Y * side, ((side > 0 ? Left : Right).Shoulder.X - 0.10f) * side);
        pose.Place();
        Bend(pose, 1, Left);
        Bend(pose, -1, Right);
    }

    private readonly void Bend(Pose pose, int side, in SideStance plan)
    {
        var s = pose.Skeleton;
        Joint J(Joint left) => Skeleton.Side(left, side);
        pose.Reach(J(Joint.LeftLeg), J(Joint.LeftKnee), J(Joint.LeftFoot), pose.Into(Joint.Hips, plan.Foot), pose.TurnInto(Joint.Hips, plan.Knee));
        pose[J(Joint.LeftFoot)] = Quaternion.Conjugate(pose.Total(J(Joint.LeftKnee))) * Pose.Turn(plan.FootPitch);
        pose[J(Joint.LeftToes)] = Pose.Turn(plan.Toes);

        var collar = J(Joint.LeftCollar);
        var along = Vector3.Transform(plan.Hand - s[Joint.Chest], pose.At(Joint.Chest));
        var hand = Vector3.Lerp(along, plan.Hand, HandsFixed);
        var elbow = Vector3.TransformNormal(plan.Elbow, pose.At(Joint.Chest));
        pose.Reach(J(Joint.LeftArm), J(Joint.LeftElbow), J(Joint.LeftHand), pose.Into(collar, hand), pose.TurnInto(collar, elbow));
        // The palm looks to the body, so the hand bends around the way the arm goes to the front.
        pose[J(Joint.LeftHand)] = Quaternion.CreateFromAxisAngle(s.Way(J(Joint.LeftLittle1), J(Joint.LeftIndex1)), -side * plan.Wrist);
        if (plan.Flat > 0)
        {
            var fingers = Vector3.Normalize(new(-0.22f * side, MathF.Sin(plan.Raised), MathF.Cos(plan.Raised)));
            var turn = Quaternion.Conjugate(pose.Total(J(Joint.LeftElbow))) * s.HandTowards(side, fingers, -Vector3.UnitY);
            pose[J(Joint.LeftHand)] = Quaternion.Slerp(pose[J(Joint.LeftHand)], turn, plan.Flat);
        }
        if (plan.Post > 0)
        {
            var turn = Quaternion.Conjugate(pose.Total(J(Joint.LeftElbow))) * s.HandTowards(side, Vector3.UnitZ, new(-side, 0, 0));
            pose[J(Joint.LeftHand)] = Quaternion.Slerp(pose[J(Joint.LeftHand)], turn, plan.Post);
        }
        pose.Curl(side, plan.Curl);
    }
}

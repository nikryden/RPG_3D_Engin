using System.Numerics;

namespace Axiom.Core.People;

/// <summary>
/// How a body is bent: one turn for each joint, seen from its parent, and where the hips are. No turns at all is the
/// way it was made. Turns around X nod forward, around Y look to the left, around Z lean to the right.
/// </summary>
public sealed class Pose(Skeleton skeleton)
{
    private readonly Quaternion[] turns = [.. Enumerable.Repeat(Quaternion.Identity, Skeleton.Count)];
    private readonly Matrix4x4[] places = new Matrix4x4[Skeleton.Count];

    public Skeleton Skeleton => skeleton;

    /// <summary>How far the tips of long hair are from where they hang, in meters. See <see cref="Tresses"/>.</summary>
    public Vector3 Hair { get; set; }

    /// <summary>How far the hips are from where they were made, in meters.</summary>
    public Vector3 Shift { get; set; }

    public Quaternion this[Joint joint] { get => turns[(int)joint]; set => turns[(int)joint] = value; }

    /// <summary>Where a joint is and how it is turned, in the space of the body. Call <see cref="Place"/> first.</summary>
    public Matrix4x4 At(Joint joint) => places[(int)joint];

    public static Quaternion Turn(float x, float y = 0, float z = 0) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitZ, z) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, y) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, x);

    /// <summary>The smallest turn from one direction to another.</summary>
    public static Quaternion Between(Vector3 from, Vector3 to)
    {
        var axis = Vector3.Cross(from, to);
        float dot = Vector3.Dot(from, to);
        return dot < -0.9999f ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI) : Quaternion.Normalize(new(axis, 1 + dot));
    }

    /// <summary>How a joint is turned in the space of the body, from the turns of all its parents.</summary>
    public Quaternion Total(Joint joint)
    {
        var turn = turns[(int)joint];
        while (Skeleton.Parent(joint) is var parent && parent != joint) (turn, joint) = (turns[(int)parent] * turn, parent);
        return turn;
    }

    /// <summary>A place in the space of the body, seen from a joint as if the body were not bent. Call <see cref="Place"/> first.</summary>
    public Vector3 Into(Joint joint, Vector3 place)
    {
        var at = places[(int)joint];
        return Vector3.TransformNormal(place - at.Translation, Matrix4x4.Transpose(at)) + skeleton[joint];
    }

    public Vector3 TurnInto(Joint joint, Vector3 way) => Vector3.TransformNormal(way, Matrix4x4.Transpose(places[(int)joint]));

    /// <summary>
    /// Bends an arm or a leg so that its end is at a place, with the elbow or knee pointing a certain way. Both are seen
    /// from the joint that carries the limb. What is too far away is reached for with a straight limb.
    /// </summary>
    public void Reach(Joint upper, Joint middle, Joint end, Vector3 target, Vector3 pole)
    {
        Vector3 root = skeleton[upper], first = skeleton[middle] - root, second = skeleton[end] - skeleton[middle];
        float a = first.Length(), b = second.Length();
        var way = target - root;
        float far = Math.Clamp(way.Length(), MathF.Abs(a - b) + 0.01f, (a + b) * 0.9995f);
        way = Vector3.Normalize(way);
        var side = Vector3.Normalize(pole - way * Vector3.Dot(pole, way));
        float along = (a * a - b * b + far * far) / (2 * far);
        var bent = way * along + side * MathF.Sqrt(MathF.Max(a * a - along * along, 0));

        var turn = Between(first / a, Vector3.Normalize(bent));
        this[upper] = turn;
        var carried = Vector3.Transform(second / b, turn);
        this[middle] = Quaternion.Conjugate(turn) * Between(carried, Vector3.Normalize(way * far - bent)) * turn;
    }

    /// <summary>Bends the fingers of the left (1) or right (-1) hand: 0 is stretched out, 1.5 a fist.</summary>
    public void Curl(int side, float amount)
    {
        Joint First(int finger) => Skeleton.Side(Joint.LeftThumb1 + 2 * finger, side);
        var across = Vector3.Normalize(skeleton[First(1)] - skeleton[First(4)]);
        for (int finger = 1; finger <= 4; finger++)
        {
            float more = amount * (0.85f + 0.12f * finger);
            this[First(finger)] = Quaternion.CreateFromAxisAngle(across, -side * more);
            this[First(finger) + 1] = Quaternion.CreateFromAxisAngle(across, -side * more * 1.1f);
        }
        // The thumb closes towards the other fingers.
        var hand = Skeleton.Side(Joint.LeftHand, side);
        var palm = Vector3.Normalize(Vector3.Cross(across, skeleton.Way(hand, First(2)))) * -side;
        var close = Vector3.Normalize(Vector3.Cross(skeleton.Way(First(0), First(0) + 1), skeleton.Way(hand, First(2)) + palm * 0.8f));
        this[First(0)] = Quaternion.CreateFromAxisAngle(close, 0.25f + amount * 0.35f);
        this[First(0) + 1] = Quaternion.CreateFromAxisAngle(close, amount * 0.5f);
    }

    /// <summary>The middle of what a closed hand holds, and the way a handle runs through it, from the little finger to the first one. Call <see cref="Place"/> first.</summary>
    public (Vector3 At, Vector3 Along) Palm(int side)
    {
        Joint J(Joint left) => Skeleton.Side(left, side);
        var hand = J(Joint.LeftHand);
        var across = Vector3.Normalize(skeleton[J(Joint.LeftIndex1)] - skeleton[J(Joint.LeftLittle1)]);
        var palm = Vector3.Normalize(Vector3.Cross(across, skeleton.Way(hand, J(Joint.LeftMiddle1)))) * -side;
        var at = At(hand);
        return (At(J(Joint.LeftMiddle1)).Translation + Vector3.TransformNormal(palm, at) * 0.024f, Vector3.TransformNormal(across, at));
    }

    /// <summary>Standing still with hanging arms.</summary>
    public static Pose Standing(Skeleton skeleton)
    {
        var pose = new Pose(skeleton);
        Stance.Standing(skeleton).Solve(pose);
        return pose;
    }

    /// <summary>Works out where every joint ends up.</summary>
    public void Place()
    {
        for (int i = 0; i < places.Length; i++)
        {
            var joint = (Joint)i;
            var turn = Matrix4x4.CreateFromQuaternion(turns[i]);
            var parent = Skeleton.Parent(joint);
            places[i] = parent == joint
                ? turn * Matrix4x4.CreateTranslation(skeleton[joint] + Shift)
                : turn * Matrix4x4.CreateTranslation(skeleton[joint] - skeleton[parent]) * places[(int)parent];
        }
    }

    /// <summary>Moves part of the way to another pose.</summary>
    public void Blend(Pose other, float share)
    {
        if (share <= 0) return;
        Shift = Vector3.Lerp(Shift, other.Shift, share);
        for (int i = 0; i < turns.Length; i++) turns[i] = Quaternion.Slerp(turns[i], other.turns[i], share);
    }

    /// <summary>Adds one matrix per joint that moves points from where they were made to where they are now.</summary>
    public void AddTo(List<Matrix4x4> bones)
    {
        Place();
        for (int i = 0; i < places.Length; i++) bones.Add(Matrix4x4.CreateTranslation(-skeleton[(Joint)i]) * places[i]);
    }
}

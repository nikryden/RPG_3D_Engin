using System.Numerics;

namespace Axiom.Core.People;

/// <summary>The joints of a person, parents first. Left is +X, because people are built facing +Z.</summary>
public enum Joint
{
    Hips, Spine, Chest, Neck, Head, Jaw, Lids, LeftEye, RightEye,
    LeftCollar, LeftArm, LeftElbow, LeftHand,
    LeftThumb1, LeftThumb2, LeftIndex1, LeftIndex2, LeftMiddle1, LeftMiddle2, LeftRing1, LeftRing2, LeftLittle1, LeftLittle2,
    RightCollar, RightArm, RightElbow, RightHand,
    RightThumb1, RightThumb2, RightIndex1, RightIndex2, RightMiddle1, RightMiddle2, RightRing1, RightRing2, RightLittle1, RightLittle2,
    LeftLeg, LeftKnee, LeftFoot, LeftToes,
    RightLeg, RightKnee, RightFoot, RightToes,
    Cape, CapeMiddle, CapeHem,
}

/// <summary>Where the joints of one person are while standing with the arms half raised, the way the body was made.</summary>
public sealed class Skeleton
{
    public static readonly int Count = Enum.GetValues<Joint>().Length;
    private static readonly Joint[] Parents = [.. Enum.GetValues<Joint>().Select(ParentOf)];
    private readonly Vector3[] places;

    public Skeleton(IReadOnlyDictionary<Joint, Vector3> joints)
    {
        places = [.. Enum.GetValues<Joint>().Select(j => joints.TryGetValue(j, out var at) ? at : throw new InvalidDataException($"the body has no joint '{j}'"))];
    }

    public Vector3 this[Joint joint] => places[(int)joint];
    /// <summary>The hips are their own parent.</summary>
    public static Joint Parent(Joint joint) => Parents[(int)joint];

    /// <summary>The same joint on the left (1) or the right (-1).</summary>
    public static Joint Side(Joint left, int side) => side > 0 ? left : left < Joint.RightCollar ? left + (Joint.RightCollar - Joint.LeftCollar) : left + (Joint.RightLeg - Joint.LeftLeg);

    /// <summary>How the hand must be turned in the space of the body so that its fingers and its palm look in two directions.</summary>
    public Quaternion HandTowards(int side, Vector3 fingers, Vector3 palm)
    {
        var way = Way(Side(Joint.LeftHand, side), Side(Joint.LeftMiddle1, side));
        var inside = Vector3.Cross(this[Side(Joint.LeftIndex1, side)] - this[Side(Joint.LeftLittle1, side)], way) * -side;
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(Matrix4x4.Transpose(Basis(way, inside)) * Basis(fingers, palm)));

        static Matrix4x4 Basis(Vector3 a, Vector3 b)
        {
            b = Vector3.Normalize(b - a * Vector3.Dot(a, b));
            var c = Vector3.Cross(a, b);
            return new(a.X, a.Y, a.Z, 0, b.X, b.Y, b.Z, 0, c.X, c.Y, c.Z, 0, 0, 0, 0, 1);
        }
    }

    /// <summary>From a joint towards the next one.</summary>
    public Vector3 Way(Joint from, Joint to) => Vector3.Normalize(this[to] - this[from]);
    public float Length(Joint from, Joint to) => Vector3.Distance(this[from], this[to]);

    private static Joint ParentOf(Joint joint) => joint switch
    {
        Joint.Hips or Joint.Spine or Joint.LeftLeg or Joint.RightLeg => Joint.Hips,
        Joint.Chest => Joint.Spine,
        Joint.Neck or Joint.LeftCollar or Joint.RightCollar or Joint.Cape => Joint.Chest,
        Joint.Head => Joint.Neck,
        Joint.Jaw or Joint.Lids or Joint.LeftEye or Joint.RightEye => Joint.Head,
        >= Joint.LeftThumb1 and <= Joint.LeftLittle2 => (joint - Joint.LeftThumb1) % 2 == 0 ? Joint.LeftHand : joint - 1,
        >= Joint.RightThumb1 and <= Joint.RightLittle2 => (joint - Joint.RightThumb1) % 2 == 0 ? Joint.RightHand : joint - 1,
        _ => joint - 1,
    };
}

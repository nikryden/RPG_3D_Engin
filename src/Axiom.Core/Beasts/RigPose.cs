using System.Numerics;
using Axiom.Core.People;

namespace Axiom.Core.Beasts;

/// <summary>
/// How an animal is bent: for each bone a turn, a small move and a size, all seen from its parent. Turns around X nod
/// down, around Y look to the left, around Z lean to the right.
/// </summary>
public sealed class RigPose(Rig rig)
{
    private readonly Quaternion[] turns = [.. Enumerable.Repeat(Quaternion.Identity, rig.Count)];
    private readonly Vector3[] moves = new Vector3[rig.Count];
    private readonly float[] sizes = [.. Enumerable.Repeat(1f, rig.Count)];
    private readonly Matrix4x4[] places = new Matrix4x4[rig.Count];

    public Rig Rig => rig;
    /// <summary>How far the whole animal is from where it was made.</summary>
    public Vector3 Shift { get; set; }
    public Quaternion this[int bone] { get => turns[bone]; set => turns[bone] = value; }
    public Quaternion this[string bone] { get => turns[rig[bone]]; set => turns[rig[bone]] = value; }
    public void Move(int bone, Vector3 by) => moves[bone] = by;
    public void Size(string bone, float size) => sizes[rig[bone]] = size;

    /// <summary>Where a bone starts and how it is turned, in the space of the animal. Call <see cref="Place"/> first.</summary>
    public Matrix4x4 At(int bone) => places[bone];
    /// <summary>Where the end of a bone is.</summary>
    public Vector3 End(int bone) => Vector3.Transform(rig.Way(bone), places[bone]);

    /// <summary>Works out where every bone ends up.</summary>
    public void Place()
    {
        for (int i = 0; i < places.Length; i++) PlaceOne(i);
    }

    private void PlaceOne(int i)
    {
        var bone = rig[i];
        var own = Matrix4x4.CreateScale(sizes[i]) * Matrix4x4.CreateFromQuaternion(turns[i]);
        places[i] = i == bone.Parent ? own * Matrix4x4.CreateTranslation(bone.From + Shift + moves[i])
            : own * Matrix4x4.CreateTranslation(bone.From - rig[bone.Parent].From + moves[i]) * places[bone.Parent];
    }

    /// <summary>Turns a bone so that it points a certain way in the space of the animal. Its parents must be in place.</summary>
    public void Point(int bone, Vector3 way)
    {
        PlaceOne(bone);
        var parent = Quaternion.CreateFromRotationMatrix(bone == rig[bone].Parent ? Matrix4x4.Identity : Straight(places[rig[bone].Parent]));
        var seen = Vector3.Transform(Vector3.Normalize(way), Quaternion.Conjugate(parent));
        turns[bone] = Pose.Between(Vector3.Normalize(rig.Way(bone)), seen);
        PlaceOne(bone);
    }

    /// <summary>
    /// Bends two bones of a limb so that the second one ends at a place, with the joint between them towards the pole.
    /// What is too far away is reached for with a straight limb. The parents must be in place.
    /// </summary>
    public void Reach(int upper, int lower, Vector3 target, Vector3 pole)
    {
        PlaceOne(upper);
        var root = places[upper].Translation;
        float a = rig.Way(upper).Length(), b = rig.Way(lower).Length();
        var way = target - root;
        float far = Math.Clamp(way.Length(), MathF.Abs(a - b) + 0.002f, (a + b) * 0.998f);
        way = Vector3.Normalize(way);
        var side = Vector3.Normalize(pole - way * Vector3.Dot(pole, way));
        float along = (a * a - b * b + far * far) / (2 * far);
        Point(upper, way * along + side * MathF.Sqrt(MathF.Max(a * a - along * along, 0)));
        PlaceOne(lower);
        Point(lower, root + way * far - places[lower].Translation);
    }

    private static Matrix4x4 Straight(Matrix4x4 m)
    {
        float size = new Vector3(m.M11, m.M12, m.M13).Length();
        return Matrix4x4.CreateScale(1 / size) * m with { Translation = default };
    }

    /// <summary>Adds one matrix per bone that moves points from where they were made to where they are now.</summary>
    public void AddTo(List<Matrix4x4> bones)
    {
        Place();
        for (int i = 0; i < places.Length; i++) bones.Add(Matrix4x4.CreateTranslation(-rig[i].From) * places[i]);
    }
}

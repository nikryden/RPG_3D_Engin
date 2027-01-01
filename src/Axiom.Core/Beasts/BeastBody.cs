using System.Numerics;

namespace Axiom.Core.Beasts;

/// <summary>Knows the bones of a dog, a cat or a cow, and bends them to fit a stance.</summary>
public sealed class BeastBody
{
    private static readonly Vector3 Right = Vector3.UnitX;
    private readonly Rig rig;
    private readonly int hips, loin, chest, neck, head, jaw;
    private readonly int[] eyes, ears, tail, blades, upper, lower, hand, foot;

    public BeastBody(Rig rig)
    {
        this.rig = rig;
        (hips, loin, chest, neck, head, jaw) = (rig["hips"], rig["loin"], rig["chest"], rig["neck"], rig["head"], rig["jaw"]);
        eyes = [rig["eyeL"], rig["eyeR"]];
        ears = [rig["earL"], rig["earR"]];
        tail = [rig["tail1"], rig["tail2"], rig["tail3"], rig["tail4"]];
        blades = [rig["bladeL"], rig["bladeR"]];
        upper = [rig["armL"], rig["armR"], rig["thighL"], rig["thighR"]];
        lower = [rig["foreL"], rig["foreR"], rig["shinL"], rig["shinR"]];
        hand = [rig["handL"], rig["handR"], rig["heelL"], rig["heelR"]];
        foot = [rig["footL"], rig["footR"]];
        Rest = [.. hand.Take(2).Concat(foot).Select(b => rig[b].To with { Y = 0 })];
        Height = rig[hips].From.Y;
        Pose = new(rig);
        // A tail that was made hanging swings to the side around Z, one that points back around Y.
        var root = rig.Way(tail[0]);
        side = MathF.Abs(root.Y) > MathF.Abs(root.Z) ? Vector3.UnitZ : Vector3.UnitY;
    }

    private readonly Vector3 side;
    /// <summary>Cattle, sheep and pigs stand on hooves: they roll over them less than an animal with paws.</summary>
    public bool Hoofed => rig.Coat is Coat.RedCow or Coat.PiedCow or Coat.BrownCow or Coat.Sheep or Coat.Lamb || Pig;
    public bool Pig => rig.Coat is >= Coat.PinkPig and <= Coat.SaddlePiglet;

    /// <summary>Where the paws are while standing.</summary>
    public Vector3[] Rest { get; }
    /// <summary>The height of the hips while standing.</summary>
    public float Height { get; }
    public RigPose Pose { get; }
    public Rig Rig => rig;

    private static Quaternion Nod(float angle) => Quaternion.CreateFromAxisAngle(Right, angle);
    private static Quaternion Look(float left) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, left);

    public void Take(BeastStance s, float breath)
    {
        // The rump gives way to the tail by one degree. It turns around its front end, so the back does not notice.
        float sway = -0.02f * s.Wag * MathF.Sin(s.WagPhase);
        Pose.Shift = s.Hips - new Vector3(MathF.Sin(sway) * rig.Way(hips).Z, 0, 0);
        Pose[hips] = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -s.Roll) * Look(s.Curl * 0.3f + sway) * Nod(s.Pitch);
        Pose[loin] = Look(s.Curl - sway) * Nod(s.Loin);
        Pose[chest] = Look(s.Curl) * Nod(s.Chest);
        Pose.Size("chest", 1 + 0.012f * breath);
        Pose.Place();
        // Neck, head and tail count from level: what the back does is taken out again.
        Turn(neck, chest, Look(s.Curl * 2.3f + s.NeckTurn) * Nod(s.Neck));
        Turn(head, neck, Look(s.Curl * 2.3f + s.NeckTurn + s.HeadTurn) * Nod(s.Head) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, s.HeadTilt));
        foreach (int eye in eyes) Pose.Size(rig[eye].Name, MathF.Max(1 - s.Asleep, 0.01f));
        Pose[jaw] = Nod(s.Jaw * 0.45f);
        for (int i = 0; i < 2; i++) Pose[ears[i]] = Nod(-1.1f * s.Ears) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (i == 0 ? -0.5f : 0.5f) * s.Ears);
        for (int i = 0; i < tail.Length; i++)
        {
            // Each piece follows the one before a little later, so a wave runs out to the tip.
            float wag = s.Wag * (0.40f + 0.36f * i) * MathF.Sin(s.WagPhase - 0.50f * i);
            Turn(tail[i], hips, Quaternion.CreateFromAxisAngle(side, s.TailTurn * (i + 1) + s.TailSwing * (0.4f + 0.35f * i) + wag + s.Curl * -0.2f) * Nod(s.TailUp + s.TailCurl * i));
        }

        for (int i = 0; i < 4; i++)
        {
            int side = i % 2 == 0 ? 1 : -1;
            var paw = s.Paws[i];
            if (i < 2)
            {
                // The shoulder blade glides along the ribs and swings with the leg.
                float swing = Math.Clamp((paw.At.Z - Rest[i].Z) / Height, -0.6f, 0.6f);
                Pose[blades[i]] = Nod(-0.55f * swing - 0.5f * (s.Pitch + s.Loin + s.Chest));
                Pose.Move(blades[i], new(0, i == 0 ? s.LeftBlade : s.RightBlade, 0));
                Pose.Place();
                var way = Vector3.Transform(rig.Way(hand[i]), Nod(paw.Bend));
                Pose.Reach(upper[i], lower[i], paw.At - way + new Vector3(0, rig[hand[i]].To.Y, 0), new(side * s.Spread * 1.2f, 0, -1));
                Pose.Place();
                Pose.Point(hand[i], way);
            }
            else
            {
                Vector3 toes = Vector3.Transform(rig.Way(foot[i - 2]), Nod(paw.Bend)), heel = Vector3.Transform(rig.Way(hand[i]), Nod(-s.Heel + paw.Bend * 0.55f));
                var ball = paw.At + new Vector3(0, rig[foot[i - 2]].To.Y, 0) - toes;
                Pose.Reach(upper[i], lower[i], ball - heel, new(side * s.Spread * 1.2f, 0.1f, 1));
                Pose.Place();
                Pose.Point(hand[i], heel);
                Pose.Place();
                Pose.Point(foot[i - 2], toes);
            }
        }
    }

    /// <summary>Gives a bone a turn in the space of the animal.</summary>
    private void Turn(int bone, int parent, Quaternion wanted)
    {
        while (rig[bone].Parent != parent && rig[bone].Parent != bone) parent = rig[bone].Parent;
        Pose.Place();
        Pose[bone] = Quaternion.Conjugate(Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(Clean(Pose.At(parent))))) * wanted;
    }

    private static Matrix4x4 Clean(Matrix4x4 m) => Matrix4x4.CreateScale(1 / new Vector3(m.M11, m.M12, m.M13).Length()) * m with { Translation = default };
}

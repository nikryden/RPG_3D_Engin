using System.Numerics;

namespace Axiom.Core.Beasts;

/// <summary>Where a paw stands in the space of the animal, and how far it is bent back (radians). 0 is flat.</summary>
public readonly record struct Paw(Vector3 At, float Bend = 0)
{
    public static Paw Mix(Paw a, Paw b, float t) => new(Vector3.Lerp(a.At, b.At, t), a.Bend + (b.Bend - a.Bend) * t);
}

/// <summary>
/// How a dog or a cat holds itself: first where hips and paws are, and only then are the legs bent to fit. Angles are
/// in radians; nodding down is positive, and those of neck, head and tail count from level, whatever the back does.
/// </summary>
public sealed class BeastStance
{
    /// <summary>How far the hips are from where they are while standing.</summary>
    public Vector3 Hips;
    /// <summary>How the back is bent: hips from level, then loin and chest each from the part before.</summary>
    public float Pitch, Loin, Chest;
    /// <summary>Bent to the left, for each part of the back, and rolled over to the left.</summary>
    public float Curl, Roll;
    public float Neck, Head, NeckTurn, HeadTurn, HeadTilt;
    public float TailUp, TailCurl, TailTurn, TailSwing;
    /// <summary>How far the tail wags, and where in the wag it is (radians). Nothing but the tail and its root moves by it.</summary>
    public float Wag, WagPhase;
    /// <summary>1 has the eyes closed.</summary>
    public float Asleep;
    /// <summary>1 is wide open. Ears: 1 is flat against the neck.</summary>
    public float Jaw, Ears;
    /// <summary>How far each shoulder blade stands out above the back, in meters.</summary>
    public float LeftBlade, RightBlade;
    /// <summary>How far the elbows and knees point outwards, 0 to 1.</summary>
    public float Spread;
    /// <summary>How the long bones of the hind feet are turned: 0 upright, 1.5 flat on the ground.</summary>
    public float Heel;
    /// <summary>Front left, front right, hind left, hind right.</summary>
    public readonly Paw[] Paws = new Paw[4];

    /// <summary>Goes part of the way to another stance.</summary>
    public void Blend(BeastStance to, float t)
    {
        void Mix(ref float a, float b) => a += (b - a) * t;
        Hips = Vector3.Lerp(Hips, to.Hips, t);
        Mix(ref Pitch, to.Pitch); Mix(ref Loin, to.Loin); Mix(ref Chest, to.Chest); Mix(ref Curl, to.Curl); Mix(ref Roll, to.Roll);
        Mix(ref Neck, to.Neck); Mix(ref Head, to.Head); Mix(ref NeckTurn, to.NeckTurn); Mix(ref HeadTurn, to.HeadTurn); Mix(ref HeadTilt, to.HeadTilt);
        Mix(ref TailUp, to.TailUp); Mix(ref TailCurl, to.TailCurl); Mix(ref TailTurn, to.TailTurn); Mix(ref TailSwing, to.TailSwing); Mix(ref Wag, to.Wag); Mix(ref WagPhase, to.WagPhase);
        Mix(ref Asleep, to.Asleep); Mix(ref Jaw, to.Jaw); Mix(ref Ears, to.Ears); Mix(ref LeftBlade, to.LeftBlade); Mix(ref RightBlade, to.RightBlade); Mix(ref Spread, to.Spread); Mix(ref Heel, to.Heel);
        for (int i = 0; i < 4; i++) Paws[i] = Paw.Mix(Paws[i], to.Paws[i], t);
    }
}

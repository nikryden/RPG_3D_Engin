using System.Numerics;
using static Axiom.Core.World.Terrain;

namespace Axiom.Core.People;

/// <summary>
/// The work of a village: at the anvil, the mortar, the counter, the desk and the altar. Every movement begins with where
/// the tool is, and the hands follow it. Places are in the space of the body; models of the tools are in content/models/tools.
/// </summary>
public static class Crafts
{
    /// <summary>One blow of the hammer, and the moment in it when it hits.</summary>
    public const float Blow = 1.15f, Hit = 0.66f;
    /// <summary>How long iron can be worked before it is too cold, and how long it lies in the coals, in seconds.</summary>
    public const float Cold = 13 * Blow, Heating = 7;
    private const float Anvil = 0.805f, Mortar = 0.44f, Counter = 1.055f, Table = 0.765f;

    /// <summary>People who sit stay seated while they are spoken to.</summary>
    public static bool Seated(Act act) => act is Act.Sit or Act.Mend or Act.Write or Act.Drink;

    /// <summary>What is in the hands: the name of a model, and where its lower and upper end are.</summary>
    public static IEnumerable<(string Model, Acts.Shaft Place)> Tools(Skeleton s, Act act, float time)
    {
        switch (act)
        {
            case Act.Forge:
                yield return ("hammer", Hammer(time));
                yield return ("tongs", Tongs(act, time));
                yield return (Iron(act, time), Tongs(act, time));
                break;
            case Act.Heat:
                yield return ("tongs", Tongs(act, time));
                yield return (Iron(act, time), Tongs(act, time));
                break;
            case Act.Grind: yield return ("pestle", Pestle(time)); break;
            case Act.Wipe:
                var at = Cloth(time);
                yield return ("cloth", new(at, at + Vector3.UnitY, Vector3.UnitZ));
                break;
            case Act.Write: yield return ("quill", Quill(time)); break;
            case Act.Whet: yield return ("sword", Sword(time)); break;
            case Act.Kindle: yield return ("lighter", Gatherings.Pole(time)); break;
            case Act.Patrol: yield return ("spear", Gatherings.Spear); break;
            case Act.Drink: yield return ("mug", Mug(s, time)); break;
        }
    }

    /// <summary>How the iron glows: it is hot from the coals and turns dull under the hammer.</summary>
    public static string Iron(Act act, float time) =>
        (act == Act.Heat ? Heating - time : time * Heating / Cold) switch { < 2.4f => "iron-hot", < 4.9f => "iron-warm", _ => "iron-dull" };

    public static Stance At(Skeleton s, Act act, float time) => act switch
    {
        Act.Forge => Forge(s, time), Act.Heat => Heat(s, time), Act.Grind => Grind(s, time), Act.Wipe => Wipe(s, time),
        Act.Pray => Pray(s, time), Act.Write => Write(s, time),
        Act.Sell => Market.Sell(s, time), Act.Whet => Whet(s, time), _ => Drink(s, time),
    };

    private static float Wave(float time, float seconds, float shift = 0) => MathF.Sin((time / seconds + shift) * MathF.Tau);
    /// <summary>1 during a part of every round, and 0 during the rest.</summary>
    private static float During(float time, float every, float from, float to, float soft)
    {
        float t = time % every;
        return Smooth(from - soft, from, t) * (1 - Smooth(to, to + soft, t));
    }

    /// <summary>0 when the hammer lies on the iron, 1 when it is highest. It falls faster than it rises, and jumps back a little.</summary>
    private static float Lifted(float time)
    {
        float t = time % Blow;
        if (t < Hit) return Smooth(0.02f, 0.44f, t) * (1 - MathF.Pow(Smooth(0.46f, Hit, t), 1.6f));
        return 0.10f * MathF.Sin(MathF.PI * Math.Clamp((t - Hit) / 0.24f, 0, 1));
    }

    private static Acts.Shaft Hammer(float time)
    {
        float up = Lifted(time);
        var hand = Vector3.Lerp(new(-0.19f, 0.885f, 0.31f), new(-0.27f, 1.34f, 0.19f), up);
        var way = Vector3.Normalize(Vector3.Lerp(new(0.58f, -0.06f, 0.80f), new(0.18f, 0.95f, -0.10f), up));
        return new(hand, hand + way * 0.36f);
    }

    private static Acts.Shaft Tongs(Act act, float time)
    {
        if (act == Act.Heat)
        {
            // Now and then it is pushed deeper and turned.
            float push = 0.05f * During(time, 3.2f, 1.2f, 1.9f, 0.5f);
            return new(new(0.13f, 1.05f, 0.36f + push), new(0.06f, 1.00f, 0.71f + push));
        }
        // Between two blows the iron moves on a little.
        float move = 0.022f * Wave(MathF.Floor(time / Blow) + Smooth(0.10f, 0.40f, time % Blow), 5);
        return new(new(0.29f + move, Anvil + 0.065f, 0.27f), new(0.115f + move, Anvil + 0.028f, 0.54f));
    }

    private static void Hold(ref SideStance half, Acts.Shaft tool, float share, int side)
    {
        half.Hand = Vector3.Lerp(tool.Butt, tool.Head, share) + new Vector3(0.035f * side, 0.02f, -0.07f);
        half.Curl = 1.25f;
    }

    private static Stance Forge(Skeleton s, float time)
    {
        var stance = Stance.Standing(s);
        float up = Lifted(time);
        stance.Shift = new(-0.01f, -0.035f, 0.01f);
        stance.Hips = new(0.08f, 0.10f - 0.10f * up, 0);
        stance.Spine = new(0.20f - 0.13f * up, 0.10f - 0.16f * up, 0.02f);
        stance.Chest = new(0.16f - 0.10f * up, 0.10f - 0.18f * up, 0);
        stance.Look = new(-0.02f, 0.62f - 0.08f * up);
        (stance.Left.Foot.Z, stance.Right.Foot.Z) = (stance.Left.Foot.Z + 0.05f, stance.Right.Foot.Z - 0.17f);
        stance.Left.Foot.X += 0.06f;
        stance.Right.Foot.X -= 0.05f;
        Hold(ref stance.Left, Tongs(Act.Forge, time), 0.05f, 1);
        Hold(ref stance.Right, Hammer(time), 0.10f, -1);
        stance.Right.Elbow = new(-0.8f, -0.3f, -1);
        stance.HandsFixed = 1;
        return stance;
    }

    private static Stance Heat(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Stand, time);
        stance.Spine.X += 0.14f;
        stance.Look = new(0.02f, 0.52f);
        Hold(ref stance.Left, Tongs(Act.Heat, time), 0.05f, 1);
        // The other hand keeps the heat away from the face now and then.
        float shield = During(time, Heating, 2.6f, 4.4f, 0.7f);
        stance.Right.Hand = Vector3.Lerp(new(-0.27f, 1.00f, 0.10f), new(-0.13f, s[Joint.Head].Y - 0.02f, 0.36f), shield);
        stance.Right.Curl = 0.25f;
        stance.HandsFixed = 1;
        return stance;
    }

    private static Acts.Shaft Pestle(float time)
    {
        // Some rounds along the wall of the mortar, then a few blows.
        float knock = During(time, 9, 6.0f, 8.4f, 0.4f), turn = time / 0.95f * MathF.Tau;
        float high = 0.045f * knock * MathF.Abs(MathF.Sin(time / 0.95f * MathF.Tau));
        var round = new Vector3(MathF.Cos(turn), 0, MathF.Sin(turn)) * (1 - knock);
        var low = new Vector3(0, 0.90f + high, Mortar) + round * 0.032f;
        return new(low, low + new Vector3(-0.045f, 0.215f, -0.035f) - round * 0.012f);
    }

    private static Stance Grind(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Stand, time);
        var tool = Pestle(time);
        stance.Spine.X += 0.15f;
        stance.Chest.X += 0.10f + 0.02f * Wave(time, 0.95f);
        stance.Look = new(0, 0.66f);
        stance.Right.Hand = Vector3.Lerp(tool.Butt, tool.Head, 0.80f) + new Vector3(-0.045f, 0.015f, -0.065f);
        stance.Right.Curl = 1.15f;
        stance.Left.Hand = new(0.135f, 0.955f, Mortar - 0.085f);
        stance.Left.Curl = 0.60f;
        stance.Right.Elbow = new(-0.9f, -0.2f, -1);
        stance.HandsFixed = 1;
        return stance;
    }

    private static Vector3 Cloth(float time)
    {
        float rest = During(time, 11, 7.2f, 10.4f, 0.5f), turn = time / 1.25f * MathF.Tau;
        return new(-0.07f + 0.05f * Wave(time, 11) + 0.11f * MathF.Cos(turn) * (1 - rest), Counter + 0.004f, 0.47f + 0.055f * MathF.Sin(turn) * (1 - rest));
    }

    /// <summary>Wipes the counter, then leans on it for a moment and looks who is there.</summary>
    private static Stance Wipe(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Stand, time);
        float rest = During(time, 11, 7.2f, 10.4f, 0.5f);
        stance.Spine.X += 0.17f - 0.05f * rest;
        stance.Chest.X += 0.08f - 0.04f * rest;
        stance.Look = new(0.35f * rest * Wave(time, 4.4f), 0.46f * (1 - rest) + 0.02f);
        stance.Right.Hand = Cloth(time) + new Vector3(-0.015f, 0.042f, -0.085f);
        stance.Left.Hand = new(0.27f, Counter + 0.042f, 0.36f);
        stance.Left.Flat = stance.Right.Flat = 0.95f;
        stance.Left.Curl = 0.16f;
        stance.Right.Curl = 0.28f;
        (stance.Left.Elbow, stance.Right.Elbow) = (new(0.9f, -0.2f, -1), new(-0.9f, -0.2f, -1));
        stance.HandsFixed = 1;
        return stance;
    }

    /// <summary>Kneels on a cushion, 0.18 m high, with folded hands and a bowed head.</summary>
    private static Stance Pray(Skeleton s, float time)
    {
        var stance = Stance.Standing(s);
        float thigh = s.Length(Joint.LeftLeg, Joint.LeftKnee), shin = s.Length(Joint.LeftKnee, Joint.LeftFoot), breath = Wave(time, 5.2f);
        stance.Shift = new(0, 0.225f + thigh * 0.975f - s[Joint.LeftLeg].Y, 0);
        stance.Hips = new(0.03f, 0, 0);
        stance.Spine = new(0.08f - 0.006f * breath, 0, 0);
        stance.Chest = new(0.10f - 0.010f * breath, 0, 0);
        stance.Look = new(0, 0.50f + 0.03f * Wave(time, 17));
        foreach (int side in (ReadOnlySpan<int>)[1, -1])
        {
            ref var half = ref side > 0 ? ref stance.Left : ref stance.Right;
            half.Foot = new(0.11f * side, 0.135f, s[Joint.LeftLeg].Z + thigh * 0.20f - shin * 0.985f);
            (half.FootPitch, half.Toes) = (1.30f, -1.0f);
            half.Knee = new(0.12f * side, -0.6f, 1);
            half.Hand = Acts.Before(s, side, 0.042f, -0.17f, 0.25f);
            half.Elbow = new(0.7f * side, -0.7f, -0.5f);
            half.Curl = 0.55f;
        }
        return stance;
    }

    private static Acts.Shaft Quill(float time)
    {
        // A line takes six seconds. After it the hand goes back, and after four lines somebody thinks.
        float line = time % 6, along = Smooth(0, 5, line) * (line < 5 ? line / 5 : 1) * (1 - Smooth(5.2f, 5.9f, line)), think = During(time, 24, 19.5f, 23, 0.6f);
        float lifted = 0.03f * Smooth(5.0f, 5.3f, line) * (1 - Smooth(5.7f, 6, line)) + 0.10f * think;
        float small = line < 5 && think < 0.5f ? 1 : 0;
        var tip = new Vector3(0.03f - 0.15f * along, 0.915f + lifted + 0.004f * small * Wave(time, 0.31f), 0.52f - 0.05f * think + 0.006f * small * Wave(time, 0.23f));
        return new(tip, tip + new Vector3(-0.09f, 0.19f, -0.10f));
    }

    private static Stance Write(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Sit, time);
        var quill = Quill(time);
        float think = During(time, 24, 19.5f, 23, 0.6f);
        stance.Spine.X = 0.20f - 0.10f * think;
        stance.Chest.X = 0.16f - 0.10f * think;
        stance.Look = new(0.25f * think, 0.62f - 0.66f * think);
        stance.Right.Hand = quill.Butt + new Vector3(-0.065f, 0.070f, -0.095f);
        stance.Right.Curl = 0.95f;
        stance.Left.Hand = new(0.17f, 0.935f, 0.42f);
        (stance.Left.Flat, stance.Left.Raised, stance.Left.Curl) = (0.9f, 0.25f, 0.18f);
        (stance.Left.Elbow, stance.Right.Elbow) = (new(0.9f, -0.3f, -0.8f), new(-0.9f, -0.3f, -0.8f));
        return stance;
    }

    /// <summary>Seconds for one pull of a blade over the stone, and when it begins to touch.</summary>
    public const float Pull = 2.6f, Touch = 0.35f;

    private static Acts.Shaft Sword(float time)
    {
        // It lies across the wheel, and is drawn from the hilt to the point. Then it is lifted and goes back.
        float t = time % Pull, along = Smooth(Touch, 1.75f, t) - Smooth(1.95f, Pull, t), lifted = MathF.Sin(MathF.PI * Math.Clamp((t - 1.75f) / (Pull - 1.75f), 0, 1));
        var hilt = new Vector3(-0.27f - 0.24f * along, 1.005f + 0.05f * lifted, 0.36f - 0.02f * lifted);
        // Now and then it is held up to the light.
        float look = During(time, Pull * 6, Pull * 5 + 0.3f, Pull * 6 - 0.9f, 0.5f);
        hilt = Vector3.Lerp(hilt, new(-0.20f, 1.14f, 0.33f), look);
        var way = Vector3.Normalize(Vector3.Lerp(new(1, 0.02f, 0.02f), new(0.55f, 0.60f, 0.45f), look));
        return new(hilt, hilt + way * 0.88f, Vector3.Normalize(new(0, -0.6f, 1)));
    }

    /// <summary>Stands at a grindstone and sharpens a sword, one hand at the hilt and one flat on the blade.</summary>
    private static Stance Whet(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Stand, time);
        var sword = Sword(time);
        float look = During(time, Pull * 6, Pull * 5 + 0.3f, Pull * 6 - 0.9f, 0.5f);
        stance.Spine.X += 0.16f - 0.12f * look;
        stance.Chest.X += 0.12f - 0.10f * look;
        stance.Look = new(0.10f * look, 0.62f - 0.50f * look);
        stance.Right.Hand = Vector3.Lerp(sword.Butt, sword.Head, 0.06f) + new Vector3(-0.045f, 0.015f, -0.075f);
        stance.Right.Curl = 1.25f;
        stance.Left.Hand = Vector3.Lerp(Vector3.Lerp(sword.Butt, sword.Head, 0.66f) + new Vector3(0.03f, 0.045f, -0.085f), new(0.26f, 0.93f, 0.20f), look);
        (stance.Left.Flat, stance.Left.Curl) = (0.8f * (1 - look), 0.35f);
        (stance.Left.Elbow, stance.Right.Elbow) = (new(0.9f, -0.3f, -1), new(-0.9f, -0.3f, -1));
        stance.HandsFixed = 1;
        return stance;
    }

    private static float Sips(float time) => During(time, 13, 5.2f, 7.4f, 1.0f);

    private static Acts.Shaft Mug(Skeleton s, float time)
    {
        float sip = Sips(time), high = Acts.SeatHeight + 0.115f - s[Joint.Hips].Y;
        // At the mouth it is tipped, and the rim touches the lower lip.
        var up = Vector3.Normalize(new(0, 1, -0.75f * sip * sip));
        var rim = new Vector3(0, s[Joint.Lids].Y + high - 0.082f, s[Joint.Lids].Z + 0.085f);
        var at = Vector3.Lerp(new(-0.17f, Table + 0.002f, 0.47f), rim - up * 0.14f, sip) + new Vector3(0, 0.03f * MathF.Sin(MathF.PI * sip), 0);
        return new(at, at + up * 0.14f, new(0, 0.5f, 1));
    }

    private static Stance Drink(Skeleton s, float time)
    {
        var stance = Acts.At(s, Act.Sit, time);
        var mug = Mug(s, time);
        float sip = Sips(time);
        stance.Look.Y = 0.08f - 0.20f * sip;
        stance.Right.Hand = Vector3.Lerp(mug.Butt, mug.Head, 0.55f) + new Vector3(-0.085f, -0.015f, -0.060f + 0.020f * sip);
        stance.Right.Curl = 1.0f;
        stance.Right.Elbow = Vector3.Lerp(new(-0.9f, -0.5f, -0.6f), new(-0.8f, -1, -0.1f), sip);
        stance.Left.Hand = new(0.19f, Table + 0.045f, 0.40f);
        (stance.Left.Flat, stance.Left.Curl, stance.Left.Elbow) = (0.9f, 0.3f, new(0.9f, -0.3f, -0.8f));
        return stance;
    }
}

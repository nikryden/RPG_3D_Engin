using System.Numerics;

namespace Axiom.Core.Beasts;

/// <summary>What an animal does.</summary>
public enum BeastAct { Stand, Sit, Lie, Curl, Sniff, Groom, Crouch, Leap, Land, Graze, Flop }

/// <summary>The stance of each act. All lengths follow the height of the hips, so they fit animals of any size.</summary>
public static class BeastActs
{
    /// <summary>Time is in seconds since the act began.</summary>
    public static BeastStance At(BeastBody body, BeastAct act, float time, bool cat)
    {
        if (body.Hoofed) return CattleActs.At(body, act, time);
        var s = Standing(body, time, cat);
        float h = body.Height;
        void Front(float x, float y, float z, float bend = 0) { for (int i = 0; i < 2; i++) s.Paws[i] = new(new(body.Rest[i].X + (i == 0 ? x : -x) * h, y * h, body.Rest[i].Z + z * h), bend); }
        void Hind(float x, float y, float z, float bend = 0) { for (int i = 2; i < 4; i++) s.Paws[i] = new(new(body.Rest[i].X + (i == 2 ? x : -x) * h, y * h, body.Rest[i].Z + z * h), bend); }
        switch (act)
        {
            case BeastAct.Sit or BeastAct.Groom:
                // The rump is on the ground, and the front legs are upright below the shoulders.
                s.Hips = new Vector3(0, -0.62f, cat ? 0.10f : 0.08f) * h;
                (s.Pitch, s.Loin, s.Chest) = (-1.02f, 0.10f, 0.28f);
                (s.Neck, s.Head) = (cat ? -0.25f : -0.20f, 0.05f);
                Front(-0.03f, 0, cat ? -0.24f : -0.16f);
                Hind(0.09f, 0, cat ? 0.42f : 0.40f);
                (s.Heel, s.Spread) = (1.42f, 0.35f);
                (s.TailUp, s.TailCurl, s.TailTurn) = cat ? (-0.12f, 0.03f, 0.62f) : (-0.05f, 0.05f, 0.15f);
                if (act == BeastAct.Groom) Lick(s, body, time);
                break;
            case BeastAct.Lie:
                s.Hips = new Vector3(0, -0.70f, 0) * h;
                (s.Pitch, s.Loin, s.Chest) = (-0.06f, 0.02f, 0.06f);
                (s.Neck, s.Head) = (cat ? -0.1f : 0.05f, 0.02f);
                Front(0.02f, 0, 0.42f);
                Hind(0.20f, 0, 0.14f);
                (s.Heel, s.Spread) = (1.52f, 2.2f);
                (s.TailUp, s.TailCurl, s.TailTurn) = (-0.42f, 0.12f, cat ? 0.35f : 0.18f);
                break;
            case BeastAct.Curl:
                // A ring, nose to tail, breathing slowly.
                s.Hips = new Vector3(-0.10f, -0.71f, 0.10f) * h;
                (s.Roll, s.Curl) = (0.35f, 0.80f);
                (s.Pitch, s.Loin, s.Chest) = (0, 0, 0.05f);
                (s.Neck, s.Head, s.NeckTurn, s.HeadTurn) = (1.02f, 0.10f, 0.42f, 0.50f);
                s.Paws[0] = new(new Vector3(0.62f, 0, -0.52f) * h, 0.3f);
                s.Paws[1] = new(new Vector3(0.46f, 0, -0.42f) * h, 0.3f);
                s.Paws[2] = new(new Vector3(0.40f, 0, -0.30f) * h);
                s.Paws[3] = new(new Vector3(0.24f, 0, -0.16f) * h);
                (s.Heel, s.Spread) = (1.45f, 0.5f);
                (s.TailUp, s.TailCurl, s.TailTurn, s.Ears) = (-0.42f, 0.14f, -0.62f, 0.25f);
                s.Asleep = 1;
                break;
            case BeastAct.Sniff:
                Smell(s, time, h);
                break;
            case BeastAct.Crouch:
                s.Hips = new Vector3(0, -0.30f, -0.06f) * h;
                (s.Pitch, s.Loin, s.Chest) = (-0.20f, 0.14f, 0.02f);
                (s.Neck, s.Head) = (-0.30f, -0.05f);
                Front(0, 0, -0.10f);
                Hind(0.02f, 0, 0.12f);
                (s.Heel, s.TailUp) = (0.75f, cat ? 0.1f : 0.4f);
                break;
            case BeastAct.Leap:
                // Stretched out: the hind legs have just pushed, the front ones reach for the landing.
                (s.Pitch, s.Loin, s.Chest) = (-0.42f, -0.06f, 0.04f);
                (s.Neck, s.Head) = (0.18f, -0.05f);
                Front(-0.02f, 0.62f, 0.42f, 0.5f);
                Hind(-0.02f, 0.16f, -0.52f, 1.2f);
                (s.Heel, s.TailUp) = (-0.35f, 0.35f);
                break;
            case BeastAct.Land:
                s.Hips = new Vector3(0, -0.02f, 0.02f) * h;
                (s.Pitch, s.Loin, s.Chest) = (0.42f, 0.02f, -0.06f);
                (s.Neck, s.Head) = (0.05f, -0.1f);
                Front(0, 0, 0.10f);
                Hind(0, 0.42f, 0.10f, 0.6f);
                (s.Heel, s.TailUp) = (0.6f, 0.75f);
                break;
        }
        return s;
    }

    private static BeastStance Standing(BeastBody body, float time, bool cat)
    {
        var s = new BeastStance();
        for (int i = 0; i < 4; i++) s.Paws[i] = new(body.Rest[i]);
        // It never stands quite still: the weight moves from side to side.
        s.Hips = new Vector3(0.012f * MathF.Sin(time * 0.7f), -0.03f, 0) * body.Height;
        s.Roll = 0.012f * MathF.Sin(time * 0.7f);
        (s.Heel, s.TailUp, s.TailCurl) = cat ? (0.12f, 0.15f, 0.16f) : (0.10f, 0.35f, 0.42f);
        s.TailSwing = cat ? 0.16f * MathF.Sin(time * 0.8f) : 0;
        return s;
    }

    /// <summary>The nose goes along the ground from side to side, with short breaths.</summary>
    public static void Smell(BeastStance s, float time, float height)
    {
        s.Hips.Y -= 0.03f * height;
        s.Pitch += 0.20f;
        s.Loin += 0.10f;
        s.Chest += 0.12f;
        s.Neck = 1.32f + 0.05f * MathF.Sin(time * 2.3f);
        s.Head = 0.42f + 0.04f * MathF.Sin(time * 13);
        s.NeckTurn += 0.28f * MathF.Sin(time * 1.1f) + 0.12f * MathF.Sin(time * 2.9f + 1);
    }

    /// <summary>A cat licks its paw a few times, and then rubs it over its ear.</summary>
    private static void Lick(BeastStance s, BeastBody body, float time)
    {
        const float round = 4.6f, licking = 2.9f;
        float h = body.Height, t = time % round, wipe = BeastGait.Smooth(licking, licking + 0.4f, t) * (1 - BeastGait.Smooth(round - 0.35f, round, t));
        float lick = MathF.Sin(time * MathF.Tau * 2.4f), rub = MathF.Sin((t - licking) * MathF.Tau * 1.15f);
        var mouth = new Vector3(0.10f, 1.02f + 0.02f * lick, 0.66f) * h;
        var ear = new Vector3(0.21f, 1.20f + 0.10f * rub, 0.56f + 0.05f * rub) * h;
        s.Paws[0] = new(Vector3.Lerp(mouth, ear, wipe), float.Lerp(2.0f, 2.6f, wipe));
        s.Spread = 0.35f;
        s.Neck = 0.12f;
        s.Head = float.Lerp(0.62f + 0.10f * lick, 0.72f + 0.14f * rub, wipe);
        s.HeadTurn = float.Lerp(0.12f, -0.10f, wipe);
        s.HeadTilt = float.Lerp(0.10f, 0.34f, wipe);
        s.Jaw = MathF.Max(lick, 0) * 0.35f * (1 - wipe);
        s.Ears = 0.35f * wipe;
        s.Asleep = 0.75f;
    }
}

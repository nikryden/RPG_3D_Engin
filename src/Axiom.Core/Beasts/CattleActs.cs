using System.Numerics;

namespace Axiom.Core.Beasts;

/// <summary>How cattle, sheep and pigs stand, graze, root and lie. Neck, head and tail count from how they were made: the tail hangs.</summary>
public static class CattleActs
{
    public static BeastStance At(BeastBody body, BeastAct act, float time)
    {
        var s = new BeastStance();
        float h = body.Height;
        for (int i = 0; i < 4; i++) s.Paws[i] = new(body.Rest[i]);
        s.Hips = new Vector3(0.010f * MathF.Sin(time * 0.4f), -0.015f, 0) * h;
        s.Roll = 0.008f * MathF.Sin(time * 0.4f);
        s.Neck = 0.10f + 0.03f * MathF.Sin(time * 0.5f);
        s.Head = 0.05f;
        switch (act)
        {
            case BeastAct.Graze:
                if (body.Pig) Root(s, time, h); else Graze(s, time, h);
                break;
            case BeastAct.Flop:
                // Flat on the side, as pigs sleep and give milk. It stands, and BeastMover.Flopped lays the whole animal down.
                (s.Neck, s.Head) = (0.05f, 0);
                for (int i = 0; i < 4; i++) s.Paws[i] = new(body.Rest[i] + new Vector3(0, 0.05f * (i % 2), i < 2 ? 0.10f : -0.10f) * h, 0.2f);
                s.Asleep = BeastGait.Smooth(1, 3, time);
                break;
            case BeastAct.Lie:
                // On the brisket: the front legs folded below the chest, the hind legs out to one side.
                s.Hips = new Vector3(0, -0.49f, 0) * h;
                (s.Pitch, s.Loin, s.Chest, s.Roll) = (0, 0, 0.02f, 0.07f);
                (s.Neck, s.Head) = (-0.02f + 0.03f * MathF.Sin(time * 0.5f), 0.10f);
                for (int i = 0; i < 2; i++) s.Paws[i] = new(new(body.Rest[i].X * 1.15f, 0.045f * h, body.Rest[i].Z - 0.02f * h), 1.72f);
                s.Paws[2] = new(new(body.Rest[2].X + 0.24f * h, 0, body.Rest[2].Z + 0.30f * h));
                s.Paws[3] = new(new(body.Rest[3].X - 0.04f * h, 0, body.Rest[3].Z + 0.34f * h));
                (s.Heel, s.Spread) = (1.50f, 0.9f);
                (s.TailUp, s.TailCurl, s.TailSwing) = (0.35f, 0.22f, 0.25f);
                Chew(s, time, 1);
                break;
            case BeastAct.Stand:
                Chew(s, time, MathF.Sin(time * 0.11f) > -0.2f ? 1 : 0);
                break;
        }
        return s;
    }

    /// <summary>The muzzle goes from tuft to tuft; each bite is torn off with a jerk.</summary>
    public static void Graze(BeastStance s, float time, float height)
    {
        float bite = BeastGait.Fraction(time * 0.85f), jerk = BeastGait.Smooth(0.55f, 0.68f, bite) * (1 - BeastGait.Smooth(0.68f, 0.95f, bite));
        s.Hips.Y -= 0.01f * height;
        (s.Pitch, s.Loin, s.Chest) = (0.03f, 0.03f, 0.05f);
        s.Neck = 1.37f - 0.03f * jerk;
        s.Head = 0.46f + 0.20f * jerk;
        s.NeckTurn = 0.20f * MathF.Sin(time * 0.33f) + 0.05f * MathF.Sin(time * 1.3f);
        s.HeadTurn = 0.06f * jerk;
        s.Jaw = 0.35f * BeastGait.Smooth(0.05f, 0.3f, bite) * (1 - BeastGait.Smooth(0.35f, 0.5f, bite));
        s.Ears = 0.1f;
    }

    /// <summary>The snout ploughs through the ground: forward and up, again and again.</summary>
    private static void Root(BeastStance s, float time, float height)
    {
        float push = MathF.Sin(time * 3.1f), dig = 0.5f + 0.5f * push;
        s.Hips.Y -= 0.02f * height;
        (s.Pitch, s.Loin, s.Chest) = (0.05f, 0.04f, 0.05f);
        s.Neck = 1.30f - 0.10f * dig;
        s.Head = 0.42f - 0.16f * dig;
        s.NeckTurn = 0.22f * MathF.Sin(time * 0.5f);
        s.HeadTilt = 0.08f * MathF.Sin(time * 1.3f);
        s.Jaw = 0.25f * MathF.Max(MathF.Sin(time * 7), 0) * (1 - dig);
    }

    /// <summary>The jaw goes round, once a second, with a pause when she swallows.</summary>
    private static void Chew(BeastStance s, float time, float share)
    {
        float still = BeastGait.Smooth(0.90f, 0.93f, BeastGait.Fraction(time / 38)), turn = time * MathF.Tau * 1.05f;
        s.Jaw += 0.17f * share * (1 - still) * (0.5f + 0.5f * MathF.Sin(turn));
        s.HeadTilt += 0.022f * share * (1 - still) * MathF.Cos(turn);
    }

    /// <summary>The tail hangs, and now and then it swings at the flies.</summary>
    public static void Tail(BeastStance s, float time, float own, bool flies)
    {
        float when = BeastGait.Fraction(time * 0.13f + own * 3), swat = flies ? BeastGait.Smooth(0, 0.05f, when) * (1 - BeastGait.Smooth(0.28f, 0.42f, when)) : 0;
        s.TailSwing += 0.04f * MathF.Sin(time * 0.9f + own * 5) + 0.62f * swat * MathF.Sin(time * 4.6f);
        s.TailUp += 0.35f * swat;
    }
}

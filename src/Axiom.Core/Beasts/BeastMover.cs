using System.Numerics;

namespace Axiom.Core.Beasts;

/// <summary>
/// What a dog or a cat does at a moment. Stride counts whole strides. Wag is how much the tail wags, 0 to 1; Prowl makes
/// a cat slink. Air is null on the ground, else how far a leap is from 0 to 1. Ground gives the height below a place.
/// </summary>
public readonly record struct BeastMotion(Vector3 Position, float Facing)
{
    public float Stride { get; init; }
    public float Speed { get; init; }
    public BeastAct Act { get; init; }
    public float ActTime { get; init; }
    public float Wag { get; init; }
    public float Prowl { get; init; }
    public bool Sniffing { get; init; }
    public bool Panting { get; init; }
    /// <summary>Flies bother it, so that a cow swings its tail.</summary>
    public bool Flies { get; init; }
    public float? Air { get; init; }
    public Vector3? LookAt { get; init; }
    public Func<float, float, float>? Ground { get; init; }
}

/// <summary>Brings a dog or a cat from one act into the next, frame by frame.</summary>
public sealed class BeastMover(BeastBody body, bool cat, float own)
{
    private BeastStance? held;
    private float turn, nod, wag, prowl, time = own * 7;
    private float? front, hind;

    public BeastBody Body => body;
    /// <summary>How far it lies flat on its side, 0 to 1.</summary>
    public float Flopped { get; private set; }

    /// <summary>Turns a standing animal over onto its side.</summary>
    public Matrix4x4 Lay()
    {
        float angle = Flopped * 1.5f, h = body.Height;
        return Matrix4x4.CreateRotationZ(-angle) * Matrix4x4.CreateTranslation(-0.75f * h * MathF.Sin(angle), 0.34f * h * MathF.Sin(angle), 0);
    }

    public RigPose Update(in BeastMotion m, float seconds)
    {
        time += seconds;
        var wanted = m.Air is { } air ? InAir(air) : BeastActs.At(body, m.Speed > 0.05f && m.Act != BeastAct.Graze ? BeastAct.Stand : m.Act, m.ActTime, cat);
        // Leaps are quick, lying down takes its time, and cattle are never in a hurry.
        float haste = body.Hoofed ? 1.6f : m.Air is not null || m.Act is BeastAct.Leap or BeastAct.Crouch ? 16 : m.Act is BeastAct.Lie or BeastAct.Curl ? 3 : 5;
        if (held is null) held = wanted;
        else held.Blend(wanted, m.Speed > 1 ? 1 - MathF.Exp(-seconds * 12) : 1 - MathF.Exp(-seconds * haste));
        var s = new BeastStance();
        s.Blend(held, 1);

        prowl += (m.Prowl - prowl) * (1 - MathF.Exp(-seconds * 3));
        wag += (m.Wag - wag) * (1 - MathF.Exp(-seconds * 4));
        if (cat && m.Air is null && m.Speed > 0.05f) Slink(s, prowl);
        BeastGait.Walk(s, body, m.Stride, m.Speed, cat ? prowl : 0);
        if (m.Sniffing && m.Speed > 0.05f) BeastActs.Smell(s, time, body.Height);
        if (body.Hoofed && m.Act == BeastAct.Graze) s.Ears += 0.5f * MathF.Pow(MathF.Max(MathF.Sin(time * 1.3f + own * 9), 0), 40);
        else if (m.Act is not (BeastAct.Curl or BeastAct.Flop)) Look(s, m, seconds);
        Tail(s, m);
        if (m.Panting) (s.Jaw, s.Neck) = (0.62f + 0.12f * MathF.Sin(time * 26), s.Neck + 0.008f * MathF.Sin(time * 26));
        if (m.Air is null && m.Ground is not null) Settle(s, m, seconds);
        else (front, hind) = (null, null);

        Flopped += ((m.Act == BeastAct.Flop && m.Speed < 0.05f ? 1 : 0) - Flopped) * (1 - MathF.Exp(-seconds * 1.8f));
        float breath = MathF.Sin(time * (m.Panting ? 26 : m.Act == BeastAct.Curl || body.Hoofed ? 2.2f : 3.4f));
        body.Take(s, breath);
        return body.Pose;
    }

    /// <summary>A leap: off the hind legs, stretched out, then down on the front paws.</summary>
    private BeastStance InAir(float air)
    {
        var s = BeastActs.At(body, BeastAct.Leap, 0, cat);
        s.Blend(BeastActs.At(body, BeastAct.Land, 0, cat), BeastGait.Smooth(0.45f, 0.95f, air));
        return s;
    }

    /// <summary>Low, long and careful, with the tail behind.</summary>
    private void Slink(BeastStance s, float share)
    {
        s.Hips.Y -= 0.20f * share * body.Height;
        s.Loin += 0.05f * share;
        s.Neck += 0.62f * share;
        s.Head -= 0.05f * share;
        s.Heel += 0.32f * share;
        s.TailUp = float.Lerp(0.55f, 0.02f, share);
        s.TailCurl = float.Lerp(0.22f, 0.05f, share);
        s.Ears += 0.1f * share;
    }

    /// <summary>The head follows what is interesting, the neck a little.</summary>
    private void Look(BeastStance s, in BeastMotion m, float seconds)
    {
        float left = 0, down = 0;
        if (m.LookAt is { } at)
        {
            var way = Vector3.Transform(at - m.Position - new Vector3(0, body.Height * 1.25f, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -m.Facing));
            left = Math.Clamp(MathF.Atan2(way.X, way.Z), -1.5f, 1.5f);
            down = Math.Clamp(-MathF.Atan2(way.Y, MathF.Max(new Vector2(way.X, way.Z).Length(), 0.2f)), -0.75f, 0.6f);
        }
        turn += (left - turn) * (1 - MathF.Exp(-seconds * 5));
        nod += (down - nod) * (1 - MathF.Exp(-seconds * 5));
        s.NeckTurn += turn * 0.45f;
        s.HeadTurn += turn * 0.55f;
        s.Neck += nod * 0.35f;
        s.Head += nod * 0.65f;
        // A look around now and then.
        s.HeadTurn += 0.22f * MathF.Sin(time * 0.37f + own * 20) * MathF.Max(MathF.Sin(time * 0.91f), 0) * (m.LookAt is null && m.Act != BeastAct.Groom ? 1 : 0);
        s.Ears += 0.5f * MathF.Pow(MathF.Max(MathF.Sin(time * 1.3f + own * 9), 0), 40);
    }

    private void Tail(BeastStance s, in BeastMotion m)
    {
        if (body.Pig)
        {
            s.TailSwing += 0.25f * MathF.Sin(time * 5.1f + own * 9) * MathF.Max(MathF.Sin(time * 0.7f + own * 5), 0);
            return;
        }
        if (body.Hoofed)
        {
            CattleActs.Tail(s, time, own, m.Flies);
            return;
        }
        if (cat)
        {
            // Only the tip moves, slowly. Somebody it likes is greeted with the tail straight up.
            if (m.Act is BeastAct.Stand or BeastAct.Sniff) (s.TailUp, s.TailCurl) = (float.Lerp(s.TailUp, 1.35f, wag), float.Lerp(s.TailCurl, -0.12f, wag));
            s.TailSwing += 0.10f * MathF.Sin(time * 1.7f);
            return;
        }
        // Only the tail wags: back, head and legs stay as they are.
        (s.Wag, s.WagPhase) = (0.90f * wag, time * MathF.Tau * 3.1f);
        s.TailUp += 0.25f * wag * (m.Act is BeastAct.Stand or BeastAct.Sniff ? 1 : 0.2f);
    }

    /// <summary>Paws stand on the ground as it is, and the back follows the slope.</summary>
    private void Settle(BeastStance s, in BeastMotion m, float seconds)
    {
        var (sin, cos) = MathF.SinCos(m.Facing);
        Span<float> heights = stackalloc float[4];
        for (int i = 0; i < 4; i++)
        {
            var p = s.Paws[i].At;
            heights[i] = Math.Clamp(m.Ground!(m.Position.X + p.X * cos + p.Z * sin, m.Position.Z - p.X * sin + p.Z * cos) - m.Position.Y, -0.5f * body.Height, 0.5f * body.Height);
            s.Paws[i] = s.Paws[i] with { At = p + new Vector3(0, heights[i], 0) };
        }
        float ease = 1 - MathF.Exp(-seconds * 14), before = (heights[0] + heights[1]) / 2, after = (heights[2] + heights[3]) / 2;
        front = front is { } f ? f + (before - f) * ease : before;
        hind = hind is { } g ? g + (after - g) * ease : after;
        float slope = MathF.Atan2(front.Value - hind.Value, body.Rest[0].Z - body.Rest[2].Z);
        s.Hips.Y += hind.Value;
        s.Pitch -= slope;
    }
}

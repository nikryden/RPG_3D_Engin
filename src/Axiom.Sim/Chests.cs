using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>Chests are opened and shut by whoever stands in front of them. A chest is a fixed thing whose model has a lid.</summary>
public sealed class Chests
{
    /// <summary>An open lid leans back a little. The gesture of the hands takes so many seconds.</summary>
    private const float Most = 1.75f, Reach = 1.35f, Gesture = 1.15f;

    private sealed class Chest(int id, Lid lid, Matrix4x4 place)
    {
        public readonly int Id = id;
        public readonly Lid Lid = lid;
        public readonly Vector3 Middle = Vector3.Transform(lid.Hinge with { Z = 0 }, place), Front = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, place));
        public float Angle, Speed;
        public bool Open;
        public float Wait;
    }

    private readonly Dictionary<int, Chest> all = [];
    private readonly List<SoundEvent> sounds = [];
    private Chest? inReach;

    internal IReadOnlyList<SoundEvent> Sounds => sounds;
    /// <summary>The chest that "use" would open or shut, and whether it is open.</summary>
    public (int Id, bool Open)? InReach => inReach is { } chest ? (chest.Id, chest.Open) : null;
    /// <summary>Seconds since the player began to lift or lower a lid, or null when that is over.</summary>
    public float? Since { get; private set; }

    /// <summary>How far a lid is open, in radians.</summary>
    public float Angle(int id) => all.TryGetValue(id, out var chest) ? chest.Angle : 0;

    internal void Restart(WorldMap map, IReadOnlyDictionary<string, BakedModel> models)
    {
        all.Clear();
        sounds.Clear();
        (inReach, Since) = (null, null);
        foreach (var (id, thing) in map.Things)
            if (!thing.Loose && models.TryGetValue(thing.Model, out var model) && model.Lid is { } lid) all[id] = new(id, lid, map.PlaceOf(thing));
    }

    /// <summary>Finds the chest in front of somebody who looks a certain way.</summary>
    internal void Look(Vector3 feet, Vector3 ahead)
    {
        inReach = null;
        float best = float.MaxValue;
        foreach (var chest in all.Values)
        {
            var to = chest.Middle - feet;
            var flat = to with { Y = 0 };
            float far = flat.Length();
            // Not from behind, where the hinges are, and not through a floor.
            if (far > Reach || MathF.Abs(to.Y - 0.45f) > 0.6f || Vector3.Dot(flat, chest.Front) > -0.15f || Vector3.Dot(flat, ahead) < 0.2f * far) continue;
            if (far < best) (inReach, best) = (chest, far);
        }
    }

    internal void Forget() => inReach = null;

    /// <summary>Opens or shuts the chest in reach. Returns where it is, or null when there is none.</summary>
    internal Vector3? Use()
    {
        if (inReach is not { } chest) return null;
        chest.Open = !chest.Open;
        (Since, chest.Wait) = (0, 0.27f);
        if (chest.Open) sounds.Add(new(SoundKind.Knock, chest.Middle, 0.12f, 3)); // the latch
        sounds.Add(new(SoundKind.Creak, chest.Middle, chest.Open ? 0.5f : 0.35f));
        return chest.Middle;
    }

    internal void Clear() => sounds.Clear();

    /// <summary>Moves all lids by one step.</summary>
    internal void Advance(bool still)
    {
        if (Since is { } since) Since = still && since + Physics.Step < Gesture ? since + Physics.Step : null;
        foreach (var chest in all.Values)
        {
            // Hands first have to get there.
            if ((chest.Wait -= Physics.Step) > 0) continue;
            if (chest.Open ? chest.Angle >= Most && chest.Speed == 0 : chest.Angle == 0) continue;
            // It is lifted evenly and slows down before it leans back. Shut, it is let go for the last bit.
            float goal = chest.Open ? Most : -0.25f;
            float wanted = Math.Clamp((goal - chest.Angle) * 5.5f, -2.4f, 2.4f);
            chest.Speed += (wanted - chest.Speed) * MathF.Min(Physics.Step * 9, 1);
            chest.Angle += chest.Speed * Physics.Step;
            if (chest.Open && Most - chest.Angle < 0.004f) (chest.Angle, chest.Speed) = (Most, 0);
            if (chest.Open || chest.Angle > 0) continue;
            sounds.Add(new(SoundKind.Knock, chest.Middle, 0.45f, 16));
            (chest.Angle, chest.Speed) = (0, 0);
        }
    }
}

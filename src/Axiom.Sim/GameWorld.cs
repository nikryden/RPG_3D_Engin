using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Mesh = Axiom.Core.Meshing.Mesh;

namespace Axiom.Sim;

/// <summary>What the player wants during one step.</summary>
public readonly record struct Wishes(Vector3 Move, bool Jump = false, bool Use = false, bool Throw = false, Vector3 Aim = default);

public enum SoundKind { Step, Land, Knock, Throw, PickUp }

/// <summary>Something that can be heard. Strength runs from 0 to 1.</summary>
public readonly record struct SoundEvent(SoundKind Kind, Vector3 Position, float Strength, float Mass = 0);

/// <summary>The living state of the game: ground, things and people. Runs without graphics or sound.</summary>
public sealed class GameWorld : IDisposable
{
    private const float Reach = 1.9f, MaxCarryMass = 45, ThrowImpulse = 95;

    private readonly Dictionary<(int, int), Task<GroundShape>> ground = [];
    private readonly HashSet<(int, int)> added = [];
    private readonly IReadOnlyDictionary<SceneryKind, BakedModel> scenery;
    private readonly List<SoundEvent> sounds = [];
    private LooseBody? thrown;
    private int thrownSteps;

    public Physics Physics { get; } = new();
    public Terrain Terrain { get; }
    public Walker Player { get; }
    public LooseBody? Carrying { get; private set; }
    /// <summary>Hours, 0 to 24.</summary>
    public float Hour { get; set; } = 17.2f;
    public float HoursPerSecond { get; set; } = 1 / 60f;
    /// <summary>Sounds made in the last step.</summary>
    public IReadOnlyList<SoundEvent> Sounds => sounds;

    public GameWorld(Terrain terrain, IReadOnlyDictionary<SceneryKind, BakedModel> scenery, Vector2 start = default)
    {
        (Terrain, this.scenery) = (terrain, scenery);
        var position = new Vector3(start.X, terrain.Height(start.X, start.Y) + 0.05f, start.Y);
        NeedGround(position, wait: true);
        Player = new(Physics, position);
    }

    public LooseBody Place(BakedModel model, float x, float z, float above = 0, float turn = 0)
    {
        var position = new Vector3(x, Terrain.Height(x, z) - model.Bounds.Min.Y + 0.02f + above, z);
        NeedGround(position, wait: true);
        return Physics.AddLoose(model, position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn));
    }

    /// <summary>Moves the world forward by 1/60 second.</summary>
    public void Advance(Wishes wishes)
    {
        sounds.Clear();
        Hour = (Hour + HoursPerSecond * Physics.Step) % 24;
        NeedGround(Player.Position, wait: false);
        foreach (var body in Physics.Loose)
            if (body.Awake) NeedGround(body.Position, wait: true, around: 0);

        Player.Advance(wishes.Move, wishes.Jump);
        if (wishes.Use) { if (Carrying is null) PickUp(); else Release(); }
        if (Carrying is not null) Carry(wishes);
        Physics.Advance();
        if (thrown is not null && --thrownSteps == 0) { thrown.Carried = false; thrown = null; }
        Listen();
    }

    private void PickUp()
    {
        var chest = Player.Position + new Vector3(0, 0.8f, 0);
        LooseBody? best = null;
        float bestScore = float.MaxValue;
        foreach (var body in Physics.Loose)
        {
            var to = body.Center - chest;
            float distance = MathF.Max(to.Length() - body.Radius * 0.6f, 0);
            float ahead = Vector3.Dot(Vector3.Normalize(to with { Y = 0 } + new Vector3(1e-5f)), Player.Forward);
            if (distance > Reach || ahead < 0.2f || body.Model.Mass > MaxCarryMass) continue;
            float score = distance - ahead * 0.6f;
            if (score < bestScore) (best, bestScore) = (body, score);
        }
        if (best is null) return;
        if (best == thrown) thrown = null;
        Carrying = best;
        best.Carried = true;
        sounds.Add(new(SoundKind.PickUp, best.Center, 0.4f, best.Model.Mass));
    }

    private void Release()
    {
        Carrying!.Carried = false;
        Carrying = null;
    }

    private void Carry(Wishes wishes)
    {
        var body = Carrying!;
        if (wishes.Throw)
        {
            var aim = wishes.Aim == default ? Player.Forward + new Vector3(0, 0.35f, 0) : wishes.Aim;
            // The same push moves a lantern fast and a crate slowly.
            float speed = MathF.Min(ThrowImpulse / body.Model.Mass, 12);
            Release();
            body.Carried = true; // still passes the thrower for a moment
            body.Velocity = Player.Velocity * 0.7f + Vector3.Normalize(aim) * speed;
            body.Spin = Vector3.Cross(Vector3.UnitY, aim) * MathF.Min(speed * 0.5f, 4);
            (thrown, thrownSteps) = (body, 15);
            sounds.Add(new(SoundKind.Throw, body.Center, 0.6f, body.Model.Mass));
            return;
        }
        if (wishes.Aim != default && wishes.Move == default) Player.Face(MathF.Atan2(wishes.Aim.X, wishes.Aim.Z));

        // Pull the thing towards the hands with real velocities, so walls and other things can stop it.
        float size = body.Model.Bounds.Size.Z / 2;
        var hands = Player.Position + new Vector3(0, 0.98f, 0) + Player.Forward * (0.40f + size);
        var gap = hands - body.Center;
        if (gap.Length() > Reach * 1.2f) { Release(); return; }
        var pull = gap * 14;
        if (pull.Length() > 9) pull *= 9 / pull.Length();
        body.Velocity = Player.Velocity + pull;
        var wanted = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Player.Facing);
        var turn = wanted * Quaternion.Conjugate(body.Rotation);
        if (turn.W < 0) turn = -turn;
        body.Spin = new Vector3(turn.X, turn.Y, turn.Z) * 2 * 12;
    }

    private void Listen()
    {
        if (Player.Footfall) sounds.Add(new(SoundKind.Step, Player.Position, Math.Clamp(Player.Velocity.Length() / 6, 0.3f, 1)));
        if (Player.Landing > 1.5f) sounds.Add(new(SoundKind.Land, Player.Position, Math.Clamp(Player.Landing / 8, 0.3f, 1)));
        foreach (var body in Physics.Loose)
            if (body != Carrying && body.Impact > 0.5f)
                sounds.Add(new(SoundKind.Knock, body.Center, Math.Clamp(body.Impact / 6, 0.05f, 1), body.Model.Mass));
    }

    /// <summary>Makes sure there is solid ground around a place. Neighbors are prepared in the background.</summary>
    private void NeedGround(Vector3 position, bool wait, int around = 1)
    {
        int cx = (int)MathF.Floor(position.X / Terrain.ChunkSize), cz = (int)MathF.Floor(position.Z / Terrain.ChunkSize);
        for (int z = cz - around; z <= cz + around; z++)
            for (int x = cx - around; x <= cx + around; x++)
            {
                if (added.Contains((x, z))) continue;
                if (!ground.TryGetValue((x, z), out var task))
                {
                    var (chunkX, chunkZ) = (x, z);
                    ground[(x, z)] = task = Task.Run(() => Physics.PrepareGround(SolidChunk(chunkX, chunkZ)));
                }
                // Never let anything fall through a chunk that is still being made.
                bool underFeet = x == cx && z == cz;
                if (!task.IsCompleted && !wait && !underFeet) continue;
                Physics.AddGround(task.GetAwaiter().GetResult());
                ground.Remove((x, z));
                added.Add((x, z));
            }
    }

    private Mesh SolidChunk(int x, int z) => Mesh.Join([Terrain.BuildChunk(x, z, 1, skirt: false),
        .. Scenery.ForChunk(Terrain, x, z).Where(s => scenery.ContainsKey(s.Kind))
            .Select(s => scenery[s.Kind].Solid.Transform(s.Transform))]);

    public void Dispose()
    {
        Task.WaitAll(ground.Values);
        Player.Dispose();
        Physics.Dispose();
    }
}

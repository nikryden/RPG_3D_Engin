using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.World;

namespace Axiom.Sim.Wild;

/// <summary>
/// The fish in the calm water around the player. Which shoals live where follows from the place alone, so nothing of it is
/// kept in world files: dig a new pond and there will be fish in it.
/// </summary>
public sealed class Waterlife
{
    public static readonly FishKind Perch = new("beasts/perch", Coat.Perch, 0.30f, 1.5f, 0.42f, 0.045f), Roach = new("beasts/roach", Coat.Roach, 0.24f, 1.7f, 0.36f, 0.042f),
        Pike = new("beasts/pike", Coat.Pike, 0.80f, 0.55f, 0.85f, 0.075f);
    private const float Cell = 12, Near = 42, Far = 58;

    private readonly Dictionary<(int X, int Z), (Shoal Shoal, List<Fish> Fish)> cells = [];
    private readonly HashSet<(int, int)> empty = [];
    private List<Fish> fish = [];
    private int wait;

    public IReadOnlyList<Fish> Fish => fish;

    internal void Clear()
    {
        cells.Clear();
        empty.Clear();
        fish = [];
        wait = 0;
    }

    internal void Advance(GameWorld world, List<SoundEvent> sounds)
    {
        if (--wait <= 0) (wait, _) = (30, Settle(world));
        foreach (var (shoal, _) in cells.Values) shoal.Advance(world.Terrain);
        foreach (var f in fish)
        {
            bool touched = f.Advance(world, fish);
            // Close below the surface a quick fish pushes the water up in front of it.
            if (f.Speed > 0.55f && world.Terrain.WaterAt(f.Position.X, f.Position.Z) is { } over && over.Level - f.Position.Y < 0.16f) world.Wake.Stir(f, f.Position with { Y = over.Level }, MathF.Min(f.Speed * 0.35f, 0.7f), 0.7f, world.Time);
            if (!touched || world.Terrain.WaterAt(f.Position.X, f.Position.Z) is not { } water) continue;
            // A ring on the water, and a small sound.
            world.Wake.Stir(f, f.Position with { Y = water.Level }, 0.25f, 1, world.Time);
            sounds.Add(new(SoundKind.Wade, f.Position, 0.12f));
        }
    }

    /// <summary>Shoals appear and disappear out of sight.</summary>
    private bool Settle(GameWorld world)
    {
        var at = world.Player.Position;
        bool changed = false;
        foreach (var key in cells.Keys.Where(k => Away(k, at) > Far).ToList()) changed |= cells.Remove(key);
        int reach = (int)(Near / Cell) + 1, cx = (int)MathF.Floor(at.X / Cell), cz = (int)MathF.Floor(at.Z / Cell);
        for (int z = cz - reach; z <= cz + reach; z++)
            for (int x = cx - reach; x <= cx + reach; x++)
            {
                if (cells.ContainsKey((x, z)) || empty.Contains((x, z)) || Away((x, z), at) > Near) continue;
                if (Hatch(world.Terrain, x, z) is { } born) (cells[(x, z)], changed) = (born, true);
                else empty.Add((x, z));
            }
        if (changed) fish = [.. cells.OrderBy(c => c.Key).SelectMany(c => c.Value.Fish)];
        return changed;
    }

    private static float Away((int X, int Z) cell, Vector3 from) => new Vector2((cell.X + 0.5f) * Cell - from.X, (cell.Z + 0.5f) * Cell - from.Z).Length();

    private static (Shoal, List<Fish>)? Hatch(Terrain terrain, int x, int z)
    {
        var random = Chance.At(7, x, z);
        // The deepest of a few places.
        Vector3 best = default;
        float deepest = 0;
        for (int i = 0; i < 12; i++)
        {
            float px = (x + random.NextSingle()) * Cell, pz = (z + random.NextSingle()) * Cell;
            if (terrain.WaterAt(px, pz) is not { } water || water.Flow.Length() > 0.15f) continue;
            float depth = water.Level - terrain.Height(px, pz);
            if (depth > deepest) (deepest, best) = (depth, new(px, water.Level - 0.2f, pz));
        }
        if (deepest < 0.5f) return null;
        float dice = random.NextSingle();
        var kind = deepest > 1.3f && dice < 0.16f ? Pike : dice < 0.55f ? Perch : Roach;
        int count = kind == Pike ? 1 : 4 + random.Next(6);
        // Shallow water is for the young ones.
        float grown = Math.Clamp(0.45f + deepest * 0.4f, 0.5f, 1);
        var shoal = new Shoal(kind, best, random);
        var born = new List<Fish>();
        for (int i = 0; i < count * 6 && born.Count < count; i++)
        {
            var at = best + new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f) * 1.6f;
            float size = grown * (0.78f + 0.44f * random.NextSingle());
            if (Wild.Fish.Room(terrain, at.X, at.Z, kind, size) is not { } room) continue;
            born.Add(new(kind, at with { Y = float.Lerp(room.Low, room.High, 0.3f + 0.6f * random.NextSingle()) }, random.NextSingle() * MathF.Tau, random.NextSingle(), size, shoal, random));
        }
        return born.Count == 0 ? null : (shoal, born);
    }
}

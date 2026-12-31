using System.Numerics;

namespace Axiom.Core.World;

public enum Brush { Raise, Lower, Smooth, Flatten, Paint, Unpaint, Dry }

/// <summary>Changes a world, remembers every step for undo, and keeps track of what must be rebuilt.</summary>
public sealed class WorldEditor(WorldMap map)
{
    private const int MaxSteps = 200;

    /// <summary>What one undo takes back: for everything touched, how it was and how it became.</summary>
    private sealed class Step
    {
        public readonly Dictionary<(int, int), (GroundTile? Before, GroundTile? After)> Tiles = [];
        public readonly Dictionary<int, (Thing? Before, Thing? After)> Things = [];
        public readonly Dictionary<(int, int), (bool Before, bool After)> Cleared = [];
        public readonly Dictionary<int, (PlaceName? Before, PlaceName? After)> Names = [];
        public bool IsEmpty => Tiles.Count + Things.Count + Cleared.Count + Names.Count == 0;
    }

    private readonly List<Step> done = [], undone = [];
    private Step? open, saved;

    public WorldMap Map => map;
    /// <summary>Chunks that look different now. Whoever rebuilds them empties this.</summary>
    public HashSet<(int X, int Z)> Changed { get; } = [];
    public bool CanUndo => done.Count > 0;
    public bool CanRedo => undone.Count > 0;
    public bool Unsaved => done.LastOrDefault() != saved || open is { IsEmpty: false };

    public void MarkSaved() => saved = done.LastOrDefault();

    /// <summary>Everything until <see cref="End"/> is undone together, such as one stroke of a brush.</summary>
    public void Begin() => open ??= new();

    public void End()
    {
        if (open is { IsEmpty: false })
        {
            done.Add(open);
            if (done.Count > MaxSteps) done.RemoveAt(0);
            undone.Clear();
        }
        open = null;
    }

    public void Undo() => Travel(done, undone, before: true);
    public void Redo() => Travel(undone, done, before: false);

    private void Travel(List<Step> from, List<Step> to, bool before)
    {
        End();
        if (from.Count == 0) return;
        var step = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(step);
        foreach (var (key, change) in step.Tiles) PutTile(key, before ? change.Before : change.After);
        foreach (var (id, change) in step.Things) PutThing(id, before ? change.Before : change.After);
        foreach (var (id, change) in step.Names) PutName(id, before ? change.Before : change.After);
        foreach (var (cell, change) in step.Cleared) PutCleared(cell, before ? change.Before : change.After);
    }

    public int AddName(PlaceName name)
    {
        int id = map.Names.Keys.LastOrDefault() + 1;
        SetName(id, name);
        return id;
    }

    /// <summary>Replaces a name on the map, or removes it with null.</summary>
    public void SetName(int id, PlaceName? name) => Record(() =>
    {
        var now = map.Names.GetValueOrDefault(id);
        if (now == name) return;
        open!.Names[id] = (open.Names.TryGetValue(id, out var first) ? first.Before : now, name);
        PutName(id, name);
    });

    /// <summary>Goes up with every change, for whoever keeps a picture of the world.</summary>
    public int Version { get; private set; }

    public int Add(Thing thing)
    {
        int id = map.NextId;
        Set(id, thing);
        return id;
    }

    /// <summary>Replaces a thing, or removes it with null.</summary>
    public void Set(int id, Thing? thing) => Record(() =>
    {
        var now = map.Things.GetValueOrDefault(id);
        if (now == thing) return;
        open!.Things[id] = (open.Things.TryGetValue(id, out var first) ? first.Before : now, thing);
        PutThing(id, thing);
    });

    /// <summary>
    /// Turns a tree or rock that grows by itself into a placed thing. Joins the step that is open, if any,
    /// so taking it over and dragging it is one undo.
    /// </summary>
    public int TakeOver((int X, int Z) cell, Thing thing)
    {
        int id = 0;
        Record(() =>
        {
            Clear(cell);
            id = Add(thing);
        });
        return id;
    }

    /// <summary>Removes the tree or rock that grows in a cell by itself.</summary>
    public void Clear((int X, int Z) cell) => Record(() =>
    {
        if (map.Cleared.Contains(cell)) return;
        open!.Cleared[cell] = (false, true);
        PutCleared(cell, true);
    });

    /// <summary>Works the ground for one moment. Strength 1 is a comfortable speed. Target is for flattening.</summary>
    public void Stroke(Brush brush, Vector2 center, float radius, float strength, float seconds, float target = 0, Paint paint = default) => EditTiles(tileAt =>
    {
        var terrain = map.Terrain;
        int x0 = (int)MathF.Ceiling(center.X - radius), x1 = (int)MathF.Floor(center.X + radius);
        int z0 = (int)MathF.Ceiling(center.Y - radius), z1 = (int)MathF.Floor(center.Y + radius);
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float edge = 1 - Vector2.DistanceSquared(center, new(x, z)) / (radius * radius);
                if (edge <= 0) continue;
                float force = edge * edge * strength * seconds;
                var (tile, i) = tileAt(x, z);
                // Reads the old ground and writes the new, so the order of points does not matter.
                switch (brush)
                {
                    case Brush.Raise: tile.Height[i] += force * 5; break;
                    case Brush.Lower: tile.Height[i] -= force * 5; break;
                    case Brush.Flatten: tile.Height[i] += (target - terrain.Height(x, z)) * MathF.Min(force * 6, 1); break;
                    case Brush.Smooth:
                        float around = (terrain.Height(x - 1, z) + terrain.Height(x + 1, z) + terrain.Height(x, z - 1) + terrain.Height(x, z + 1)) / 4;
                        tile.Height[i] += (around - terrain.Height(x, z)) * MathF.Min(force * 25, 1);
                        break;
                    case Brush.Dry: (tile.Water[i], tile.Flow[i], tile.Mud[i]) = (0, 0, 0); break;
                    default: tile.Paint[i] = Mix(tile.Paint[i], brush == Brush.Paint ? (int)paint : -1, (int)MathF.Ceiling(force * 900)); break;
                }
            }
    });

    /// <summary>Digs and fills a lake or a river, as worked out by <see cref="WaterShaper"/>.</summary>
    public void Reshape(IReadOnlyCollection<GroundPoint> points) => EditTiles(tileAt =>
    {
        foreach (var p in points)
        {
            if (p.Cover == 0 && p.Lift == 0 && map.Terrain.Edits.WaterAt(p.X, p.Z) == (p.Water, p.Flow)) continue;
            var (tile, i) = tileAt(p.X, p.Z);
            tile.Height[i] += p.Lift;
            (tile.Water[i], tile.Flow[i]) = (p.Water, p.Flow);
            int missing = p.Cover - (int)(tile.Paint[i] >> (int)p.Paint * 8 & 255);
            if (missing > 0) tile.Paint[i] = Mix(tile.Paint[i], (int)p.Paint, missing);
        }
    });

    /// <summary>Makes one lake or stream as muddy as wanted, 0 to 1, or like all others with null.</summary>
    public void Muddy(WaterBody water, float? mud) => EditTiles(tileAt =>
    {
        byte value = mud is { } m ? (byte)(1 + MathF.Round(Math.Clamp(m, 0, 1) * 254)) : (byte)0;
        foreach (var (x, z) in water.Points)
        {
            var (tile, i) = tileAt(x, z);
            tile.Mud[i] = value;
        }
    });

    /// <summary>For all water that has no value of its own. This is not part of undo.</summary>
    public void MuddyWorld(float mud)
    {
        map.Mud = Math.Clamp(mud, 0, 1);
        // Water with its own value is stored as the difference.
        foreach (var (key, tile) in map.Terrain.Edits.Tiles)
            if (tile.HasMud) Touch(key);
    }

    /// <summary>Changes copies of the tiles, which then replace the old ones. The work asks for a tile and an index by grid point.</summary>
    private void EditTiles(Action<Func<int, int, (GroundTile Tile, int Index)>> work) => Record(() =>
    {
        var edits = map.Terrain.Edits;
        var copies = new Dictionary<(int, int), GroundTile>();
        work((x, z) =>
        {
            var (key, i) = GroundEdits.Locate(x, z);
            if (!copies.TryGetValue(key, out var tile)) copies[key] = tile = new(edits[key]);
            return (tile, i);
        });
        foreach (var (key, tile) in copies)
        {
            open!.Tiles[key] = (open.Tiles.TryGetValue(key, out var first) ? first.Before : edits[key], tile);
            PutTile(key, tile);
        }
    });

    /// <summary>Strengthens one paint and weakens the others, keeping the sum at 255 or less.</summary>
    internal static ulong Mix(ulong now, int channel, int amount)
    {
        Span<int> parts = stackalloc int[8];
        int sum = 0;
        for (int i = 0; i < 8; i++)
        {
            parts[i] = (int)(now >> i * 8 & 255);
            if (i == channel) parts[i] = Math.Min(parts[i] + amount, 255);
            sum += parts[i];
        }
        int excess = channel >= 0 ? sum - 255 : 0;
        ulong mixed = 0;
        for (int i = 0; i < 8; i++)
        {
            if (i != channel)
            {
                int cut = Math.Min(parts[i], channel >= 0 ? Math.Max(excess, 0) : amount);
                parts[i] -= cut;
                excess -= cut;
            }
            mixed |= (ulong)parts[i] << i * 8;
        }
        return mixed;
    }

    private void Record(Action change)
    {
        bool single = open is null;
        Begin();
        change();
        if (single) End();
    }

    private void PutName(int id, PlaceName? name)
    {
        Version++;
        if (name is null) map.Names.Remove(id); else map.Names[id] = name;
    }

    private void PutThing(int id, Thing? thing)
    {
        Version++;
        if (thing is null) map.Things.Remove(id); else map.Things[id] = thing;
    }

    private void PutCleared((int X, int Z) cell, bool cleared)
    {
        Version++;
        if (cleared) map.Cleared.Add(cell); else map.Cleared.Remove(cell);
        Changed.Add(Scenery.ChunkOf(cell));
    }

    private void PutTile((int X, int Z) key, GroundTile? tile)
    {
        map.Terrain.Edits[key] = tile;
        Touch(key);
    }

    private void Touch((int X, int Z) key)
    {
        Version++;
        // Borders are shared: the neighbors use this tile's first row and column too.
        for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++) Changed.Add((key.X + x, key.Z + z));
    }
}

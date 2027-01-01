using System.Numerics;
using Axiom.Core.Imaging;
using Axiom.Core.Sdf;

namespace Axiom.Core.Meshing;

/// <summary>How a picture lies on a mesh, with one place for every vertex.</summary>
public sealed record Covering(Vector2[] Places, Image? Picture);

public sealed record BakedPart(Material Material, Mesh Mesh, Covering? Covering = null);

/// <summary>A model turned into triangles once, shared by graphics and physics.</summary>
public sealed partial class BakedModel
{
    /// <summary>How much coarser each level of detail is than the first.</summary>
    private static readonly float[] Coarseness = [1, 2.5f, 6];

    public string Name { get; }
    /// <summary>Plants sway in the wind and change detail at other distances.</summary>
    public bool IsPlant { get; }
    /// <summary>False for shrubs, whose stems give way when somebody walks through them, and for models without solid parts.</summary>
    public bool Blocks { get; } = true;
    /// <summary>True for people, who are drawn in a pose.</summary>
    public bool Bends { get; }
    /// <summary>The bones of an animal, or null for everything else.</summary>
    public Beasts.Rig? Rig { get; }
    /// <summary>Distances in meters where coarser levels start, or null to decide by size.</summary>
    public float[]? Reach { get; }
    /// <summary>Levels of detail, finest first.</summary>
    public IReadOnlyList<IReadOnlyList<BakedPart>> Levels { get; }
    /// <summary>A light mesh of only the solid parts, for collisions.</summary>
    public Mesh Solid { get; }
    public Bounds Bounds { get; }
    /// <summary>See <see cref="Model.Room"/>.</summary>
    public Vector4? Room { get; }
    public IReadOnlyList<Rise> Rises { get; } = [];
    public Lid? Lid { get; }
    /// <summary>See <see cref="Model.Grip"/>.</summary>
    public Vector3? Grip { get; }
    /// <summary>See <see cref="Model.Pit"/>.</summary>
    public Vector2? Pit { get; }
    public PointLight? Light { get; }
    public IReadOnlyList<Vector3> Smokes { get; } = [];
    public IReadOnlyList<Vector4> Fires { get; } = [];
    public IReadOnlyList<World.Sheet> Sheets { get; } = [];
    /// <summary>In kilograms: the volume of every solid part times its density.</summary>
    public float Mass { get; }
    /// <summary>Average weight of its solid parts in kg per cubic meter. Below 1000 it floats.</summary>
    public float Density { get; } = 1000;

    public BakedModel(Model model, bool levels = true)
    {
        Name = model.Name;
        (Light, Smokes, Fires, Sheets, Room, Rises, Lid, Grip, Pit, Rig) = (model.Light, model.Smokes, model.Fires, model.Sheets, model.Room, model.Rises, model.Lid, model.Grip, model.Pit, model.Rig);
        if (model.Plant is { } plant)
        {
            // A plant is only a plant: its leaves are not solid and its weight is the wood.
            var grown = PlantBuilder.Build(plant, levels);
            (IsPlant, Levels, Solid, Mass) = (true, grown.Levels, grown.Trunk, grown.Volume * plant.Bark.Density);
            Density = plant.Bark.Density;
            Blocks = plant.Radius >= 0.04f;
            Bounds = Around(Levels[0].SelectMany(p => p.Mesh.Vertices));
            return;
        }
        var baked = Coarseness.Take(levels ? 3 : 1).AsParallel().AsOrdered().Select(k => Bake(model.Parts, k, model.Rig)).ToList();
        Levels = [.. baked.Where(parts => parts.Count > 0)];
        if (model.Growths.Count > 0)
        {
            var grown = model.Growths.AsParallel().AsOrdered().Select(g => GrowthBuilder.Build(g, levels)).ToList();
            // Leaves get coarser earlier than walls, so every step of either one is a level.
            float wide = Bigness(model);
            float[] leaves = GrowthBuilder.Reach, walls = [MathF.Max(leaves[0], wide * 4), MathF.Max(leaves[1], wide * 14)];
            Reach = levels ? [.. walls.Concat(leaves).Distinct().Order()] : [];
            Levels = [.. Reach.Prepend(0).Select(from => (IReadOnlyList<BakedPart>)
                [.. Levels.Count == 0 ? [] : Levels[Math.Min(walls.Count(r => r <= from), Levels.Count - 1)], .. grown.Select(g => g[leaves.Count(r => r <= from)]).Where(p => p.Mesh.TriangleCount > 0)])
                .Where(parts => parts.Count > 0)];
        }
        if (Levels.Count == 0) throw new InvalidOperationException($"model '{model.Name}' has no visible surface");
        Bounds = model.Parts.Select(p => p.Shape.Bounds).Concat(model.Growths.Select(g => g.Form.Bounds.Grow(g.Depth + g.Length))).Where(b => !b.IsEmpty).Aggregate((a, b) => a.Union(b));

        var solid = model.Parts.Where(p => p.Solid).ToList();
        // Floors and windows are thin, so they keep all their detail.
        static bool Thin(ModelPart p) => p.Material.Kind is MaterialKind.Planks or MaterialKind.Pane;
        var coarse = Bake(solid.Where(p => !Thin(p)), 2.5f).Concat(Bake(solid.Where(Thin), 1)).ToList();
        Solid = Mesh.Join((coarse.Count > 0 ? coarse : Bake(solid, 1)).Select(p => p.Mesh).Concat(Rises.Where(r => !r.Ladder).Select(r => r.Slope())).Concat(Lid is { } lid ? [lid.Board(Bounds)] : []));
        Blocks = Solid.TriangleCount > 0;
        var fine = baked[0].Count == model.Parts.Count ? [.. baked[0].Where((_, i) => model.Parts[i].Solid)] : Bake(solid, 1);
        Mass = fine.Sum(p => p.Mesh.Volume() * p.Material.Density);
        if (Mass > 0) Density = Mass / fine.Sum(p => p.Mesh.Volume());
    }

    private static float Bigness(Model model) => model.Parts.Select(p => p.Shape.Bounds).Concat(model.Growths.Select(g => g.Form.Bounds)).Aggregate((a, b) => a.Union(b)).Size.Length() / 2;

    /// <summary>For something that changes its shape inside these bounds, such as cloth.</summary>
    public BakedModel(string name, Material material, Mesh mesh, Bounds bounds) : this(name, material, mesh) => (Bounds, Solid, Blocks) = (bounds, new([], []), false);

    public BakedModel(string name, Material material, Mesh mesh)
    {
        Name = name;
        Levels = [[new(material, mesh)]];
        Solid = mesh;
        Bounds = Around(mesh.Vertices);
    }

    /// <summary>For looks only, made elsewhere: one mesh per level of detail. Reach is the distance where each next one starts.</summary>
    public BakedModel(string name, Material material, IReadOnlyList<Mesh> levels, float[] reach)
    {
        (Name, Reach, Blocks, Solid) = (name, reach, false, new([], []));
        Levels = [.. levels.Select(mesh => (IReadOnlyList<BakedPart>)[new(material, mesh)])];
        Bounds = Around(levels[0].Vertices);
    }

    /// <summary>A person: triangles that bend at the joints. See <see cref="People.Body"/>.</summary>
    public BakedModel(string name, IReadOnlyList<IReadOnlyList<BakedPart>> levels, float[] reach)
    {
        (Name, Levels, Reach, Bends, Blocks, Solid) = (name, levels, reach, true, false, new([], []));
        Bounds = Around(levels[0].SelectMany(p => p.Mesh.Vertices));
    }

    private static Bounds Around(IEnumerable<Vertex> vertices)
    {
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var v in vertices) (min, max) = (Vector3.Min(min, v.Position), Vector3.Max(max, v.Position));
        return new(min, max);
    }

    public static BakedModel Load(string path, bool levels = true) => new(ModelParser.Load(path), levels);

    /// <summary>Tells the shader for every point of wood and stone which beam, board or stone it is on.</summary>
    private static Mesh Grained(ModelPart part, Mesh mesh)
    {
        if (part.Material.Kind is not (MaterialKind.Wood or MaterialKind.Stone or MaterialKind.Log)) return mesh;
        // A triangle lies on one piece only. Where two meet, both get their own points.
        var pieces = new ulong[mesh.TriangleCount];
        var gaps = new float[mesh.Vertices.Length];
        Parallel.For(0, gaps.Length, i => gaps[i] = part.Shape.GrainAt(mesh.Vertices[i].Position - mesh.Vertices[i].Normal * 0.002f).Gap);
        if (part.Material.Kind == MaterialKind.Stone && Array.TrueForAll(gaps, g => g < 0)) return mesh; // hewn from one block
        Parallel.For(0, pieces.Length, t =>
        {
            Vertex a = mesh.Vertices[mesh.Indices[t * 3]], b = mesh.Vertices[mesh.Indices[t * 3 + 1]], c = mesh.Vertices[mesh.Indices[t * 3 + 2]];
            var inward = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            pieces[t] = (part.Shape.GrainAt((a.Position + b.Position + c.Position) / 3 - inward * (0.002f / MathF.Max(inward.Length(), 1e-12f))) with { Gap = 0 }).Pack();
        });
        // Around the heart of a log the shader draws rings, and bark at the rim.
        ulong Heart(int t, uint vertex)
        {
            if (part.Material.Kind != MaterialKind.Log) return 0;
            Vector3 a = mesh.Vertices[mesh.Indices[t * 3]].Position, b = mesh.Vertices[mesh.Indices[t * 3 + 1]].Position, c = mesh.Vertices[mesh.Indices[t * 3 + 2]].Position, p = mesh.Vertices[vertex].Position;
            var heart = part.Shape.GrainAt(Vector3.Lerp(p, (a + b + c) / 3, 0.04f)).Heart;
            static ulong Byte(float v) => (ulong)(Math.Clamp(v * 0.4f + 0.5f, 0, 1) * 255 + 0.5f);
            return Byte(heart.X) << 40 | Byte(heart.Y) << 48;
        }
        var known = new Dictionary<(uint, ulong), uint>();
        var vertices = new List<Vertex>(mesh.Vertices.Length * 5 / 4);
        var indices = new uint[mesh.Indices.Length];
        for (int i = 0; i < indices.Length; i++)
        {
            uint old = mesh.Indices[i];
            if (!known.TryGetValue((old, pieces[i / 3]), out uint at))
            {
                known[(old, pieces[i / 3])] = at = (uint)vertices.Count;
                vertices.Add(mesh.Vertices[old] with { Data = pieces[i / 3] | Heart(i / 3, old) | (ulong)(Math.Clamp(gaps[old], 0, 1) * 255 + 0.5f) << 32 });
            }
            indices[i] = at;
        }
        return new([.. vertices], indices);
    }

    private static List<BakedPart> Bake(IEnumerable<ModelPart> parts, float coarseness, Beasts.Rig? rig = null)
    {
        var bare = parts.Where(p => p.Bone is not null && p.Material.Kind == MaterialKind.Plain && !p.Name.StartsWith("tongue"))
            .Select(p => (p.Shape.Bounds.Center, p.Shape.Bounds.Size.X / 2)).ToList();
        // Fins and wings are as thin as a cell, and would vanish with a larger one.
        float Cell(ModelPart p) => p.Cell * (p.Material.Kind is MaterialKind.Fin or MaterialKind.Wing ? 1 : coarseness);
        return [.. parts.Select(p => new BakedPart(p.Material, rig is null ? Grained(p, Mesher.Build(p.Shape, Cell(p))) : rig.Bind(Mesher.Build(p.Shape, Cell(p)), p.Bone is { } b ? rig[b] : -1, bare)))
            .Where(p => p.Mesh.TriangleCount > 0)];
    }
}

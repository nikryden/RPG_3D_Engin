using System.Numerics;
using Axiom.Core.Imaging;
using Axiom.Core.Sdf;

namespace Axiom.Core.Meshing;

/// <summary>How a picture lies on a mesh, with one place for every vertex.</summary>
public sealed record Covering(Vector2[] Places, Image? Picture);

public sealed record BakedPart(Material Material, Mesh Mesh, Covering? Covering = null);

/// <summary>A model turned into triangles once, shared by graphics and physics.</summary>
public sealed class BakedModel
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
    /// <summary>Distances in meters where coarser levels start, or null to decide by size.</summary>
    public float[]? Reach { get; }
    /// <summary>Levels of detail, finest first.</summary>
    public IReadOnlyList<IReadOnlyList<BakedPart>> Levels { get; }
    /// <summary>A light mesh of only the solid parts, for collisions.</summary>
    public Mesh Solid { get; }
    public Bounds Bounds { get; }
    public PointLight? Light { get; }
    public IReadOnlyList<Vector3> Smokes { get; } = [];
    public IReadOnlyList<Vector4> Fires { get; } = [];
    /// <summary>In kilograms: the volume of every solid part times its density.</summary>
    public float Mass { get; }
    /// <summary>Average weight of its solid parts in kg per cubic meter. Below 1000 it floats.</summary>
    public float Density { get; } = 1000;

    public BakedModel(Model model, bool levels = true)
    {
        Name = model.Name;
        (Light, Smokes, Fires) = (model.Light, model.Smokes, model.Fires);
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
        Levels = [.. Coarseness.Take(levels ? 3 : 1).AsParallel().AsOrdered().Select(k => Bake(model.Parts, k))
            .Where(parts => parts.Count > 0)];
        if (model.Growths.Count > 0)
        {
            var grown = model.Growths.AsParallel().AsOrdered().Select(g => GrowthBuilder.Build(g, levels)).ToList();
            Levels = [.. Enumerable.Range(0, levels ? 3 : 1).Select(i => (IReadOnlyList<BakedPart>)
                [.. i < Levels.Count ? Levels[i] : [], .. grown.Select(g => g[i]).Where(p => p.Mesh.TriangleCount > 0)])];
            Reach = GrowthBuilder.Reach;
        }
        if (Levels.Count == 0) throw new InvalidOperationException($"model '{model.Name}' has no visible surface");
        Bounds = model.Parts.Select(p => p.Shape.Bounds).Concat(model.Growths.Select(g => g.Form.Bounds.Grow(g.Depth + g.Length))).Where(b => !b.IsEmpty).Aggregate((a, b) => a.Union(b));

        var solid = model.Parts.Where(p => p.Solid).ToList();
        var coarse = Bake(solid, 2.5f);
        Solid = Mesh.Join((coarse.Count > 0 ? coarse : Bake(solid, 1)).Select(p => p.Mesh));
        Blocks = Solid.TriangleCount > 0;
        var fine = Bake(solid, 1);
        Mass = fine.Sum(p => p.Mesh.Volume() * p.Material.Density);
        if (Mass > 0) Density = Mass / fine.Sum(p => p.Mesh.Volume());
    }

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

    private static List<BakedPart> Bake(IEnumerable<ModelPart> parts, float coarseness) =>
        [.. parts.Select(p => new BakedPart(p.Material, Mesher.Build(p.Shape, p.Cell * coarseness)))
            .Where(p => p.Mesh.TriangleCount > 0)];
}

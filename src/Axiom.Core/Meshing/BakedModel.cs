using System.Numerics;
using Axiom.Core.Sdf;

namespace Axiom.Core.Meshing;

public sealed record BakedPart(Material Material, Mesh Mesh);

/// <summary>A model turned into triangles once, shared by graphics and physics.</summary>
public sealed class BakedModel
{
    /// <summary>How much coarser each level of detail is than the first.</summary>
    private static readonly float[] Coarseness = [1, 2.5f, 6];

    public string Name { get; }
    /// <summary>Levels of detail, finest first.</summary>
    public IReadOnlyList<IReadOnlyList<BakedPart>> Levels { get; }
    /// <summary>A light mesh of only the solid parts, for collisions.</summary>
    public Mesh Solid { get; }
    public Bounds Bounds { get; }
    public PointLight? Light { get; }
    /// <summary>In kilograms: the volume of every solid part times its density.</summary>
    public float Mass { get; }

    public BakedModel(Model model, bool levels = true)
    {
        Name = model.Name;
        Light = model.Light;
        Levels = [.. Coarseness.Take(levels ? 3 : 1).AsParallel().AsOrdered().Select(k => Bake(model.Parts, k))
            .Where(parts => parts.Count > 0)];
        if (Levels.Count == 0) throw new InvalidOperationException($"model '{model.Name}' has no visible surface");
        Bounds = model.Parts.Select(p => p.Shape.Bounds).Where(b => !b.IsEmpty).Aggregate((a, b) => a.Union(b));

        var solid = model.Parts.Where(p => p.Solid).ToList();
        var coarse = Bake(solid, 2.5f);
        Solid = Mesh.Join((coarse.Count > 0 ? coarse : Bake(solid, 1)).Select(p => p.Mesh));
        Mass = Bake(solid, 1).Sum(p => p.Mesh.Volume() * p.Material.Density);
    }

    public BakedModel(string name, Material material, Mesh mesh)
    {
        Name = name;
        Levels = [[new(material, mesh)]];
        Solid = mesh;
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var v in mesh.Vertices) (min, max) = (Vector3.Min(min, v.Position), Vector3.Max(max, v.Position));
        Bounds = new(min, max);
    }

    public static BakedModel Load(string path, bool levels = true) => new(ModelParser.Load(path), levels);

    private static List<BakedPart> Bake(IEnumerable<ModelPart> parts, float coarseness) =>
        [.. parts.Select(p => new BakedPart(p.Material, Mesher.Build(p.Shape, p.Cell * coarseness)))
            .Where(p => p.Mesh.TriangleCount > 0)];
}

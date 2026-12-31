using System.Numerics;
using Axiom.Core;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>A baked model stored in graphics memory.</summary>
public sealed unsafe class GpuModel : IDisposable
{
    internal readonly record struct Piece(Material Material, uint FirstIndex, uint IndexCount, int VertexOffset, nint Picture = 0);

    private readonly GpuDevice device;
    internal SDL_GPUBuffer* Vertices { get; }
    internal SDL_GPUBuffer* Indices { get; }
    /// <summary>Where each vertex is on its picture. Only people have these.</summary>
    internal SDL_GPUBuffer* Places { get; }
    /// <summary>For each level of detail, the pieces to draw.</summary>
    internal IReadOnlyList<Piece[]> Levels { get; }
    /// <summary>Scratch space for the renderer: which copies to draw at each level.</summary>
    internal List<Matrix4x4>[] Visible { get; }
    internal Vector3 Center { get; }
    internal float Radius { get; }
    /// <summary>The distance in meters from which each coarser level is used.</summary>
    private readonly float[] reach;
    /// <summary>Only leaves and twigs, whose shadows look the same with less detail.</summary>
    private readonly bool leafy;
    public Bounds Bounds { get; }
    public PointLight? Light { get; }
    public IReadOnlyList<Vector3> Smokes { get; }
    public IReadOnlyList<Vector4> Fires { get; }
    internal bool Bends { get; }
    /// <summary>See <see cref="ViewUniforms.Give"/>.</summary>
    internal float Give { get; }
    /// <summary>At the finest level.</summary>
    public int TriangleCount { get; }

    public GpuModel(GpuDevice device, BakedModel model)
    {
        this.device = device;
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        var places = new List<Vector2>();
        var levels = new List<Piece[]>();
        foreach (var parts in model.Levels)
        {
            var pieces = new List<Piece>();
            foreach (var (material, mesh, covering) in parts)
            {
                pieces.Add(new(material, (uint)indices.Count, (uint)mesh.Indices.Length, vertices.Count,
                    covering is null ? 0 : (nint)device.PictureOf(covering.Picture)));
                if (covering is not null) places.AddRange(covering.Places);
                vertices.AddRange(mesh.Vertices);
                indices.AddRange(mesh.Indices);
            }
            levels.Add([.. pieces]);
        }
        Levels = levels;
        Visible = [.. levels.Select(_ => new List<Matrix4x4>())];
        (Light, Bends, Smokes, Fires) = (model.Light, model.Bends, model.Smokes, model.Fires);
        Bounds = model.Bounds;
        Give = model.IsPlant ? model.Blocks ? -1 : 1 : model.Blocks ? 0.3f : 1;
        (Center, Radius) = (Bounds.Center, Bounds.Size.Length() / 2);
        reach = model.Reach ?? (model.IsPlant
            ? [MathF.Max(6, Radius * 1.5f), MathF.Max(17, Radius * 5), MathF.Max(40, Radius * 15)]
            : [MathF.Max(12, Radius * 9), MathF.Max(35, Radius * 34)]);
        leafy = model.Levels[0].All(p => p.Material.Kind is MaterialKind.Foliage or MaterialKind.Petal or MaterialKind.Bark);
        TriangleCount = model.Levels[0].Sum(p => p.Mesh.TriangleCount);
        Vertices = device.Upload<Vertex>([.. vertices], SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX);
        if (places.Count > 0) Places = device.Upload<Vector2>([.. places], SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX);
        Indices = device.Upload<uint>([.. indices], SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX);
    }

    internal int LevelAt(float distance, int coarser, bool shadow)
    {
        int level = 0;
        while (level < reach.Length && distance >= reach[level]) level++;
        if (level == 0 && coarser == 0 && shadow && leafy) coarser = 1;
        return Math.Min(level + coarser, Levels.Count - 1);
    }

    public void Dispose()
    {
        SDL_ReleaseGPUBuffer(device.Handle, Vertices);
        SDL_ReleaseGPUBuffer(device.Handle, Indices);
        if (Places != null) SDL_ReleaseGPUBuffer(device.Handle, Places);
    }
}

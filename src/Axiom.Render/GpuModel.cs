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
    internal readonly record struct Piece(Material Material, uint FirstIndex, uint IndexCount, int VertexOffset);

    private readonly GpuDevice device;
    internal SDL_GPUBuffer* Vertices { get; }
    internal SDL_GPUBuffer* Indices { get; }
    /// <summary>For each level of detail, the pieces to draw.</summary>
    internal IReadOnlyList<Piece[]> Levels { get; }
    /// <summary>Scratch space for the renderer: which copies to draw at each level.</summary>
    internal List<Matrix4x4>[] Visible { get; }
    internal Vector3 Center { get; }
    internal float Radius { get; }
    public Bounds Bounds { get; }
    public PointLight? Light { get; }
    /// <summary>At the finest level.</summary>
    public int TriangleCount { get; }

    public GpuModel(GpuDevice device, BakedModel model)
    {
        this.device = device;
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        var levels = new List<Piece[]>();
        foreach (var parts in model.Levels)
        {
            var pieces = new List<Piece>();
            foreach (var (material, mesh) in parts)
            {
                pieces.Add(new(material, (uint)indices.Count, (uint)mesh.Indices.Length, vertices.Count));
                vertices.AddRange(mesh.Vertices);
                indices.AddRange(mesh.Indices);
            }
            levels.Add([.. pieces]);
        }
        Levels = levels;
        Visible = [.. levels.Select(_ => new List<Matrix4x4>())];
        Light = model.Light;
        Bounds = model.Bounds;
        (Center, Radius) = (Bounds.Center, Bounds.Size.Length() / 2);
        TriangleCount = model.Levels[0].Sum(p => p.Mesh.TriangleCount);
        Vertices = device.Upload<Vertex>([.. vertices], SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX);
        Indices = device.Upload<uint>([.. indices], SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX);
    }

    public void Dispose()
    {
        SDL_ReleaseGPUBuffer(device.Handle, Vertices);
        SDL_ReleaseGPUBuffer(device.Handle, Indices);
    }
}

using Axiom.Core;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>A model meshed and stored in graphics memory.</summary>
public sealed unsafe class GpuModel : IDisposable
{
    internal readonly record struct Draw(Material Material, uint FirstIndex, uint IndexCount, int VertexOffset);

    private readonly GpuDevice device;
    internal SDL_GPUBuffer* Vertices { get; }
    internal SDL_GPUBuffer* Indices { get; }
    internal IReadOnlyList<Draw> Draws { get; }
    public Bounds Bounds { get; }
    public PointLight? Light { get; }
    public int TriangleCount { get; }

    public GpuModel(GpuDevice device, Model model)
    {
        this.device = device;
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        var draws = new List<Draw>();
        foreach (var part in model.Parts)
        {
            var mesh = Mesher.Build(part.Shape, part.Cell);
            if (mesh.TriangleCount == 0) continue;
            draws.Add(new(part.Material, (uint)indices.Count, (uint)mesh.Indices.Length, vertices.Count));
            vertices.AddRange(mesh.Vertices);
            indices.AddRange(mesh.Indices);
        }
        if (draws.Count == 0) throw new InvalidOperationException($"model '{model.Name}' has no visible surface");

        Draws = draws;
        Light = model.Light;
        TriangleCount = indices.Count / 3;
        Bounds = model.Parts.Select(p => p.Shape.Bounds).Where(b => !b.IsEmpty).Aggregate((a, b) => a.Union(b));
        Vertices = device.Upload<Vertex>([.. vertices], SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX);
        Indices = device.Upload<uint>([.. indices], SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX);
    }

    public void Dispose()
    {
        SDL_ReleaseGPUBuffer(device.Handle, Vertices);
        SDL_ReleaseGPUBuffer(device.Handle, Indices);
    }
}

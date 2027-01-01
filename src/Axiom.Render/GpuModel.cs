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

    /// <summary>One window. Panes are drawn one by one, because glass must be drawn from back to front.</summary>
    internal readonly record struct Pane(Material Material, uint FirstIndex, uint IndexCount, int VertexOffset, Vector3 Middle);

    private readonly GpuDevice device;
    internal SDL_GPUBuffer* Vertices { get; }
    internal SDL_GPUBuffer* Indices { get; }
    /// <summary>Where each vertex is on its picture. Only people have these.</summary>
    internal SDL_GPUBuffer* Places { get; }
    /// <summary>For each level of detail, the pieces to draw.</summary>
    internal IReadOnlyList<Piece[]> Levels { get; }
    /// <summary>For each level of detail, its windows.</summary>
    internal IReadOnlyList<Pane[]> Panes { get; }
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
    internal Vector2? Pit { get; }
    public IReadOnlyList<Vector3> Smokes { get; }
    public IReadOnlyList<Vector4> Fires { get; }
    internal bool Bends { get; }
    internal bool IsPlant { get; }
    /// <summary>Animals bend at their bones, and may have fur.</summary>
    internal bool IsBeast => Rig is not null;
    public Axiom.Core.Beasts.Rig? Rig { get; }
    /// <summary>See <see cref="ViewUniforms.Give"/>.</summary>
    internal float Give { get; }
    /// <summary>At the finest level.</summary>
    public int TriangleCount { get; }
    /// <summary>The same model with its lamps and candles out. It shares the memory of this one.</summary>
    public GpuModel Dark => dark ??= new(this);
    private GpuModel? dark;
    private readonly bool borrowed;

    private GpuModel(GpuModel lit)
    {
        (device, Panes, reach, leafy, borrowed) = (lit.device, lit.Panes, lit.reach, lit.leafy, true);
        Vertices = lit.Vertices;
        Indices = lit.Indices;
        Places = lit.Places;
        Levels = [.. lit.Levels.Select(l => l.Select(p => p with { Material = Out(p.Material) }).ToArray())];
        Visible = [.. lit.Levels.Select(_ => new List<Matrix4x4>())];
        Pit = lit.Pit;
        (Light, Bends, IsPlant, Rig, Smokes, Fires) = (null, lit.Bends, lit.IsPlant, lit.Rig, lit.Smokes, []);
        (Bounds, Give, Center, Radius, TriangleCount) = (lit.Bounds, lit.Give, lit.Center, lit.Radius, lit.TriangleCount);

        // Glass that glows is yellow. Without a flame behind it, it is gray.
        static Material Out(Material m) => m.Glow <= 0 || m.Kind is MaterialKind.Foliage or MaterialKind.Fur ? m
            : m with { Glow = 0, Color = m.Kind == MaterialKind.Glass ? Vector3.Lerp(m.Color, new(0.30f, 0.33f, 0.34f), 0.75f) : m.Color };
    }

    public GpuModel(GpuDevice device, BakedModel model)
    {
        this.device = device;
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        var places = new List<Vector2>();
        var levels = new List<Piece[]>();
        var panes = new List<Pane[]>();
        var windows = new Dictionary<Mesh, Pane[]>(ReferenceEqualityComparer.Instance);
        var stored = new Dictionary<Mesh, (uint Index, int Vertex)>(ReferenceEqualityComparer.Instance);
        foreach (var parts in model.Levels)
        {
            var pieces = new List<Piece>();
            var glass = new List<Pane>();
            foreach (var (material, mesh, covering) in parts)
            {
                if (material.Kind == MaterialKind.Pane)
                {
                    if (!windows.TryGetValue(mesh, out var known2)) windows[mesh] = known2 = Split(material, mesh, vertices, indices);
                    glass.AddRange(known2);
                    continue;
                }
                // Levels may share a mesh.
                bool known = stored.TryGetValue(mesh, out var at);
                if (!known) stored[mesh] = at = ((uint)indices.Count, vertices.Count);
                pieces.Add(new(material, at.Index, (uint)mesh.Indices.Length, at.Vertex,
                    covering is null ? 0 : (nint)device.PictureOf(covering.Picture)));
                if (known) continue;
                if (covering is not null) places.AddRange(covering.Places);
                vertices.AddRange(mesh.Vertices);
                indices.AddRange(mesh.Indices);
            }
            levels.Add([.. pieces]);
            panes.Add([.. glass]);
        }
        (Levels, Panes) = (levels, panes);
        Visible = [.. levels.Select(_ => new List<Matrix4x4>())];
        (Light, Bends, IsPlant, Rig, Smokes, Fires) = (model.Light, model.Bends, model.IsPlant, model.Rig, model.Smokes, model.Fires);
        (Bounds, Pit) = (model.Bounds, model.Pit);
        Give = model.IsPlant ? model.Blocks ? -1 : 1 : model.Blocks ? 0.3f : 1;
        (Center, Radius) = (Bounds.Center, Bounds.Size.Length() / 2);
        reach = model.Reach ?? (model.IsPlant
            ? [MathF.Max(6, Radius * 1.5f), MathF.Max(17, Radius * 5), MathF.Max(40, Radius * 15)]
            // Houses are made of large plain parts, which can be simpler sooner than small things with many edges.
            : Radius > 4 ? [Radius * 4.5f, Radius * 15] : [MathF.Max(12, Radius * 9), MathF.Max(35, Radius * 34)]);
        leafy = model.Levels[0].All(p => p.Material.Kind is MaterialKind.Foliage or MaterialKind.Petal or MaterialKind.Bark);
        TriangleCount = model.Levels[0].Sum(p => p.Mesh.TriangleCount);
        Vertices = device.Upload<Vertex>([.. vertices], SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX);
        if (places.Count > 0) Places = device.Upload<Vector2>([.. places], SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX);
        Indices = device.Upload<uint>([.. indices], SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX);
    }

    private Vertex[]? fresh;
    private SDL_GPUTransferBuffer* transfer;

    /// <summary>Moves the vertices of a model that has one mesh, from the next picture on.</summary>
    internal void Reshape(Vertex[] vertices) => fresh = vertices;

    /// <summary>Copies new vertices to the graphics card. Must be called outside a render pass.</summary>
    internal void Refresh(SDL_GPUCommandBuffer* commands)
    {
        if (fresh is null) return;
        int size = fresh.Length * sizeof(Vertex);
        if (transfer == null) transfer = device.CreateTransfer(size, SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD);
        var mapped = (void*)SDL_MapGPUTransferBuffer(device.Handle, transfer, true);
        GpuDevice.Check(mapped != null);
        fresh.CopyTo(new Span<Vertex>(mapped, fresh.Length));
        SDL_UnmapGPUTransferBuffer(device.Handle, transfer);
        var pass = SDL_BeginGPUCopyPass(commands);
        var from = new SDL_GPUTransferBufferLocation { transfer_buffer = transfer };
        var to = new SDL_GPUBufferRegion { buffer = Vertices, size = (uint)size };
        SDL_UploadToGPUBuffer(pass, &from, &to, true);
        SDL_EndGPUCopyPass(pass);
        fresh = null;
    }

    /// <summary>Stores a mesh so that the triangles of each connected piece follow each other.</summary>
    private static Pane[] Split(Material material, Mesh mesh, List<Vertex> vertices, List<uint> indices)
    {
        var root = Enumerable.Range(0, mesh.Vertices.Length).ToArray();
        int Root(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
        for (int i = 0; i < mesh.Indices.Length; i++) root[Root((int)mesh.Indices[i])] = Root((int)mesh.Indices[i - i % 3]);
        int start = vertices.Count;
        vertices.AddRange(mesh.Vertices);
        var panes = new List<Pane>();
        foreach (var piece in Enumerable.Range(0, mesh.TriangleCount).GroupBy(t => Root((int)mesh.Indices[t * 3])))
        {
            uint first = (uint)indices.Count;
            foreach (int t in piece) indices.AddRange(mesh.Indices.AsSpan(t * 3, 3));
            var middle = piece.Aggregate(Vector3.Zero, (sum, t) => sum + mesh.Vertices[mesh.Indices[t * 3]].Position) / piece.Count();
            panes.Add(new(material, first, (uint)indices.Count - first, start, middle));
        }
        return [.. panes];
    }

    /// <summary>Shadow is the number of the shadow map, or -1 for what the player sees.</summary>
    internal int LevelAt(float distance, int shadow)
    {
        int level = 0;
        while (level < reach.Length && distance >= reach[level]) level++;
        // A house with flowers: thinner leaves already in the nearest map, and simpler walls in the next ones.
        int coarser = Levels.Count > 3 || Radius > 4 && Levels.Count > 2 && !leafy && !IsBeast ? shadow + 1 : level == 0 && shadow == 1 && leafy ? 1 : Math.Max(shadow - 1, 0);
        return Math.Min(level + coarser, Levels.Count - 1);
    }

    public void Dispose()
    {
        if (borrowed) return;
        if (transfer != null) SDL_ReleaseGPUTransferBuffer(device.Handle, transfer);
        SDL_ReleaseGPUBuffer(device.Handle, Vertices);
        SDL_ReleaseGPUBuffer(device.Handle, Indices);
        if (Places != null) SDL_ReleaseGPUBuffer(device.Handle, Places);
    }
}

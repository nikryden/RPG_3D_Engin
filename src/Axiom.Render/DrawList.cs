using System.Numerics;
using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>
/// Sorts what each view can see into batches, one per model and level of detail,
/// and sends all positions to the graphics card in one go.
/// </summary>
internal sealed unsafe class DrawList(GpuDevice device) : IDisposable
{
    internal readonly record struct Batch(GpuModel Model, int Level, uint First, uint Count);

    private readonly List<Batch> batches = [];
    private readonly List<int> viewStarts = [];
    private readonly List<GpuModel> touched = [];
    private Matrix4x4[] places = new Matrix4x4[1024];
    private int used;
    /// <summary>For each thing in the scene 0, or 1 + the number of the house it stands in.</summary>
    private byte[] insides = [];
    private uint capacity;
    private SDL_GPUBuffer* buffer;
    private SDL_GPUTransferBuffer* transfer;

    public SDL_GPUBuffer* Buffer => buffer;
    public long Triangles { get; set; }

    /// <summary>Poses come first in the buffer.</summary>
    public void Begin(Scene scene)
    {
        batches.Clear();
        viewStarts.Clear();
        (used, Triangles) = (scene.Bones.Count, 0);
        if (used > places.Length) Array.Resize(ref places, used * 2);
        scene.Bones.CopyTo(places);
        if (insides.Length < scene.Items.Count) insides = new byte[scene.Items.Count * 2];
        for (int i = 0; i < scene.Items.Count; i++)
        {
            var (model, world) = scene.Items[i];
            // Houses themselves are larger than any furniture.
            insides[i] = (byte)(model.Radius < 2 ? scene.Rooms.FindIndex(r => r.Holds(Vector3.Transform(model.Center, world))) + 1 : 0);
        }
    }

    /// <summary>Finds what one view sees. Shadows of furniture count only in the house where the player is, and shadows of a lamp indoors only for that furniture and the house. Returns the number to pass to <see cref="Batches"/>.</summary>
    public int AddView(Scene scene, in Matrix4x4 view, Vector3 eye, bool openNear, float smallest, int shadow = -1, int home = 0, bool indoors = false)
    {
        Span<Vector4> planes = stackalloc Vector4[6];
        Views.Planes(view, openNear, planes);
        for (int i = 0; i < scene.Items.Count; i++)
        {
            var (model, world) = scene.Items[i];
            if (shadow >= 0 && (insides[i] > 0 ? insides[i] != home : indoors && model.Radius < 2)) continue;
            if (shadow >= 0 && model.IsBeast && world.M34 > 0) continue; // the skin alone casts the shadow of the fur
            var center = Vector3.Transform(model.Center, world);
            float radius = model.Radius * new Vector3(world.M11, world.M12, world.M13).Length();
            if (radius < smallest || !Views.Sees(planes, center, radius)) continue;
            // Detail depends on the player's eye in every view, so shadows match what is drawn.
            float distance = MathF.Max(Vector3.Distance(center, eye) - radius, 0);
            if (radius < distance * 0.0015f) continue;
            var visible = model.Visible;
            if (Array.TrueForAll(visible, v => v.Count == 0)) touched.Add(model);
            visible[model.LevelAt(distance, shadow)].Add(world);
        }

        return Close();
    }

    /// <summary>Finds what keeps rain from the ground, and the ground and the water themselves. Rain falls through leaves, and people do not stand still.</summary>
    public int AddFromAbove(Scene scene, in Matrix4x4 view, Vector3 eye)
    {
        Span<Vector4> planes = stackalloc Vector4[6];
        Views.Planes(view, true, planes);
        void Add(GpuModel model, in Matrix4x4 world, ReadOnlySpan<Vector4> planes)
        {
            var center = Vector3.Transform(model.Center, world);
            if (model.Bends || model.IsBeast || model.IsPlant || !Views.Sees(planes, center, model.Radius * new Vector3(world.M11, world.M12, world.M13).Length())) return;
            if (Array.TrueForAll(model.Visible, v => v.Count == 0)) touched.Add(model);
            model.Visible[model.LevelAt(MathF.Max(Vector3.Distance(center, eye) - model.Radius, 0), 0)].Add(world);
        }
        foreach (var (model, world) in scene.Items) Add(model, world, planes);
        foreach (var model in scene.Water) Add(model, Matrix4x4.Identity, planes);
        return Close();
    }

    /// <summary>Turns what the last view sees into batches. Returns its number.</summary>
    private int Close()
    {
        viewStarts.Add(batches.Count);
        foreach (var model in touched)
            for (int level = 0; level < model.Visible.Length; level++)
            {
                var visible = model.Visible[level];
                if (visible.Count == 0) continue;
                if (used + visible.Count > places.Length) Array.Resize(ref places, Math.Max(places.Length * 2, used + visible.Count));
                visible.CopyTo(places, used);
                batches.Add(new(model, level, (uint)used, (uint)visible.Count));
                foreach (var piece in model.Levels[level]) Triangles += piece.IndexCount / 3 * visible.Count;
                used += visible.Count;
                visible.Clear();
            }
        touched.Clear();
        return viewStarts.Count - 1;
    }

    public ReadOnlySpan<Batch> Batches(int view)
    {
        int end = view + 1 < viewStarts.Count ? viewStarts[view + 1] : batches.Count;
        return CollectionsMarshal.AsSpan(batches)[viewStarts[view]..end];
    }

    public Matrix4x4 PlaceAt(uint number) => places[number];

    public void Upload(SDL_GPUCommandBuffer* commands)
    {
        uint size = (uint)(Math.Max(used, 1) * sizeof(Matrix4x4));
        if (size > capacity)
        {
            Release();
            capacity = Math.Max(size * 2, 64 * 1024);
            var info = new SDL_GPUBufferCreateInfo { size = capacity, usage = SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ };
            buffer = SDL_CreateGPUBuffer(device.Handle, &info);
            GpuDevice.Check(buffer != null);
            transfer = device.CreateTransfer((int)capacity, SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD);
        }
        // "Cycle" gives us fresh memory while the card still reads the last frame.
        var mapped = (void*)SDL_MapGPUTransferBuffer(device.Handle, transfer, true);
        GpuDevice.Check(mapped != null);
        places.AsSpan(0, used).CopyTo(new(mapped, used));
        SDL_UnmapGPUTransferBuffer(device.Handle, transfer);
        var pass = SDL_BeginGPUCopyPass(commands);
        var from = new SDL_GPUTransferBufferLocation { transfer_buffer = transfer };
        var to = new SDL_GPUBufferRegion { buffer = buffer, size = size };
        SDL_UploadToGPUBuffer(pass, &from, &to, true);
        SDL_EndGPUCopyPass(pass);
    }

    private void Release()
    {
        if (buffer == null) return;
        SDL_ReleaseGPUBuffer(device.Handle, buffer);
        SDL_ReleaseGPUTransferBuffer(device.Handle, transfer);
    }

    public void Dispose() => Release();
}

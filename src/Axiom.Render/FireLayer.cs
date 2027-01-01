using System.Numerics;
using Axiom.Core.World;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>
/// Keeps the gas of a burning fire (<see cref="Blaze"/>) on the graphics card, where flames.hlsl looks through it. All
/// fires show the same one, each turned another way. It is worked out beside the game, and only while a fire is near.
/// </summary>
internal sealed unsafe class FireLayer : IDisposable
{
    /// <summary>Thinner ones are candles, and far ones a few dots: both are drawn without it.</summary>
    public const float Thinnest = 0.05f;
    private const float Furthest = 45;
    private const int Bytes = Blaze.Wide * Blaze.Wide * Blaze.High;

    private readonly GpuDevice device;
    private readonly SDL_GPUTexture* texture;
    private readonly SDL_GPUTransferBuffer* transfer;
    private readonly Blaze blaze = new();
    private Task? work;
    private float shown;
    private bool ready;

    /// <summary>How bright the fires are right now, where 1 is usual.</summary>
    public float Glow { get; private set; } = 1;
    /// <summary>The color of that light, in kelvin.</summary>
    public float Kelvin { get; private set; } = 1900;
    private Vector3 shift;

    /// <summary>Every fire shows the same gas turned by another angle.</summary>
    public static float TurnOf(Vector4 fire) => fire.X * 3.7f + fire.Z * 1.9f;

    /// <summary>How far the light of a fire has moved from its usual place, in meters.</summary>
    public Vector3 ShiftOf(Vector4 fire, Vector3 air)
    {
        var (sin, cos) = MathF.SinCos(TurnOf(fire));
        var blown = new Vector3(air.X, 0, air.Z) * (0.9f / (air.Length() + 4));
        return (new Vector3(shift.X * cos + shift.Z * sin, shift.Y, shift.Z * cos - shift.X * sin) * 1.6f + blown) * fire.W;
    }

    public FireLayer(GpuDevice device)
    {
        this.device = device;
        var info = new SDL_GPUTextureCreateInfo
        {
            type = SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_3D,
            format = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8_UNORM,
            usage = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
            width = Blaze.Wide,
            height = Blaze.Wide,
            layer_count_or_depth = Blaze.High,
            num_levels = 1,
        };
        texture = SDL_CreateGPUTexture(device.Handle, &info);
        GpuDevice.Check(texture != null);
        transfer = device.CreateTransfer(Bytes, SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD);
    }

    public SDL_GPUTextureSamplerBinding Binding(SDL_GPUSampler* sampler) => new() { texture = texture, sampler = sampler };

    /// <summary>Shows what is worked out, and goes on with the next moment. Must be called outside a render pass.</summary>
    public void Prepare(SDL_GPUCommandBuffer* commands, Scene scene, Vector3 eye, bool still)
    {
        var large = scene.Fires.Where(f => f.W >= Thinnest && Vector3.DistanceSquared(f.AsVector3(), eye) < Furthest * Furthest).ToList();
        if (large.Count == 0) return;
        // The nearest fire decides how rough the gas is.
        var nearest = scene.Air(large.MinBy(f => Vector3.DistanceSquared(f.AsVector3(), eye)).AsVector3());
        // A single picture waits for the gas, and shows a fire that has burned for a while.
        if (still)
        {
            work?.Wait();
            blaze.Rough = MathF.Min(nearest.Length() / 7, 1);
            int steps = ready ? 4 : 200 + (int)(scene.Time * 7) % 120;
            for (int i = 0; i < steps; i++) blaze.Advance();
        }
        else if (work is { IsCompleted: false }) return;
        if (work is { IsFaulted: true }) throw work.Exception!;
        if (still || work is not null || !ready) Send(commands);
        ready = true;
        (Glow, Kelvin, shift) = (blaze.Glow, blaze.Kelvin, blaze.Shift);
        blaze.Rough = MathF.Min(nearest.Length() / 7, 1);
        // After a pause it goes on where it was. When the computer cannot keep up, the fire burns slower.
        int next = Math.Clamp((int)((scene.Time - shown) / Blaze.Step), 0, 3);
        if (next == 3 || scene.Time < shown) shown = scene.Time; else shown += next * Blaze.Step;
        work = next == 0 ? null : Task.Run(() => { for (int i = 0; i < next; i++) blaze.Advance(); });
    }

    private void Send(SDL_GPUCommandBuffer* commands)
    {
        var mapped = (byte*)SDL_MapGPUTransferBuffer(device.Handle, transfer, true);
        GpuDevice.Check(mapped != null);
        var heat = blaze.Heat;
        for (int i = 0; i < Bytes; i++) mapped[i] = (byte)(Math.Clamp(heat[i], 0, 1) * 255 + 0.5f);
        SDL_UnmapGPUTransferBuffer(device.Handle, transfer);
        var pass = SDL_BeginGPUCopyPass(commands);
        var from = new SDL_GPUTextureTransferInfo { transfer_buffer = transfer, pixels_per_row = Blaze.Wide, rows_per_layer = Blaze.Wide };
        var to = new SDL_GPUTextureRegion { texture = texture, w = Blaze.Wide, h = Blaze.Wide, d = Blaze.High };
        SDL_UploadToGPUTexture(pass, &from, &to, true);
        SDL_EndGPUCopyPass(pass);
    }

    public void Dispose()
    {
        try { work?.Wait(); } catch (AggregateException) { }
        SDL_ReleaseGPUTexture(device.Handle, texture);
        SDL_ReleaseGPUTransferBuffer(device.Handle, transfer);
    }
}

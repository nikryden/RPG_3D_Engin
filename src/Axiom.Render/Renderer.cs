using System.Numerics;
using System.Runtime.InteropServices;
using Axiom.Core;
using Axiom.Core.Imaging;
using Axiom.Core.Sdf;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>Draws a scene into an off-screen picture, which is then shown in a window or saved.</summary>
public sealed unsafe class Renderer : IDisposable
{
    private const SDL_GPUTextureUsageFlags ColorTarget = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET;
    private const SDL_GPUTextureUsageFlags DepthTarget = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET;
    private const SDL_GPUTextureUsageFlags Readable = SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER;
    private const int MostDrops = 16_000, MostSplashes = 2_600;
    private const SDL_GPUSampleCount Single = SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1;

    private readonly GpuDevice device;
    private readonly Pipelines pipelines;
    private readonly DrawList list;
    private readonly GrassLayer grass;
    private readonly TraceLayer traces;
    private readonly FireLayer fires;
    private readonly WaterLayer water;
    private readonly GlassLayer glass;
    private readonly Lens lens;
    private readonly FromAbove above = new();
    private bool still; // for a single picture everything has to be of this moment
    private readonly SDL_GPUTexture* sunMaps, lampMaps;
    private SDL_GPUTexture* multisampled, nearness, depth;
    private SDL_GPUTexture* behind, behindNearness; // the world without water, which the water shows and mirrors
    private SDL_GPUTexture* light; // the finished world, before the lens makes a picture of it
    internal SDL_GPUTexture* Picture { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    /// <summary>Drawn in the last frame, shadows included.</summary>
    public long Triangles => list.Triangles;

    /// <summary>Panels and text drawn over the picture, if any.</summary>
    public Gui? Gui { get; set; }

    /// <summary>Shown behind models when there is no sky.</summary>
    public Vector3 Background { get; set; } = new(0.075f, 0.09f, 0.13f);

    public Renderer(GpuDevice device)
    {
        this.device = device;
        pipelines = new(device);
        list = new(device);
        grass = new(device, pipelines);
        traces = new(device);
        fires = new(device);
        water = new(pipelines, fires);
        glass = new(pipelines, water);
        lens = new(device, pipelines);
        sunMaps = CreateTexture(Pipelines.DepthFormat, DepthTarget | Readable, Single, Views.SunMapSize, Views.SunMapSize, 4);
        lampMaps = CreateTexture(Pipelines.DepthFormat, DepthTarget | Readable, Single, Views.LampMapSize, Views.LampMapSize, 6);
    }

    public void Resize(int width, int height)
    {
        if (width == Width && height == Height) return;
        ReleaseTargets();
        (Width, Height) = (width, height);
        multisampled = CreateTexture(Pipelines.LightFormat, ColorTarget, Pipelines.Samples, width, height);
        nearness = CreateTexture(Pipelines.NearnessFormat, ColorTarget, Pipelines.Samples, width, height);
        depth = CreateTexture(Pipelines.DepthFormat, DepthTarget, Pipelines.Samples, width, height);
        light = CreateTexture(Pipelines.LightFormat, ColorTarget | Readable, Single, width, height);
        behind = CreateTexture(Pipelines.LightFormat, ColorTarget | Readable, Single, width, height);
        behindNearness = CreateTexture(Pipelines.NearnessFormat, ColorTarget | Readable, Single, width, height);
        Picture = CreateTexture(Pipelines.ColorFormat, ColorTarget | Readable, Single, width, height);
        lens.Resize(width, height, (w, h) => (nint)CreateTexture(Pipelines.LightFormat, ColorTarget | Readable, Single, w, h));
    }

    /// <summary>Renders one picture and copies it back from the graphics card.</summary>
    public Image Capture(Scene scene, OrbitCamera camera, int width, int height)
    {
        Resize(width, height);
        var commands = SDL_AcquireGPUCommandBuffer(device.Handle);
        GpuDevice.Check(commands != null);
        still = true;
        Draw(commands, scene, camera);
        still = false;

        int size = width * height * 4;
        var transfer = device.CreateTransfer(size, SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD);
        var pass = SDL_BeginGPUCopyPass(commands);
        var from = new SDL_GPUTextureRegion { texture = Picture, w = (uint)width, h = (uint)height, d = 1 };
        var to = new SDL_GPUTextureTransferInfo { transfer_buffer = transfer };
        SDL_DownloadFromGPUTexture(pass, &from, &to);
        SDL_EndGPUCopyPass(pass);

        var fence = SDL_SubmitGPUCommandBufferAndAcquireFence(commands);
        GpuDevice.Check(fence != null);
        GpuDevice.Check(SDL_WaitForGPUFences(device.Handle, true, &fence, 1));
        SDL_ReleaseGPUFence(device.Handle, fence);

        var pixels = new byte[size];
        var mapped = (void*)SDL_MapGPUTransferBuffer(device.Handle, transfer, false);
        GpuDevice.Check(mapped != null);
        new ReadOnlySpan<byte>(mapped, size).CopyTo(pixels);
        SDL_UnmapGPUTransferBuffer(device.Handle, transfer);
        SDL_ReleaseGPUTransferBuffer(device.Handle, transfer);
        return new(width, height, pixels);
    }

    internal void Draw(SDL_GPUCommandBuffer* commands, Scene scene, OrbitCamera camera)
    {
        var eye = camera.Position;
        fires.Prepare(commands, scene, eye, still);
        foreach (var (model, _) in scene.Items) model.Refresh(commands);
        var frame = Views.Describe(scene, camera, fires);
        var view = camera.ViewProjection((float)Width / Height);
        bool lamp = frame.LampPosition.W > 0;

        list.Begin(scene);
        int main = list.AddView(scene, view, eye, openNear: false, smallest: 0);
        // Views are numbered in order: the camera, 3 for the sun, then 6 for the lamp.
        int home = scene.Rooms.FindIndex(r => r.Holds(camera.Target)) + 1;
        for (int i = 0; i < 3; i++) list.AddView(scene, frame.SunMaps[i], eye, openNear: true, smallest: frame.ShadowTexel[i] * 2, shadow: i, home);
        for (int i = 0; lamp && i < 6; i++) list.AddView(scene, frame.LampMaps[i], eye, openNear: false, smallest: 0.05f, shadow: 1, home, indoors: frame.LampPosition.W > 1);
        int roofs = above.Update(scene, camera, still) ? list.AddFromAbove(scene, above.View, eye) : -1;
        frame.Above = above.Place;
        list.Upload(commands);
        grass.Prepare(commands, scene.Grass);
        traces.Prepare(commands, scene.Traces);
        var pushes = PushUniforms.Of(scene, eye);
        SDL_PushGPUVertexUniformData(commands, 1, (nint)(&pushes), (uint)sizeof(PushUniforms));

        for (int i = 0; i < 3; i++) DrawShadows(commands, sunMaps, i, Views.Uniforms(scene, eye, frame.SunMaps[i]), main + 1 + i);
        for (int i = 0; lamp && i < 6; i++) DrawShadows(commands, lampMaps, i, Views.Uniforms(scene, eye, frame.LampMaps[i]), main + 4 + i);
        if (roofs >= 0) DrawShadows(commands, sunMaps, FromAbove.Layer, Views.Uniforms(scene, eye, above.View), roofs);
        var (right, up, forward) = camera.Rays((float)Width / Height);
        var seen = Views.Uniforms(scene, eye, view) with { RayRight = new(right, 0), RayUp = new(up, 0), RayForward = new(forward, 0), Above = above.Place };
        DrawWorld(commands, scene, frame, seen, main);
        lens.Draw(commands, light, behindNearness, Picture, sunMaps, lampMaps, frame, seen);
        Gui?.Draw(commands, Picture, Width, Height);
    }

    private void DrawShadows(SDL_GPUCommandBuffer* commands, SDL_GPUTexture* map, int layer, in ViewUniforms view, int number)
    {
        var target = new SDL_GPUDepthStencilTargetInfo
        {
            texture = map,
            layer = (byte)layer,
            clear_depth = 1,
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
            stencil_load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
            stencil_store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
        };
        var pass = SDL_BeginGPURenderPass(commands, null, 0, &target);
        DrawBatches(commands, pass, view, number, shadows: true);
        SDL_EndGPURenderPass(pass);
    }

    private void DrawWorld(SDL_GPUCommandBuffer* commands, Scene scene, FrameUniforms frame, ViewUniforms view, int number)
    {
        // First everything solid. Water and rain come in a second pass, because water needs a finished picture to bend.
        bool wet = water.Prepare(scene, view.ViewProjection), windows = glass.Prepare(scene, list, number, view.Eye.AsVector3()), more = wet || windows || scene.Smokes.Count > 0;
        float falling = MathF.Max(scene.Weather.Rain, scene.Weather.Snowfall);
        var empty = Vector3.Zero;
        if (!scene.Sky) empty = new(MathF.Pow(Background.X, 2.2f), MathF.Pow(Background.Y, 2.2f), MathF.Pow(Background.Z, 2.2f));
        var colors = stackalloc SDL_GPUColorTargetInfo[2];
        colors[0] = new()
        {
            texture = multisampled,
            resolve_texture = more ? behind : light,
            clear_color = new() { r = empty.X, g = empty.Y, b = empty.Z, a = 1 },
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            store_op = more || falling > 0 ? SDL_GPUStoreOp.SDL_GPU_STOREOP_RESOLVE_AND_STORE : SDL_GPUStoreOp.SDL_GPU_STOREOP_RESOLVE,
            cycle = true,
            cycle_resolve_texture = true,
        };
        colors[1] = new()
        {
            texture = nearness,
            resolve_texture = behindNearness,
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_RESOLVE,
            cycle = true,
            cycle_resolve_texture = true,
        };
        var depthTarget = new SDL_GPUDepthStencilTargetInfo
        {
            texture = depth,
            clear_depth = 1,
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
            stencil_load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
            stencil_store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
            cycle = true,
        };
        var pass = SDL_BeginGPURenderPass(commands, colors, 2, &depthTarget);
        SDL_PushGPUFragmentUniformData(commands, 0, (nint)(&frame), (uint)sizeof(FrameUniforms));
        var maps = stackalloc SDL_GPUTextureSamplerBinding[3];
        maps[0] = new() { texture = sunMaps, sampler = pipelines.ShadowSampler };
        maps[1] = new() { texture = lampMaps, sampler = pipelines.ShadowSampler };
        maps[2] = traces.Binding(pipelines.PictureSampler);
        SDL_BindGPUFragmentSamplers(pass, 0, maps, 3);
        DrawBatches(commands, pass, view, number, shadows: false);
        SDL_BindGPUGraphicsPipeline(pass, pipelines.Grass);
        list.Triangles += grass.Draw(commands, pass, scene, view);

        if (scene.Sky)
        {
            SDL_BindGPUGraphicsPipeline(pass, pipelines.Sky);
            SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
            SDL_DrawGPUPrimitives(pass, 3, 1, 0, 0);
        }
        SDL_EndGPURenderPass(pass);
        if (!more && falling <= 0) return;

        colors[0].resolve_texture = light;
        (colors[0].load_op, colors[0].store_op, colors[0].cycle) = (SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD, SDL_GPUStoreOp.SDL_GPU_STOREOP_RESOLVE, false);
        (depthTarget.load_op, depthTarget.store_op, depthTarget.cycle) = (SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD, SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE, false);
        pass = SDL_BeginGPURenderPass(commands, colors, 1, &depthTarget);
        SDL_BindGPUFragmentSamplers(pass, 0, maps, 2);
        if (more) list.Triangles += water.Draw(commands, pass, scene, view, Width, Height, behind, behindNearness);
        if (windows) glass.Draw(commands, pass, view, list.Buffer, maps, behind, behindNearness);
        if (more) water.Bind(pass, behind, behindNearness);
        if (more) water.DrawMist(commands, pass, scene, view);
        if (falling > 0)
        {
            var fromAbove = new SDL_GPUTextureSamplerBinding { texture = sunMaps, sampler = pipelines.ExactSampler };
            SDL_BindGPUFragmentSamplers(pass, 0, maps, 2);
            SDL_BindGPUVertexSamplers(pass, 0, &fromAbove, 1);
            SDL_BindGPUGraphicsPipeline(pass, pipelines.Drops);
            SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
            SDL_DrawGPUPrimitives(pass, 6, (uint)(falling * MostDrops), 0, 0);
            SDL_BindGPUGraphicsPipeline(pass, pipelines.Splashes);
            SDL_DrawGPUPrimitives(pass, 6, (uint)(scene.Weather.Rain * MostSplashes), 0, 0);
        }
        SDL_EndGPURenderPass(pass);
    }

    private void DrawBatches(SDL_GPUCommandBuffer* commands, SDL_GPURenderPass* pass, ViewUniforms view, int number, bool shadows)
    {
        var places = list.Buffer;
        var vertices = stackalloc SDL_GPUBufferBinding[2];
        SDL_GPUGraphicsPipeline* bound = null;
        foreach (var (model, level, first, count) in list.Batches(number))
        {
            (view.FirstInstance, view.Give, view.Sheds) = (first, level < 2 ? model.Give : 0, 0);
            SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
            vertices[0].buffer = model.Vertices;
            vertices[1].buffer = model.Places;
            var indices = new SDL_GPUBufferBinding { buffer = model.Indices };
            SDL_BindGPUVertexBuffers(pass, 0, vertices, model.Bends ? 2u : 1);
            SDL_BindGPUIndexBuffer(pass, &indices, SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_32BIT);
            foreach (var piece in model.Levels[level])
            {
                var m = piece.Material;
                bool straw = m.Kind == MaterialKind.Foliage && m.Leaf == LeafShape.Straw;
                if (shadows && (straw || m.Kind == MaterialKind.Glass)) continue; // light shines through
                bool plant = m.Kind is MaterialKind.Bark or MaterialKind.Foliage or MaterialKind.Petal;
                var wanted = model.Bends ? shadows ? pipelines.PersonShadow : pipelines.Person
                    : model.IsBeast ? shadows ? pipelines.BeastShadow : pipelines.Beast
                    : shadows ? plant ? pipelines.PlantShadow : pipelines.Shadow : plant ? (level == 0 || straw) && m.Kind == MaterialKind.Foliage && m.Leaf != LeafShape.Needle ? pipelines.Leaf : pipelines.Plant : pipelines.Surface;
                if (wanted != bound)
                {
                    SDL_BindGPUGraphicsPipeline(pass, bound = wanted);
                    SDL_BindGPUVertexStorageBuffers(pass, 0, &places, 1);
                }
                float sheds = m.Sheds ? 1 : m.Kind == MaterialKind.Petal ? 2 + m.Ripens : 0;
                if (sheds != view.Sheds)
                {
                    view.Sheds = sheds;
                    SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
                }
                if (!shadows)
                {
                    if (model.Bends)
                    {
                        var picture = new SDL_GPUTextureSamplerBinding { texture = (SDL_GPUTexture*)piece.Picture, sampler = pipelines.PictureSampler };
                        SDL_BindGPUFragmentSamplers(pass, 3, &picture, 1);
                    }
                    var surface = SurfaceUniforms.Of(m);
                    SDL_PushGPUFragmentUniformData(commands, 1, (nint)(&surface), (uint)sizeof(SurfaceUniforms));
                }
                // Also for people: without it their hair neither swings nor lies on the head.
                if (model.IsBeast || model.Bends)
                {
                    view.Fur = m.Kind == MaterialKind.Fur ? m.Glow : m.Kind == MaterialKind.Hair ? 1 : 0;
                    SDL_PushGPUVertexUniformData(commands, 0, (nint)(&view), (uint)sizeof(ViewUniforms));
                }
                SDL_DrawGPUIndexedPrimitives(pass, piece.IndexCount, count, piece.FirstIndex, piece.VertexOffset, 0);
            }
        }
    }

    private SDL_GPUTexture* CreateTexture(SDL_GPUTextureFormat format, SDL_GPUTextureUsageFlags usage,
        SDL_GPUSampleCount samples, int width, int height, int layers = 1)
    {
        var info = new SDL_GPUTextureCreateInfo
        {
            type = layers > 1 ? SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D_ARRAY : SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = format,
            usage = usage,
            width = (uint)width,
            height = (uint)height,
            layer_count_or_depth = (uint)layers,
            num_levels = 1,
            sample_count = samples,
        };
        var texture = SDL_CreateGPUTexture(device.Handle, &info);
        GpuDevice.Check(texture != null);
        return texture;
    }

    private void ReleaseTargets()
    {
        if (Picture == null) return;
        SDL_ReleaseGPUTexture(device.Handle, multisampled);
        SDL_ReleaseGPUTexture(device.Handle, nearness);
        SDL_ReleaseGPUTexture(device.Handle, depth);
        SDL_ReleaseGPUTexture(device.Handle, behind);
        SDL_ReleaseGPUTexture(device.Handle, light);
        SDL_ReleaseGPUTexture(device.Handle, behindNearness);
        SDL_ReleaseGPUTexture(device.Handle, Picture);
        Picture = null;
    }

    public void Dispose()
    {
        ReleaseTargets();
        SDL_ReleaseGPUTexture(device.Handle, sunMaps);
        SDL_ReleaseGPUTexture(device.Handle, lampMaps);
        list.Dispose();
        grass.Dispose();
        traces.Dispose();
        fires.Dispose();
        lens.Dispose();
        pipelines.Dispose();
    }
}

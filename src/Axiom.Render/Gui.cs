using System.Numerics;
using Axiom.Core.Imaging;
using ImGuiNET;
using SDL;
using Vortice.Dxc;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>
/// Shows Dear ImGui panels and text on top of the picture. Call <see cref="Begin"/>, then any
/// ImGui functions, then <see cref="End"/> before the frame is drawn.
/// </summary>
public sealed unsafe class Gui : IDisposable
{
    private readonly GpuDevice device;
    private readonly SDL_GPUGraphicsPipeline* pipeline;
    private readonly SDL_GPUSampler* sampler;
    private readonly SDL_GPUTexture* letters;
    private SDL_GPUBuffer* vertices, indices;
    private SDL_GPUTransferBuffer* transfer;
    private int vertexRoom, indexRoom;
    private bool ready;

    /// <summary>The mouse is over a panel, so the world should ignore it.</summary>
    public bool WantsMouse => ImGui.GetIO().WantCaptureMouse;
    public float Scale { get; }

    public Gui(GpuDevice device, float scale = 1)
    {
        (this.device, Scale) = (device, scale);
        ImGui.CreateContext();
        var io = ImGui.GetIO();
        io.NativePtr->IniFilename = null; // no settings file
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset;
        string font = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "segoeui.ttf");
        if (File.Exists(font)) io.Fonts.AddFontFromFileTTF(font, 17 * scale); else io.Fonts.AddFontDefault();
        SetStyle();

        io.Fonts.GetTexDataAsRGBA32(out nint pixels, out int width, out int height, out _);
        letters = device.CreatePicture(new ReadOnlySpan<byte>((void*)pixels, width * height * 4), width, height);
        io.Fonts.SetTexID((nint)letters);
        io.Fonts.ClearTexData();
        var info = new SDL_GPUSamplerCreateInfo
        {
            min_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            mag_filter = SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
        };
        sampler = SDL_CreateGPUSampler(device.Handle, &info);
        GpuDevice.Check(sampler != null);
        pipeline = CreatePipeline();
    }

    private void SetStyle()
    {
        ImGui.StyleColorsDark();
        var style = ImGui.GetStyle();
        (style.WindowRounding, style.FrameRounding, style.GrabRounding, style.WindowBorderSize) = (6, 4, 4, 0);
        style.ItemSpacing = new(8, 6);
        style.ScaleAllSizes(Scale);
        var colors = style.Colors;
        colors[(int)ImGuiCol.WindowBg] = new(0.08f, 0.09f, 0.11f, 0.92f);
        colors[(int)ImGuiCol.TitleBgActive] = new(0.16f, 0.30f, 0.32f, 1);
        colors[(int)ImGuiCol.Button] = colors[(int)ImGuiCol.FrameBg] = new(0.19f, 0.22f, 0.25f, 1);
        colors[(int)ImGuiCol.ButtonHovered] = colors[(int)ImGuiCol.FrameBgHovered] = new(0.25f, 0.42f, 0.44f, 1);
        colors[(int)ImGuiCol.ButtonActive] = colors[(int)ImGuiCol.FrameBgActive] = new(0.85f, 0.50f, 0.20f, 1);
        colors[(int)ImGuiCol.SliderGrab] = colors[(int)ImGuiCol.SliderGrabActive] = colors[(int)ImGuiCol.CheckMark] = new(0.95f, 0.62f, 0.28f, 1);
        colors[(int)ImGuiCol.Header] = colors[(int)ImGuiCol.HeaderHovered] = new(0.22f, 0.42f, 0.44f, 1);
    }

    public void Begin(int width, int height, float seconds, GameWindow? window = null)
    {
        var io = ImGui.GetIO();
        io.DisplaySize = new(Math.Max(width, 1), Math.Max(height, 1));
        io.DeltaTime = MathF.Max(seconds, 1e-4f);
        if (window is not null)
        {
            var mouse = window.Captured ? new(-float.MaxValue) : window.Mouse * io.DisplaySize;
            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, window.LeftDown && !window.Captured);
            io.AddMouseWheelEvent(0, window.Wheel);
            Type(io, window);
        }
        ImGui.NewFrame();
    }

    /// <summary>Gives text fields what is typed.</summary>
    private static void Type(ImGuiIOPtr io, GameWindow window)
    {
        window.Typing = io.WantTextInput;
        foreach (char c in window.Typed) io.AddInputCharacterUTF16(c);
        foreach (var (code, down) in window.Typeset)
            if (code switch
            {
                SDL_Scancode.SDL_SCANCODE_BACKSPACE => ImGuiKey.Backspace, SDL_Scancode.SDL_SCANCODE_DELETE => ImGuiKey.Delete,
                SDL_Scancode.SDL_SCANCODE_LEFT => ImGuiKey.LeftArrow, SDL_Scancode.SDL_SCANCODE_RIGHT => ImGuiKey.RightArrow,
                SDL_Scancode.SDL_SCANCODE_HOME => ImGuiKey.Home, SDL_Scancode.SDL_SCANCODE_END => ImGuiKey.End,
                SDL_Scancode.SDL_SCANCODE_RETURN => ImGuiKey.Enter, SDL_Scancode.SDL_SCANCODE_ESCAPE => ImGuiKey.Escape,
                _ => ImGuiKey.None,
            } is not ImGuiKey.None and var key) io.AddKeyEvent(key, down);
    }

    /// <summary>Makes a picture that can be shown with ImGui, until it is removed.</summary>
    public nint Add(Image image) => (nint)device.CreatePicture(image.Rgba, image.Width, image.Height);
    public void Remove(nint picture) => SDL_ReleaseGPUTexture(device.Handle, (SDL_GPUTexture*)picture);

    public void End()
    {
        ImGui.Render();
        ready = true;
    }

    internal void Draw(SDL_GPUCommandBuffer* commands, SDL_GPUTexture* picture, int width, int height)
    {
        if (!ready) return;
        var data = ImGui.GetDrawData();
        if (data.TotalVtxCount == 0) return;
        Upload(commands, data);

        var target = new SDL_GPUColorTargetInfo
        {
            texture = picture,
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
            store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
        };
        var pass = SDL_BeginGPURenderPass(commands, &target, 1, null);
        SDL_BindGPUGraphicsPipeline(pass, pipeline);
        var size = new Vector4(data.DisplaySize, 0, 0);
        SDL_PushGPUVertexUniformData(commands, 0, (nint)(&size), (uint)sizeof(Vector4));
        var vertexBinding = new SDL_GPUBufferBinding { buffer = vertices };
        var indexBinding = new SDL_GPUBufferBinding { buffer = indices };
        SDL_BindGPUVertexBuffers(pass, 0, &vertexBinding, 1);
        SDL_BindGPUIndexBuffer(pass, &indexBinding, SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_16BIT);

        uint firstIndex = 0;
        int firstVertex = 0;
        for (int i = 0; i < data.CmdListsCount; i++)
        {
            var list = data.CmdLists[i];
            for (int c = 0; c < list.CmdBuffer.Size; c++)
            {
                var command = list.CmdBuffer[c];
                var clip = command.ClipRect;
                int x = Math.Clamp((int)clip.X, 0, width), y = Math.Clamp((int)clip.Y, 0, height);
                var scissor = new SDL_Rect { x = x, y = y, w = Math.Clamp((int)clip.Z, x, width) - x, h = Math.Clamp((int)clip.W, y, height) - y };
                if (scissor.w == 0 || scissor.h == 0) continue;
                SDL_SetGPUScissor(pass, &scissor);
                var texture = new SDL_GPUTextureSamplerBinding { texture = (SDL_GPUTexture*)command.GetTexID(), sampler = sampler };
                SDL_BindGPUFragmentSamplers(pass, 0, &texture, 1);
                SDL_DrawGPUIndexedPrimitives(pass, command.ElemCount, 1, firstIndex + command.IdxOffset, firstVertex + (int)command.VtxOffset, 0);
            }
            firstIndex += (uint)list.IdxBuffer.Size;
            firstVertex += list.VtxBuffer.Size;
        }
        SDL_EndGPURenderPass(pass);
    }

    private void Upload(SDL_GPUCommandBuffer* commands, ImDrawDataPtr data)
    {
        int vertexSize = sizeof(ImDrawVert);
        if (data.TotalVtxCount > vertexRoom || data.TotalIdxCount > indexRoom)
        {
            ReleaseBuffers();
            (vertexRoom, indexRoom) = (data.TotalVtxCount * 2 + 4096, data.TotalIdxCount * 2 + 8192);
            vertices = CreateBuffer(vertexRoom * vertexSize, SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX);
            indices = CreateBuffer(indexRoom * sizeof(ushort), SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX);
            transfer = device.CreateTransfer(vertexRoom * vertexSize + indexRoom * sizeof(ushort), SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD);
        }
        int indexStart = data.TotalVtxCount * vertexSize;
        byte* mapped = (byte*)SDL_MapGPUTransferBuffer(device.Handle, transfer, true);
        GpuDevice.Check(mapped != null);
        byte* v = mapped, n = mapped + indexStart;
        for (int i = 0; i < data.CmdListsCount; i++)
        {
            var list = data.CmdLists[i];
            int vertexBytes = list.VtxBuffer.Size * vertexSize, indexBytes = list.IdxBuffer.Size * sizeof(ushort);
            Buffer.MemoryCopy((void*)list.VtxBuffer.Data, v, vertexBytes, vertexBytes);
            Buffer.MemoryCopy((void*)list.IdxBuffer.Data, n, indexBytes, indexBytes);
            v += vertexBytes;
            n += indexBytes;
        }
        SDL_UnmapGPUTransferBuffer(device.Handle, transfer);
        var pass = SDL_BeginGPUCopyPass(commands);
        var from = new SDL_GPUTransferBufferLocation { transfer_buffer = transfer };
        var to = new SDL_GPUBufferRegion { buffer = vertices, size = (uint)indexStart };
        SDL_UploadToGPUBuffer(pass, &from, &to, true);
        from.offset = (uint)indexStart;
        to = new() { buffer = indices, size = (uint)(data.TotalIdxCount * sizeof(ushort)) };
        SDL_UploadToGPUBuffer(pass, &from, &to, true);
        SDL_EndGPUCopyPass(pass);
    }

    private SDL_GPUBuffer* CreateBuffer(int size, SDL_GPUBufferUsageFlags usage)
    {
        var info = new SDL_GPUBufferCreateInfo { size = (uint)size, usage = usage };
        var buffer = SDL_CreateGPUBuffer(device.Handle, &info);
        GpuDevice.Check(buffer != null);
        return buffer;
    }

    private SDL_GPUGraphicsPipeline* CreatePipeline()
    {
        var vertex = ShaderCompiler.Create(device, DxcShaderStage.Vertex, "GuiVertex", ["gui.hlsl"], 1, 0, 0);
        var fragment = ShaderCompiler.Create(device, DxcShaderStage.Pixel, "GuiFragment", ["gui.hlsl"], 0, 1, 0);
        var layout = new SDL_GPUVertexBufferDescription { pitch = (uint)sizeof(ImDrawVert) };
        var two = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2;
        var attributes = stackalloc SDL_GPUVertexAttribute[3];
        attributes[0] = new() { location = 0, format = two, offset = 0 };
        attributes[1] = new() { location = 1, format = two, offset = 8 };
        attributes[2] = new() { location = 2, format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM, offset = 16 };
        var target = new SDL_GPUColorTargetDescription
        {
            format = Pipelines.ColorFormat,
            blend_state = new()
            {
                enable_blend = true,
                src_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_SRC_ALPHA,
                dst_color_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
                color_blend_op = SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
                src_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
                dst_alpha_blendfactor = SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
                alpha_blend_op = SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
            },
        };
        var info = new SDL_GPUGraphicsPipelineCreateInfo
        {
            vertex_shader = vertex,
            fragment_shader = fragment,
            vertex_input_state = new()
            {
                vertex_buffer_descriptions = &layout,
                num_vertex_buffers = 1,
                vertex_attributes = attributes,
                num_vertex_attributes = 3,
            },
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
            target_info = new() { color_target_descriptions = &target, num_color_targets = 1 },
        };
        var result = SDL_CreateGPUGraphicsPipeline(device.Handle, &info);
        GpuDevice.Check(result != null);
        SDL_ReleaseGPUShader(device.Handle, vertex);
        SDL_ReleaseGPUShader(device.Handle, fragment);
        return result;
    }

    private void ReleaseBuffers()
    {
        if (vertices == null) return;
        SDL_ReleaseGPUBuffer(device.Handle, vertices);
        SDL_ReleaseGPUBuffer(device.Handle, indices);
        SDL_ReleaseGPUTransferBuffer(device.Handle, transfer);
    }

    public void Dispose()
    {
        ReleaseBuffers();
        SDL_ReleaseGPUTexture(device.Handle, letters);
        SDL_ReleaseGPUSampler(device.Handle, sampler);
        SDL_ReleaseGPUGraphicsPipeline(device.Handle, pipeline);
        ImGui.DestroyContext();
    }
}

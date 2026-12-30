using Axiom.Core;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

/// <summary>A window with orbit controls: drag to turn, wheel to zoom, Esc to close.</summary>
public sealed unsafe class GameWindow : IDisposable
{
    private readonly GpuDevice device;
    private readonly SDL_Window* window;

    public GameWindow(GpuDevice device, string title, int width, int height, bool vsync = true)
    {
        this.device = device;
        window = SDL_CreateWindow(title, width, height,
            SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY);
        GpuDevice.Check(window != null);
        GpuDevice.Check(SDL_ClaimWindowForGPUDevice(device.Handle, window));
        var immediate = SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_IMMEDIATE;
        if (!vsync && SDL_WindowSupportsGPUPresentMode(device.Handle, window, immediate))
            GpuDevice.Check(SDL_SetGPUSwapchainParameters(device.Handle, window,
                SDL_GPUSwapchainComposition.SDL_GPU_SWAPCHAINCOMPOSITION_SDR, immediate));
    }

    public string Title { set => SDL_SetWindowTitle(window, value); }

    /// <summary>Handles input. Returns false when the window should close.</summary>
    public bool Update(OrbitCamera camera)
    {
        SDL_Event e;
        while (SDL_PollEvent(&e))
            switch (e.Type)
            {
                case SDL_EventType.SDL_EVENT_QUIT:
                case SDL_EventType.SDL_EVENT_KEY_DOWN when e.key.key == SDL_Keycode.SDLK_ESCAPE:
                    return false;
                case SDL_EventType.SDL_EVENT_MOUSE_MOTION when e.motion.state != 0:
                    camera.Yaw -= e.motion.xrel * 0.008f;
                    camera.Pitch += e.motion.yrel * 0.008f;
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                    camera.Distance *= MathF.Pow(0.88f, e.wheel.y);
                    break;
            }
        return true;
    }

    /// <summary>Draws and shows one frame. Returns false if the window is minimized.</summary>
    public bool Present(Renderer renderer, GpuModel model, OrbitCamera camera)
    {
        var commands = SDL_AcquireGPUCommandBuffer(device.Handle);
        GpuDevice.Check(commands != null);
        SDL_GPUTexture* screen;
        uint width, height;
        GpuDevice.Check(SDL_WaitAndAcquireGPUSwapchainTexture(commands, window, &screen, &width, &height));
        if (screen != null)
        {
            renderer.Resize((int)width, (int)height);
            renderer.Draw(commands, model, camera);
            var blit = new SDL_GPUBlitInfo
            {
                source = new() { texture = renderer.Picture, w = width, h = height },
                destination = new() { texture = screen, w = width, h = height },
                load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
                filter = SDL_GPUFilter.SDL_GPU_FILTER_NEAREST,
            };
            SDL_BlitGPUTexture(commands, &blit);
        }
        GpuDevice.Check(SDL_SubmitGPUCommandBuffer(commands));
        return screen != null;
    }

    public void Dispose()
    {
        SDL_WaitForGPUIdle(device.Handle);
        SDL_ReleaseWindowFromGPUDevice(device.Handle, window);
        SDL_DestroyWindow(window);
    }
}

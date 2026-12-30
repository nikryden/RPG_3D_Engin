using System.Numerics;
using Axiom.Core;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

public enum Key { Forward, Back, Left, Right, Run, Jump, Use, PassTime, Escape }

/// <summary>A window with keyboard and mouse. Clicking in it lets the mouse turn the camera; Esc lets go.</summary>
public sealed unsafe class GameWindow : IDisposable
{
    private static readonly (SDL_Scancode Code, Key Key)[] Keys =
    [
        (SDL_Scancode.SDL_SCANCODE_W, Key.Forward), (SDL_Scancode.SDL_SCANCODE_UP, Key.Forward),
        (SDL_Scancode.SDL_SCANCODE_S, Key.Back), (SDL_Scancode.SDL_SCANCODE_DOWN, Key.Back),
        (SDL_Scancode.SDL_SCANCODE_A, Key.Left), (SDL_Scancode.SDL_SCANCODE_LEFT, Key.Left),
        (SDL_Scancode.SDL_SCANCODE_D, Key.Right), (SDL_Scancode.SDL_SCANCODE_RIGHT, Key.Right),
        (SDL_Scancode.SDL_SCANCODE_LSHIFT, Key.Run), (SDL_Scancode.SDL_SCANCODE_SPACE, Key.Jump),
        (SDL_Scancode.SDL_SCANCODE_E, Key.Use), (SDL_Scancode.SDL_SCANCODE_T, Key.PassTime),
        (SDL_Scancode.SDL_SCANCODE_ESCAPE, Key.Escape),
    ];

    private readonly GpuDevice device;
    private readonly SDL_Window* window;
    private readonly HashSet<SDL_Scancode> down = [];
    private readonly HashSet<Key> pressed = [];

    /// <summary>The mouse controls the camera and is hidden.</summary>
    public bool Captured { get; private set; }
    /// <summary>Mouse movement since the last update, while captured.</summary>
    public Vector2 Look { get; private set; }
    public float Wheel { get; private set; }
    /// <summary>The left button was pressed while captured.</summary>
    public bool Clicked { get; private set; }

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

    public bool IsDown(Key key)
    {
        foreach (var (code, k) in Keys)
            if (k == key && down.Contains(code)) return true;
        return false;
    }

    /// <summary>True once for every press, not while the key is held.</summary>
    public bool WasPressed(Key key) => pressed.Contains(key);

    /// <summary>Reads input. Returns false when the window should close.</summary>
    public bool Update()
    {
        (Look, Wheel, Clicked) = (default, 0, false);
        pressed.Clear();
        SDL_Event e;
        while (SDL_PollEvent(&e))
            switch (e.Type)
            {
                case SDL_EventType.SDL_EVENT_QUIT: return false;
                case SDL_EventType.SDL_EVENT_KEY_DOWN when !e.key.repeat:
                    down.Add(e.key.scancode);
                    foreach (var (code, key) in Keys)
                        if (code == e.key.scancode) pressed.Add(key);
                    break;
                case SDL_EventType.SDL_EVENT_KEY_UP: down.Remove(e.key.scancode); break;
                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST: down.Clear(); Capture(false); break;
                case SDL_EventType.SDL_EVENT_MOUSE_MOTION when Captured: Look += new Vector2(e.motion.xrel, e.motion.yrel); break;
                case SDL_EventType.SDL_EVENT_MOUSE_WHEEL: Wheel += e.wheel.y; break;
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                    if (Captured) Clicked = true; else Capture(true);
                    break;
            }
        if (!WasPressed(Key.Escape)) return true;
        if (!Captured) return false;
        Capture(false);
        return true;
    }

    private void Capture(bool on)
    {
        Captured = on;
        SDL_SetWindowRelativeMouseMode(window, on);
    }

    /// <summary>Draws and shows one frame. Returns false if the window is minimized.</summary>
    public bool Present(Renderer renderer, Scene scene, OrbitCamera camera)
    {
        var commands = SDL_AcquireGPUCommandBuffer(device.Handle);
        GpuDevice.Check(commands != null);
        SDL_GPUTexture* screen;
        uint width, height;
        GpuDevice.Check(SDL_WaitAndAcquireGPUSwapchainTexture(commands, window, &screen, &width, &height));
        if (screen != null)
        {
            renderer.Resize((int)width, (int)height);
            renderer.Draw(commands, scene, camera);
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

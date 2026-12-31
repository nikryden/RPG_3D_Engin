using System.Numerics;
using Axiom.Core;
using SDL;
using static SDL.SDL3;

namespace Axiom.Render;

public enum Key { Forward, Back, Left, Right, Run, Jump, Use, PassTime, Escape, Edit, TurnLeft, Delete, Control, Undo, Redo, Save, Copy, Snapshot, Mood, Map }

/// <summary>
/// A window with keyboard and mouse. While playing, a click captures the mouse to turn the camera and Esc
/// lets go. While editing, the mouse stays free and turns the camera only with the right button held.
/// </summary>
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
        (SDL_Scancode.SDL_SCANCODE_ESCAPE, Key.Escape), (SDL_Scancode.SDL_SCANCODE_F1, Key.Edit),
        (SDL_Scancode.SDL_SCANCODE_Q, Key.TurnLeft), (SDL_Scancode.SDL_SCANCODE_DELETE, Key.Delete),
        (SDL_Scancode.SDL_SCANCODE_LCTRL, Key.Control), (SDL_Scancode.SDL_SCANCODE_M, Key.Map), (SDL_Scancode.SDL_SCANCODE_N, Key.Mood),
        (SDL_Scancode.SDL_SCANCODE_P, Key.Snapshot), (SDL_Scancode.SDL_SCANCODE_F12, Key.Snapshot),
    ];

    /// <summary>With Ctrl held, these replace what the key does alone.</summary>
    private static readonly Dictionary<SDL_Scancode, Key> ControlKeys = new()
    {
        [SDL_Scancode.SDL_SCANCODE_Z] = Key.Undo, [SDL_Scancode.SDL_SCANCODE_Y] = Key.Redo,
        [SDL_Scancode.SDL_SCANCODE_S] = Key.Save, [SDL_Scancode.SDL_SCANCODE_D] = Key.Copy,
    };

    private readonly GpuDevice device;
    private readonly SDL_Window* window;
    private readonly HashSet<SDL_Scancode> down = [];
    private readonly HashSet<Key> pressed = [];

    /// <summary>The mouse stays visible, for working with panels and tools.</summary>
    public bool Editing { get => field; set { field = value; Capture(false); } }
    /// <summary>The mouse controls the camera and is hidden.</summary>
    public bool Captured { get; private set; }
    /// <summary>Where the mouse is, from (0, 0) in the top left corner to (1, 1).</summary>
    public Vector2 Mouse { get; private set; }
    public bool LeftDown { get; private set; }
    public bool LeftPressed { get; private set; }
    public bool LeftReleased { get; private set; }
    /// <summary>Panels are sharper and larger on screens with a high scale.</summary>
    public float Scale => SDL_GetWindowDisplayScale(window) is > 0 and var s ? s : 1;
    public (int Width, int Height) Pixels
    {
        get
        {
            int w, h;
            SDL_GetWindowSizeInPixels(window, &w, &h);
            return (w, h);
        }
    }
    /// <summary>Mouse movement since the last update, while captured.</summary>
    public Vector2 Look { get; private set; }
    public float Wheel { get; private set; }
    /// <summary>Set while something on the screen is closed by Esc. Then Esc does not let go of the mouse, nor quit.</summary>
    public bool KeepsEscape { get; set; }
    /// <summary>Somebody writes in a text field. Letters go there, and are no commands.</summary>
    public bool Typing
    {
        get => field;
        set
        {
            if (field == value) return;
            field = value;
            down.Clear();
            if (value) SDL_StartTextInput(window); else SDL_StopTextInput(window);
        }
    }
    /// <summary>What was typed since the last update.</summary>
    public string Typed { get; private set; } = "";
    /// <summary>Keys that move or delete in a text field: which one, and whether it went down.</summary>
    public List<(SDL_Scancode Code, bool Down)> Typeset { get; } = [];
    /// <summary>The number key pressed now, from 1 to 9, or 0.</summary>
    public int Digit { get; private set; }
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
            if (k == key && down.Contains(code)) return !ControlKeys.ContainsKey(code) || !down.Contains(SDL_Scancode.SDL_SCANCODE_LCTRL);
        return false;
    }

    /// <summary>True once for every press, not while the key is held.</summary>
    public bool WasPressed(Key key) => pressed.Contains(key);

    /// <summary>Reads input. Returns false when the window should close.</summary>
    public bool Update()
    {
        (Look, Wheel, Clicked, LeftPressed, LeftReleased) = (default, 0, false, false, false);
        pressed.Clear();
        Typeset.Clear();
        (Digit, Typed) = (0, "");
        SDL_Event e;
        while (SDL_PollEvent(&e))
            switch (e.Type)
            {
                case SDL_EventType.SDL_EVENT_QUIT: return false;
                case SDL_EventType.SDL_EVENT_TEXT_INPUT: Typed += e.text.GetText(); break;
                case SDL_EventType.SDL_EVENT_KEY_DOWN or SDL_EventType.SDL_EVENT_KEY_UP when Typing: Typeset.Add((e.key.scancode, e.Type == SDL_EventType.SDL_EVENT_KEY_DOWN)); break;
                case SDL_EventType.SDL_EVENT_KEY_DOWN when !e.key.repeat:
                    down.Add(e.key.scancode);
                    if (e.key.scancode is >= SDL_Scancode.SDL_SCANCODE_1 and <= SDL_Scancode.SDL_SCANCODE_9) Digit = e.key.scancode - SDL_Scancode.SDL_SCANCODE_1 + 1;
                    if (down.Contains(SDL_Scancode.SDL_SCANCODE_LCTRL) && ControlKeys.TryGetValue(e.key.scancode, out var special)) pressed.Add(special);
                    else foreach (var (code, key) in Keys)
                        if (code == e.key.scancode) pressed.Add(key);
                    break;
                case SDL_EventType.SDL_EVENT_KEY_UP: down.Remove(e.key.scancode); break;
                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST: down.Clear(); (LeftReleased, LeftDown) = (LeftDown, false); Capture(false); break;
                case SDL_EventType.SDL_EVENT_MOUSE_MOTION when Captured: Look += new Vector2(e.motion.xrel, e.motion.yrel); break;
                case SDL_EventType.SDL_EVENT_MOUSE_WHEEL: Wheel += e.wheel.y; break;
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                    bool left = e.button.button != 3;
                    if (Editing)
                    {
                        if (left) LeftDown = LeftPressed = true; else Capture(true);
                    }
                    else if (Captured) Clicked = left;
                    else Capture(true);
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when Editing:
                    if (e.button.button == 3) Capture(false); else (LeftReleased, LeftDown) = (LeftDown, false);
                    break;
            }
        float mouseX, mouseY;
        int width, height;
        SDL_GetMouseState(&mouseX, &mouseY);
        SDL_GetWindowSize(window, &width, &height);
        Mouse = new(mouseX / Math.Max(width, 1), mouseY / Math.Max(height, 1));
        if (!WasPressed(Key.Escape) || Editing || KeepsEscape) return true;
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

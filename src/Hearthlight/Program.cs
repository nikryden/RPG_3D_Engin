using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Axiom.Audio;
using Axiom.Render;
using Axiom.Sim;

// Hearthlight, milestone 1: walk over hills at sunset and throw crates around.
// Controls: click to look around, WASD to walk, Shift to run, Space to jump, E to pick up or put down,
// left click to throw, wheel to zoom, hold T to pass time, Esc to let go of the mouse and then to quit.
//
//   --time <hour>       start at this hour, 0 to 24
//   --at <x> --z <z>    start at this place
//   --shot <file.png>   save a picture without opening a window. Also: --yaw --pitch --zoom --width --height
//   --play <what>       with --shot: first "walk", "carry" or "throw", for --seconds
//   --bench <seconds>   run without a frame limit while walking, print the speed after the first second, and exit
string? Text(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
float Value(string name, float fallback) =>
    float.TryParse(Text(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;

using var device = new GpuDevice();
using var renderer = new Renderer(device);
using var game = new Game(device, new(Value("--at", 0), Value("--z", 0)));
var (world, camera) = (game.World, game.Camera);
world.Hour = Value("--time", world.Hour);
camera.Yaw = Value("--yaw", camera.Yaw * 180 / MathF.PI) * MathF.PI / 180;
camera.Pitch = Value("--pitch", camera.Pitch * 180 / MathF.PI) * MathF.PI / 180;
camera.Distance = game.Zoom = Value("--zoom", game.Zoom);

if (Text("--shot") is { } file) TakePicture(file);
else Play(Value("--bench", 0));

void TakePicture(string path)
{
    int steps = (int)(Value("--seconds", 1.5f) * 60);
    string? play = Text("--play");
    for (int i = 0; i < steps; i++)
    {
        // The scripts turn towards the single crate, pick it up and maybe throw it.
        var toCrate = Vector3.Normalize(new Vector3(-1.4f, 0, -2.1f) - world.Player.Position with { Y = 0 });
        world.Advance(play switch
        {
            "walk" => new(game.FromCamera(0, 1) * 3),
            "carry" or "throw" when world.Carrying is null && i < 100 => new(i < 45 ? toCrate * 2 : default, Use: i == 60),
            "carry" => new(game.FromCamera(0, 1) * 2),
            "throw" => new(default, Throw: i == steps - 28, Aim: game.Aim),
            _ => default,
        });
    }
    for (int i = 0; i < 20; i++) game.Compose(1, 1 / 60f, wait: true);
    var picture = renderer.Capture(game.Scene, camera, (int)Value("--width", 1280), (int)Value("--height", 720));
    picture.SavePng(path);
    Console.WriteLine($"ok {path} (hour {world.Hour:0.0}, {renderer.Triangles / 1000} k triangles with shadows)");
}

void Play(float bench)
{
    using var window = new GameWindow(device, "Hearthlight", 1600, 900, vsync: bench == 0);
    var board = new SoundBoard();
    using var speaker = bench == 0 ? Speaker.TryOpen(board.Mixer) : null;

    var clock = Stopwatch.StartNew();
    var times = new List<float>();
    double last = 0, lastTitle = 0;
    float pending = 0;
    int frames = 0;
    bool jump = false, use = false, toss = false;
    while (window.Update())
    {
        double now = clock.Elapsed.TotalSeconds;
        float seconds = (float)(now - last);
        last = now;

        camera.Yaw -= window.Look.X * 0.0028f;
        camera.Pitch = Math.Clamp(camera.Pitch + window.Look.Y * 0.0028f, -0.5f, 1.35f);
        game.Zoom *= MathF.Pow(0.88f, window.Wheel);
        // Remember presses until a step uses them, also when a frame has no step.
        jump |= window.WasPressed(Key.Jump);
        use |= window.WasPressed(Key.Use);
        toss |= window.Clicked;
        float Axis(Key plus, Key minus) => (window.IsDown(plus) ? 1 : 0) - (window.IsDown(minus) ? 1 : 0);
        var move = game.FromCamera(Axis(Key.Right, Key.Left), bench > 0 ? 1 : Axis(Key.Forward, Key.Back));
        bool heavy = world.Carrying?.Model.Mass > 12;
        move *= window.IsDown(Key.Run) || bench > 0 ? heavy ? 3.5f : 6 : heavy ? 1.9f : 2.6f;
        world.HoursPerSecond = window.IsDown(Key.PassTime) ? 1 : 1 / 60f;

        // The simulation always runs at 60 steps per second. After a long pause it skips instead of racing.
        pending = MathF.Min(pending + seconds, 0.1f);
        for (; pending >= Physics.Step; pending -= Physics.Step)
        {
            world.Advance(new(move, jump, use, toss, game.Aim));
            board.Play(world.Sounds);
            jump = use = toss = false;
        }

        game.Compose(pending / Physics.Step, seconds);
        board.Update(camera.Position, game.FromCamera(1, 0), world.Player.Position.Y, game.Scene.Light);
        if (!window.Present(renderer, game.Scene, camera)) { Thread.Sleep(50); continue; }

        frames++;
        if (bench > 0 && now > 1) times.Add((float)(clock.Elapsed.TotalSeconds - now) * 1000);
        if (now - lastTitle >= 0.5)
        {
            window.Title = $"Hearthlight - {frames / (now - lastTitle):0} fps - {(int)world.Hour:00}:{world.Hour % 1 * 60:00}"
                + (window.Captured ? "" : " - click to play");
            (lastTitle, frames) = (now, 0);
        }
        if (bench > 0 && now >= bench)
        {
            times.Sort();
            Console.WriteLine(FormattableString.Invariant($"{times.Count / (now - 1):0} fps at {renderer.Width}x{renderer.Height}, frame ms: median {times[times.Count / 2]:0.0}, 99% {times[(int)(times.Count * 0.99)]:0.0}, worst {times[^1]:0.0}, {renderer.Triangles / 1000} k triangles"));
            break;
        }
    }
}

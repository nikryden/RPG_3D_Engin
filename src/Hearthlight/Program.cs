using System.Diagnostics;
using Axiom.Core;
using Axiom.Core.Sdf;
using Axiom.Render;

// Hearthlight, milestone 0: a lantern made of math.
//   --bench <seconds>   run without a frame limit, print the speed and exit
//   --shot <file.png>   save the first frame and exit
string? Option(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
double? bench = double.TryParse(Option("--bench"), out double s) ? s : null;

using var device = new GpuDevice();
using var renderer = new Renderer(device);
using var lantern = new GpuModel(device, ModelParser.Load(Content.Find("models/lantern.sdf")));
using var window = new GameWindow(device, "Hearthlight", 1600, 900, vsync: bench is null);

var camera = new OrbitCamera();
camera.Frame(lantern.Bounds, 16 / 9f);

var total = Stopwatch.StartNew();
long frames = 0, shown = 0;
double lastTitle = 0;
while (window.Update(camera))
{
    if (!window.Present(renderer, lantern, camera)) { Thread.Sleep(50); continue; }
    frames++;
    if (Option("--shot") is { } file)
    {
        renderer.Capture(lantern, camera, renderer.Width, renderer.Height).SavePng(file);
        break;
    }
    double now = total.Elapsed.TotalSeconds;
    if (now - lastTitle >= 0.5)
    {
        window.Title = $"Hearthlight - {(frames - shown) / (now - lastTitle):0} fps - {lantern.TriangleCount} triangles";
        (lastTitle, shown) = (now, frames);
    }
    if (now >= bench)
    {
        Console.WriteLine($"{frames / now:0} fps at {renderer.Width}x{renderer.Height}, {device.Backend}");
        break;
    }
}

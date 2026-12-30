using System.Diagnostics;
using System.Numerics;
using Axiom.Core;
using Axiom.Core.Imaging;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Render;

const string usage = """
    axiom check <model.sdf>
    axiom render <model.sdf> [--out file.png] [--size 512] [--views 1|4] [--yaw deg] [--pitch deg]
    """;

try
{
    if (args is not [var command, var path, .. var rest]) { Console.WriteLine(usage); return 2; }
    if (!File.Exists(path)) throw new ArgumentException($"file not found: {path}");
    switch (command)
    {
        case "check": return Check(path);
        case "render": Render(path, ReadOptions(rest)); return 0;
        default: Console.WriteLine(usage); return 2;
    }
}
catch (Exception e) when (e is ModelException or ArgumentException or InvalidOperationException or IOException)
{
    Console.Error.WriteLine($"error: {e.Message}");
    return 1;
}

static int Check(string path)
{
    var model = ModelParser.Load(path);
    int total = 0, empty = 0;
    foreach (var part in model.Parts)
    {
        int triangles = Mesher.Build(part.Shape, part.Cell).TriangleCount;
        total += triangles;
        if (triangles > 0) continue;
        empty++;
        Console.Error.WriteLine($"error: part '{part.Name}' has no surface; it is empty or thinner than cell={part.Cell}");
    }
    if (empty > 0) return 1;
    var size = model.Parts.Select(p => p.Shape.Bounds).Aggregate((a, b) => a.Union(b)).Size;
    Console.WriteLine(FormattableString.Invariant(
        $"ok {model.Name}: {model.Parts.Count} parts, {total} triangles, {size.X:0.##} x {size.Y:0.##} x {size.Z:0.##} m, {new BakedModel(model, levels: false).Mass:0.#} kg"));
    return 0;
}

static void Render(string path, Dictionary<string, string> options)
{
    string output = options.GetValueOrDefault("out", Path.ChangeExtension(Path.GetFileName(path), ".png"));
    int size = Number(options, "size", 512, 16, 4096), views = Number(options, "views", 1, 1, 4);
    if (views is not (1 or 4)) throw new ArgumentException("--views must be 1 or 4");
    var clock = Stopwatch.StartNew();

    using var device = new GpuDevice();
    using var renderer = new Renderer(device);
    using var model = new GpuModel(device, BakedModel.Load(path, levels: false));
    var scene = new Scene();
    scene.Add(model, Matrix4x4.Identity);
    var camera = new OrbitCamera();
    if (options.ContainsKey("yaw")) camera.Yaw = Number(options, "yaw", 0, -360, 360) * MathF.PI / 180;
    if (options.ContainsKey("pitch")) camera.Pitch = Number(options, "pitch", 0, -85, 85) * MathF.PI / 180;

    var images = new List<Image>();
    // Four views: the chosen angle, front, side and above.
    (float Yaw, float Pitch)[] angles = [(camera.Yaw, camera.Pitch), (0, 0.05f), (MathF.PI / 2, 0.05f), (0.3f, 1.3f)];
    foreach (var (yaw, pitch) in angles.Take(views))
    {
        (camera.Yaw, camera.Pitch) = (yaw, pitch);
        camera.Frame(model.Bounds, aspect: 1);
        images.Add(renderer.Capture(scene, camera, size, size));
    }
    (views == 1 ? images[0] : Image.Grid(images, 2)).SavePng(output);
    Console.WriteLine($"ok {output} ({model.TriangleCount} triangles, {clock.ElapsedMilliseconds} ms, {device.Backend})");
}

static Dictionary<string, string> ReadOptions(string[] words)
{
    string[] known = ["out", "size", "views", "yaw", "pitch"];
    var options = new Dictionary<string, string>();
    for (int i = 0; i < words.Length; i += 2)
    {
        string name = words[i].StartsWith("--") ? words[i][2..] : "";
        if (!known.Contains(name)) throw new ArgumentException($"unknown option '{words[i]}'");
        options[name] = i + 1 < words.Length ? words[i + 1] : throw new ArgumentException($"{words[i]} needs a value");
    }
    return options;
}

static int Number(Dictionary<string, string> options, string name, int fallback, int min, int max)
{
    if (!options.TryGetValue(name, out var text)) return fallback;
    return int.TryParse(text, out int v) && v >= min && v <= max
        ? v : throw new ArgumentException($"--{name} must be a whole number from {min} to {max}");
}

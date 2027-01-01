using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Axiom.Core;
using Axiom.Core.Beasts;
using Axiom.Core.Charts;
using Axiom.Core.Imaging;
using Axiom.Core.Meshing;
using Axiom.Core.People;
using Axiom.Core.Sdf;
using Axiom.Core.World;
using Axiom.Render;

const string usage = """
    axiom check <model.sdf> [--parts]   how many triangles each part has
    axiom render <model.sdf|name.body> [--out file.png] [--size 512] [--views 1|4] [--yaw deg] [--pitch deg]
                 animals also: [--coat name] [--act walk|trot|gallop|prowl|sit|lie|curl|sniff|groom|leap|...] [--frames n]: one round of it, side by side
                 people also: [--part body|face|hands|legs] [--move stand|walk|run|jump|leap|up|over|wall|swim|...] [--time stride or seconds]
                 [--mood calm|glad|proud|sad|tired|angry|afraid] [--height m]
    axiom map <name.world> [--out file.png] [--size 1600] [--style parchment|survey] [--x m --z m --meters n]: a map of the world
    """;

try
{
    if (args is not [var command, var path, .. var rest]) { Console.WriteLine(usage); return 2; }
    if (!File.Exists(path)) throw new ArgumentException($"file not found: {path}");
    switch (command)
    {
        case "check": return Check(path, rest is ["--parts"]);
        case "render": Render(path, ReadOptions(rest)); return 0;
        case "map": DrawMap(path, ReadOptions(rest)); return 0;
        case "ask": Ask(path); return 0;
        default: Console.WriteLine(usage); return 2;
    }
}
catch (Exception e) when (e is ModelException or ArgumentException or InvalidOperationException or IOException or InvalidDataException)
{
    Console.Error.WriteLine($"error: {e.Message}");
    return 1;
}

static int Check(string path, bool each)
{
    var model = ModelParser.Load(path);
    int total = 0, empty = 0;
    foreach (var part in model.Parts)
    {
        int triangles = Mesher.Build(part.Shape, part.Cell).TriangleCount;
        total += triangles;
        if (each) Console.WriteLine($"  {part.Name}: {triangles}");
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

// Reads places from the input, x and z on each line, and tells the height of the ground and of the water there.
static void Ask(string path)
{
    var terrain = WorldFile.Load(path).Terrain;
    while (Console.ReadLine() is { } line)
    {
        var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (w.Length < 2) continue;
        float x = float.Parse(w[0], CultureInfo.InvariantCulture), z = float.Parse(w[1], CultureInfo.InvariantCulture), ground = terrain.Height(x, z);
        string water = terrain.WaterAt(x, z) is { } spot && spot.Level > ground ? spot.Level.ToString("0.###", CultureInfo.InvariantCulture) : "-";
        Console.WriteLine(FormattableString.Invariant($"{ground:0.###} {water}"));
    }
}

static void DrawMap(string path, Dictionary<string, string> options)
{
    var map = WorldFile.Load(path);
    var clock = Stopwatch.StartNew();
    string output = options.GetValueOrDefault("out", Path.ChangeExtension(Path.GetFileName(path), ".png"));
    var style = Enum.TryParse<ChartStyle>(options.GetValueOrDefault("style", "parchment"), true, out var s) ? s : throw new ArgumentException("--style must be parchment or survey");
    var area = ChartArea.Of(map);
    if (Meters("meters") is { } high) area = area with { Wide = high * area.Wide / area.High, High = Math.Clamp(high, 40, 8000) };
    area = area with { Middle = new(Meters("x") ?? area.Middle.X, Meters("z") ?? area.Middle.Y) };
    var picture = Chart.Prepare(map, area, Number(options, "size", 1600, 200, 6000), style, RoomOf)();
    picture.SavePng(output);
    Console.WriteLine(FormattableString.Invariant($"ok {output}: {picture.Width} x {picture.Height}, {area.Wide:0} x {area.High:0} m around {area.Middle.X:0} {area.Middle.Y:0}, {clock.ElapsedMilliseconds} ms"));

    // Only the line that says how large the room is. Building the whole model would take long.
    Vector4? RoomOf(string model)
    {
        string file = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "..", "models", model + ".sdf");
        return model.EndsWith("-roof") && File.Exists(file) && File.ReadLines(file).FirstOrDefault(l => l.StartsWith("room ")) is { } line
            && line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: >= 5 } w ? new(F(w[1]), F(w[2]), F(w[3]), F(w[4])) : null;
        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    }

    float? Meters(string name) => !options.TryGetValue(name, out string? text) ? null
        : float.TryParse(text, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : throw new ArgumentException($"--{name} must be a number");
}

static void Render(string path, Dictionary<string, string> options)
{
    string output = options.GetValueOrDefault("out", Path.ChangeExtension(Path.GetFileName(path), ".png"));
    int size = Number(options, "size", 512, 16, 4096), views = Number(options, "views", 1, 1, 4);
    if (views is not (1 or 4)) throw new ArgumentException("--views must be 1 or 4");
    var clock = Stopwatch.StartNew();

    using var device = new GpuDevice();
    using var renderer = new Renderer(device);
    var body = path.EndsWith(".body") ? Body.Load(path, name => PngReader.Load(Path.Combine(Path.GetDirectoryName(path)!, name))) : null;
    using var model = new GpuModel(device, body?.Model ?? BakedModel.Load(path, levels: false));
    var scene = new Scene();
    var held = new List<GpuModel>();
    if (model.Rig is { } rig) { Film(rig); return; }
    using var flags = new Flags(device);
    if (body is null)
    {
        scene.Add(model, Matrix4x4.Identity);
        float blows = float.Parse(options.GetValueOrDefault("wind", "0.6"), CultureInfo.InvariantCulture);
        (scene.Time, scene.Weather) = (7, scene.Weather with { Wind = blows });
        scene.Air = at => Airflow.At(at, 7, blows);
        flags.AddTo(scene, 0, ModelParser.Load(path).Sheets, Matrix4x4.Identity, default);
    }
    else
    {
        (scene.Light, scene.Sky) = (Daylight.At(15), true);
        scene.Add(model, Matrix4x4.Identity, Moving(body.Skeleton, options.GetValueOrDefault("move", "stand")));
        if (Enum.TryParse<Act>(options.GetValueOrDefault("move"), true, out var work))
            foreach (var (name, shaft) in Crafts.Tools(body.Skeleton, work, float.Parse(options.GetValueOrDefault("time", "0"), CultureInfo.InvariantCulture)))
            {
                string file = Path.Combine(Path.GetDirectoryName(path)!, "..", "models", "tools", name + ".sdf");
                held.Add(new(device, BakedModel.Load(file, levels: false)));
                scene.Add(held[^1], shaft.Place);
            }
    }
    void Film(Rig rig)
    {
        var show = new BeastShow(rig, options.GetValueOrDefault("act", "stand"));
        int frames = Number(options, "frames", 1, 1, 16);
        var coat = options.TryGetValue("coat", out var name) ? Enum.Parse<Coat>(name, true) : rig.Coat;
        var pictures = new List<Image>();
        (scene.Light, scene.Sky) = (Daylight.At(15), true);
        var eye = new OrbitCamera { Yaw = Number(options, "yaw", 90, -360, 360) * MathF.PI / 180, Pitch = Number(options, "pitch", 8, -85, 85) * MathF.PI / 180 };
        eye.Frame(show.Space(model.Bounds), aspect: 1);
        eye.Distance *= 0.62f;
        for (int i = 0; i < frames; i++)
        {
            scene.Clear();
            scene.Add(model, Matrix4x4.Identity, show.At((float)i / frames), coat, 0.4f, 16);
            pictures.Add(renderer.Capture(scene, eye, size, size));
        }
        Image.Grid(pictures, Math.Min(frames, 4)).SavePng(output);
        Console.WriteLine($"ok {output} ({model.TriangleCount} triangles, {clock.ElapsedMilliseconds} ms)");
    }
    Pose Moving(Skeleton s, string how)
    {
        float time = float.Parse(options.GetValueOrDefault("time", "0"), CultureInfo.InvariantCulture);
        var pose = new Pose(s);
        var manner = Manner.Of(Enum.Parse<Mood>(options.GetValueOrDefault("mood", "calm"), true));
        float high = float.Parse(options.GetValueOrDefault("height", "1.1"), CultureInfo.InvariantCulture);
        Stance Climb(ClimbKind kind)
        {
            // The hands hold 0.45 m ahead of where the climb began.
            var (ahead, up) = Climbing.Way(kind, time, 0.45f, 0.3f, high);
            return Climbing.At(s, new(kind, time, default, high), new(0, high - up, 0.45f - ahead));
        }
        (how switch
        {
            "stand" => Stance.Standing(s),
            "walk" => Gait.At(s, time, 1.9f * manner.Pace, manner),
            "brisk" => Gait.At(s, time, 2.6f, manner),
            "run" => Gait.At(s, time, 5.6f * manner.Pace, manner),
            "jump" => Leaping.At(s, time, 0, 1),
            "leap" => Leaping.At(s, time, 5.6f, 1),
            "up" => Climb(ClimbKind.Up),
            "over" => Climb(ClimbKind.Over),
            "wall" => Climbing.At(s, new(ClimbKind.Wall, 0, default, 0, time, high), default),
            "swim" => Swimming.At(s, time, 1.2f),
            "tread" => Swimming.At(s, time, 0),
            _ when Enum.TryParse<Act>(how, true, out var act) => Acts.At(s, act, time),
            _ => throw new ArgumentException($"nobody can '{how}'"),
        }).Solve(pose);
        return pose;
    }
    Bounds Part(string name)
    {
        if (body is null) return model.Bounds;
        Vector3 eyes = body.Skeleton[Joint.Lids], tall = new(0, model.Bounds.Max.Y, 0);
        return name switch
        {
            "face" => new(eyes - new Vector3(0.13f, 0.16f, 0.16f), eyes + new Vector3(0.13f, 0.14f, 0.06f)),
            "hands" => new(new(-0.45f, tall.Y * 0.36f, -0.25f), new(0.45f, tall.Y * 0.60f, 0.3f)),
            "legs" => new(new(-0.35f, 0, -0.3f), new(0.35f, tall.Y * 0.4f, 0.3f)),
            "body" => new(new(-0.42f, 0, -0.3f), tall + new Vector3(0.42f, 0.03f, 0.3f)),
            _ => throw new ArgumentException("--part must be body, face, hands or legs"),
        };
    }
    string part = options.GetValueOrDefault("part", "body");
    var camera = new OrbitCamera();
    if (options.ContainsKey("yaw")) camera.Yaw = Number(options, "yaw", 0, -360, 360) * MathF.PI / 180;
    if (options.ContainsKey("pitch")) camera.Pitch = Number(options, "pitch", 0, -85, 85) * MathF.PI / 180;

    var images = new List<Image>();
    // Four views: the chosen angle, front, side and above. For people: the body from two sides and the face from two sides.
    (float Yaw, float Pitch, string Part)[] angles = body is not null && views == 4
        ? [(0.5f, 0.1f, "body"), (3.6f, 0.15f, "body"), (0.1f, 0.03f, "face"), (0.95f, 0.05f, "face")]
        : [(camera.Yaw, camera.Pitch, part), (0, 0.05f, part), (MathF.PI / 2, 0.05f, part), (0.3f, 1.3f, part)];
    foreach (var (yaw, pitch, what) in angles.Take(views))
    {
        (camera.Yaw, camera.Pitch) = (yaw, pitch);
        camera.Frame(Part(what), aspect: 1);
        images.Add(renderer.Capture(scene, camera, size, size));
    }
    held.ForEach(h => h.Dispose());
    (views == 1 ? images[0] : Image.Grid(images, 2)).SavePng(output);
    Console.WriteLine($"ok {output} ({model.TriangleCount} triangles, {clock.ElapsedMilliseconds} ms, {device.Backend})");
}

static Dictionary<string, string> ReadOptions(string[] words)
{
    string[] known = ["out", "size", "views", "yaw", "pitch", "part", "move", "time", "coat", "act", "frames", "style", "x", "z", "meters", "wind"];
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

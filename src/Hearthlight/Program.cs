using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Axiom.Audio;
using Axiom.Core.People;
using Axiom.Core.World;
using Axiom.Render;
using Axiom.Sim;

// Hearthlight: walk around in a world made of math, and shape it yourself.
// Controls: click to look around, WASD to walk, Shift to run, Space to jump or climb, E to pick up or put down,
// left click to throw, wheel to zoom, M for the map, N to change the mood, P or F12 to save a picture, hold T to pass time (with Shift the days fly by), Esc to let go of the mouse and then to quit.
// Close to somebody, E starts a talk and the number keys ask about something.
// F1 opens the world editor, and F1 again plays from there. M shows a map there too, with heights and names.
//
//   --world <name>      a file in content/worlds, without .world. Without this: hearthland. A new name starts an empty world
//   --weather <kind>    sunny, cloudy, rain, storm, snow, changing
//   --season <name>     spring, summer, autumn, winter, and --part <0 to 1> how far it has come. Without it the middle
//   --time <hour>       start at this hour, 0 to 24
//   --at <x> --z <z>    start at this place
//   --mud <0 to 1>      how muddy the lake or stream closest to --at is, for this time only
//   --shot <file.png>   save a picture without opening a window. Also: --turn (turns the camera after the scene) --yaw --pitch --zoom --width --height
//   --play <what>       with --shot: first "walk", "run", "prints" (over sand, mud and a field; --run 1 runs),
//                       "carry", "throw", "edit", "ground", "water", "swim", "talk", "jump" (--run 1 at a run) or
//                       "climb-" and a model, such as climb-fence, or climb-rock for a steep slope at --at, for --seconds,
//                       or "lantern": takes the one closest to --at and walks on (--run 1 runs)
//                       or "chest": opens the one closest to --at
//                       or "map", and "survey" for the one of the editor
//                       or "upstairs" and "downstairs": on the stairs or the ladder closest to --at
//   --watch <name>      with --shot: looks at this villager or animal (bramble, dog, cat, fish, pike, frog, butterfly, lily) instead of the player
//   --frames <n>        with --shot and --play: n pictures side by side, from --from until --seconds
//   --mood <kind>       calm, glad, proud, sad, tired, angry, afraid
//   --bench <seconds>   run without a frame limit while walking, print the speed after the first second, and exit
string? Text(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
float Value(string name, float fallback) =>
    float.TryParse(Text(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;

string worldFile = Content.Find($"worlds/{Text("--world") ?? "hearthland"}.world");
var map = File.Exists(worldFile) ? WorldFile.Load(worldFile) : new WorldMap { Name = Text("--world")! };
if (Text("--weather") is { } sky) map.Weather = Enum.Parse<WeatherKind>(sky, ignoreCase: true);
if (Text("--season") is { } season) map.Year = Year.At(Enum.Parse<Season>(season, ignoreCase: true), Value("--part", 0.5f));
map.Hour = Value("--time", map.Hour);
map.Start = new(Value("--at", map.Start.X), Value("--z", map.Start.Y));

if (Text("--mud") is not null && WaterBody.At(map.Terrain.Edits, map.Start) is { } near) new WorldEditor(map).Muddy(near, Value("--mud", 0));

using var device = new GpuDevice();
using var renderer = new Renderer(device);
using var game = new Game(device, map) { Watched = Text("--watch") };
var (world, camera) = (game.World, game.Camera);
camera.Yaw = Value("--yaw", camera.Yaw * 180 / MathF.PI) * MathF.PI / 180;
camera.Pitch = Value("--pitch", camera.Pitch * 180 / MathF.PI) * MathF.PI / 180;
if (Text("--mood") is { } feeling) world.Player.Mood = Enum.Parse<Mood>(feeling, ignoreCase: true);
camera.Distance = game.Zoom = Value("--zoom", game.Zoom);

if (Text("--shot") is { } file) Scripts.TakePicture(game, renderer, device, file, Text("--play"), Value);
else Play(Value("--bench", 0));

void Play(float bench)
{
    using var window = new GameWindow(device, "Hearthlight", 1600, 900, vsync: bench == 0);
    using var gui = new Gui(device, window.Scale);
    renderer.Gui = gui;
    var editor = new Editor(game, worldFile);
    if (File.Exists(editor.Backup)) editor.Message = $"Unsaved work from last time is in {Path.GetFileName(editor.Backup)}";
    var view = new MapView(game, gui);
    var board = new SoundBoard();
    using var speaker = bench == 0 ? Speaker.TryOpen(board.Mixer) : null;

    var clock = Stopwatch.StartNew();
    var times = new List<float>();
    double last = 0, lastTitle = 0;
    float pending = 0;
    int frames = 0;
    bool jump = false, use = false, toss = false;
    string? ask = null;
    var news = (Text: "", Until: 0.0);
    Task<string>? saving = null;
    while (window.Update())
    {
        double now = clock.Elapsed.TotalSeconds;
        float seconds = (float)(now - last);
        last = now;
        var (width, height) = window.Pixels;
        gui.Begin(width, height, seconds, window);

        if (window.WasPressed(Key.Edit)) Switch();
        if (window.WasPressed(Key.Map))
        {
            if (window.Editing) editor.Finish();
            view.Toggle(!view.Open, window.Editing);
        }
        else if (view.Open && window.WasPressed(Key.Escape)) view.Toggle(false, window.Editing);
        window.KeepsEscape = view.Open;
        if (window.Editing) Edit();
        else Walk();
        if (news.Until > now) EditorPanel.Hint(news.Text, gui.Scale, line: 1);
        gui.End();
        // Between two frames, so that the picture is the one on the screen.
        if (window.WasPressed(Key.Snapshot) && saving is null) saving = Snapshots.Take(renderer, game.Scene, camera, width, height);
        if (saving is { IsCompleted: true }) (news, saving) = ((saving.Result, now + 5), null);
        board.Update(camera.Position, game.FromCamera(1, 0), camera.Target.Y, game.Scene.Light, map.Terrain, game.World.Wind, game.World.Climate.Temperature, game.Scene.Falls, game.Scene.Air(game.World.Player.Position + new Vector3(0, 1.6f, 0)).Length());
        if (!window.Present(renderer, game.Scene, camera)) { Thread.Sleep(50); continue; }

        frames++;
        if (bench > 0 && now > 1) times.Add((float)(clock.Elapsed.TotalSeconds - now) * 1000);
        if (now - lastTitle >= 0.5)
        {
            float hour = window.Editing ? map.Hour : world.Hour;
            window.Title = $"Hearthlight - {map.Name} - {frames / (now - lastTitle):0} fps - {game.Date(hour)}";
            (lastTitle, frames) = (now, 0);
        }
        if (bench > 0 && now >= bench)
        {
            if (game.Models.Message.Length > 0) Console.WriteLine($"models: {game.Models.Message}");
            times.Sort();
            Console.WriteLine(FormattableString.Invariant($"{times.Count / (now - 1):0} fps at {renderer.Width}x{renderer.Height}, frame ms: median {times[times.Count / 2]:0.0}, 99% {times[(int)(times.Count * 0.99)]:0.0}, worst {times[^1]:0.0}, {renderer.Triangles / 1000} k triangles"));
            break;
        }

        void Edit()
        {
            float aspect = width / (float)Math.Max(height, 1);
            if (!view.Open) editor.Update(window, gui, aspect, seconds); else editor.Shortcuts(window, true);
            game.ComposeEdit(seconds);
            EditorPanel.Show(editor, view, aspect, gui.Scale);
            if (view.Open) view.ShowSurvey(editor, seconds);
        }

        void Walk()
        {
            camera.Yaw -= window.Look.X * 0.0028f;
            camera.Pitch = Math.Clamp(camera.Pitch + window.Look.Y * 0.0028f, -0.5f, 1.35f);
            if (!view.Open) game.Zoom *= MathF.Pow(0.88f, window.Wheel);
            // Remember presses until a step uses them, also when a frame has no step.
            jump |= window.WasPressed(Key.Jump);
            use |= window.WasPressed(Key.Use);
            toss |= window.Clicked && !view.Open;
            if (window.WasPressed(Key.Mood))
            {
                world.Player.Mood = (Mood)(((int)world.Player.Mood + 1) % Enum.GetValues<Mood>().Length);
                news = ($"Mood: {world.Player.Mood.ToString().ToLowerInvariant()}", now + 2);
            }
            if (world.Village.Talk is { } talk && TalkPanel.TopicFor(talk, window.Digit) is { } topic) ask = topic;
            float Axis(Key plus, Key minus) => (window.IsDown(plus) ? 1 : 0) - (window.IsDown(minus) ? 1 : 0);
            var move = game.FromCamera(Axis(Key.Right, Key.Left), bench > 0 ? 1 : Axis(Key.Forward, Key.Back));
            bool heavy = world.Carrying?.Mass > 12;
            move *= window.IsDown(Key.Run) || bench > 0 ? heavy ? 3.2f : 5.6f : heavy ? 1.4f : 1.9f;
            world.HoursPerSecond = window.IsDown(Key.PassTime) ? window.IsDown(Key.Run) ? 12 : 1 : 1 / 60f;
            if (world.HoursPerSecond >= 1) news = (game.Date(world.Hour), now + 1.5);

            // The simulation always runs at 60 steps per second. After a long pause it skips instead of racing.
            pending = MathF.Min(pending + seconds, 0.1f);
            for (; pending >= Physics.Step; pending -= Physics.Step)
            {
                world.Advance(new(move, jump, use, toss, game.Aim, ask));
                board.Play(world.Sounds);
                jump = use = toss = false;
                ask = null;
            }
            game.ComposePlay(pending / Physics.Step, seconds);
            if (view.Open) { view.ShowParchment(window.Wheel, seconds); EditorPanel.Hint("M: put the map away    Wheel: look closer", gui.Scale); }
            else if (world.Village.Talk is { } current) TalkPanel.Show(current, gui.Scale);
            else if (world.Village.Services.FirstOrDefault(s => s.Line is not null && Vector3.Distance(s.Priest.Position, world.Player.Position) < 24 && game.Scene.Rooms.Any(r => r.Holds(s.Priest.Position) && r.Holds(world.Player.Position + Vector3.UnitY))) is { } service)
                TalkPanel.Listen(service.Priest.Card, service.Line!, gui.Scale);
            else if (Hints.For(world, window.Captured) is { } hint) EditorPanel.Hint(hint, gui.Scale);
        }
    }
    saving?.Wait();
    editor.Close();
    renderer.Gui = null;

    void Switch()
    {
        view.Toggle(false, false);
        window.Editing = !window.Editing;
        if (window.Editing)
        {
            camera.Distance = MathF.Max(camera.Distance, 14);
            camera.Pitch = MathF.Max(camera.Pitch, 0.55f);
            return;
        }
        // Start the world again as it was built, with the player where the camera looks.
        editor.Finish();
        world.Hour = map.Hour;
        world.Restart(new Vector2(camera.Target.X, camera.Target.Z));
        (pending, camera.Pitch, camera.Distance) = (0, 0.2f, game.Zoom);
    }
}

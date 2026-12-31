using System.Numerics;
using Axiom.Core.World;
using Axiom.Render;
using Axiom.Sim;

/// <summary>Plays short scenes without a window and saves a picture, to check changes.</summary>
internal static class Scripts
{
    private static Film? film;

    public static void TakePicture(Game game, Renderer renderer, GpuDevice device, string path, string? play, Func<string, float, float> value)
    {
        int width = (int)value("--width", 1280), height = (int)value("--height", 720);
        float aspect = width / (float)height;
        var (world, camera) = (game.World, game.Camera);
        using var gui = new Gui(device);
        renderer.Gui = gui;
        var editor = new Editor(game, "unused");
        var view = new MapView(game, gui);
        if (play is "map" or "survey") view.Toggle(true, play == "survey");
        if (value("--frames", 0) is > 0 and var frames)
            film = new(game, renderer, (int)frames, (int)(value("--from", 0) * 60), (int)(value("--seconds", 1.5f) * 60), width, height, value("--turn", 0) * MathF.PI / 180);
        if (play == "edit") Edit(game, editor);
        else if (play == "ground") PaintSamples(game, editor);
        else if (play is "water" or "swim") Water(game, editor, play == "swim", (int)(value("--seconds", 1.5f) * 60), new(value("--at", 3), value("--z", -11)));
        else if (play is "upstairs" or "downstairs") Upstairs(game, (int)(value("--seconds", 6) * 60), play == "downstairs", value("--run", 0) > 0 ? 5.6f : 1.9f);
        else if (play == "chest") Chest(game, (int)(value("--seconds", 3) * 60));
        else if (play == "prints") Prints(game, editor, (int)(value("--seconds", 6) * 60), value("--run", 0) > 0);
        else if (play?.StartsWith("climb-") == true) Climb(game, play[6..], (int)(value("--seconds", 1.5f) * 60), value("--run", 0) > 0);
        else Walk(game, play, (int)(value("--seconds", 1.5f) * 60), value("--run", 0) > 0);

        if (film is not null)
        {
            film.Save(path);
            renderer.Gui = null;
            Console.WriteLine($"ok {path}");
            return;
        }
        camera.Yaw += value("--turn", 0) * MathF.PI / 180;
        for (int i = 0; i < 20; i++)
        {
            gui.Begin(width, height, 1 / 60f);
            if (play == "edit")
            {
                (camera.Target, camera.Yaw, camera.Pitch, camera.Distance) = (new(-1, game.Map.Terrain.Height(-1, -1) + 1, -1), 0.7f, 0.6f, 24);
                game.ComposeEdit(1 / 60f, wait: true);
                EditorPanel.Show(editor, view, aspect, 1);
            }
            else if (play == "survey")
            {
                game.ComposeEdit(1 / 60f, wait: true);
                view.Name = game.Map.Names.Keys.Cast<int?>().FirstOrDefault();
                EditorPanel.Show(editor, view, aspect, 1);
                view.ShowSurvey(editor, 1 / 60f, wait: true);
            }
            else
            {
                game.ComposePlay(1, 1 / 60f, wait: true);
                if (view.Open) view.ShowParchment(0, 1 / 60f, wait: true);
                else if (world.Village.Talk is { } talk) TalkPanel.Show(talk, 1);
                else if (play is not null && Hints.For(world, playing: true) is { } hint) EditorPanel.Hint(hint, 1);
            }
            gui.End();
        }
        renderer.Capture(game.Scene, camera, width, height).SavePng(path);
        renderer.Gui = null;
        Console.WriteLine($"ok {path} (hour {world.Hour:0.0}, {renderer.Triangles / 1000} k triangles with shadows)");
    }

    private static void Walk(Game game, string? play, int steps, bool run)
    {
        var world = game.World;
        for (int i = 0; i < steps; i++)
        {
            if (play == "lantern")
            {
                var lamp = world.Physics.Loose.Where(b => b.Model.Grip is not null).MinBy(b => Vector3.Distance(b.Center, world.Player.Position))!;
                var to = (lamp.Center - world.Player.Position) with { Y = 0 };
                world.Advance(world.Carrying is not null ? new(game.FromCamera(0, 1) * (run ? 5.6f : 1.9f)) : new(to.Length() > 0.7f ? Vector3.Normalize(to) * 1.9f : default, Use: to.Length() <= 0.7f, Aim: to));
                film?.Step(i);
                continue;
            }
            // The scripts turn towards the single crate, pick it up and maybe throw it.
            var toCrate = Vector3.Normalize(new Vector3(-1.4f, 0, -2.1f) - world.Player.Position with { Y = 0 });
            world.Advance(play switch
            {
                "jump" => new(game.FromCamera(0, 1) * (run ? 5.6f : 0), Jump: i == 60),
                "walk" => new(game.FromCamera(0, 1) * 1.9f),
                "run" => new(game.FromCamera(0, 1) * 5.6f),
                "carry" or "throw" when world.Carrying is null && i < 100 => new(i < 45 ? toCrate * 2 : default, Use: i == 60, Aim: toCrate),
                "carry" => new(game.FromCamera(0, 1) * 2),
                "talk" => new(default, Use: i == steps - 60, Aim: game.Aim, Ask: i == steps - 30 ? "work" : null),
                "throw" => new(default, Throw: i == steps - 28, Aim: game.Aim),
                _ => default,
            });
            film?.Step(i);
        }
    }

    /// <summary>Puts something in the way and climbs it. "rock" climbs what is there.</summary>
    private static void Climb(Game game, string what, int steps, bool run)
    {
        var world = game.World;
        var way = game.FromCamera(0, 1);
        if (what != "rock")
        {
            var at = world.Player.Position + way * 3;
            game.Map.Things[game.Map.Things.Keys.DefaultIfEmpty().Max() + 1] = new(what, at.X, at.Z, -game.Models.Baked[what].Bounds.Min.Y, game.Camera.Yaw * 180 / MathF.PI);
            world.Restart();
        }
        bool begun = false;
        for (int i = 0; i < steps; i++)
        {
            bool jump = !begun && world.Player.Ahead is not null;
            world.Advance(new(way * (run ? 5.6f : 1.9f), Jump: jump));
            begun |= world.Player.Climbing is not null;
            film?.Step(i);
        }
    }

    /// <summary>Goes up the nearest stairs or ladder, and on in the direction of the camera.</summary>
    private static void Upstairs(Game game, int steps, bool down, float speed)
    {
        var world = game.World;
        var (foot, top, ladder) = game.Map.Things.Values.SelectMany(t => game.Models.Baked[t.Model].Rises, (t, r) =>
            (Foot: Vector3.Transform(r.Foot, game.Map.PlaceOf(t)), Top: Vector3.Transform(r.Top, game.Map.PlaceOf(t)), r.Ladder)).MinBy(r => Vector3.Distance(r.Foot, world.Player.Position));
        var ahead = Vector3.Normalize((top - foot) with { Y = 0 });
        world.Restart(new(foot.X - ahead.X * (ladder ? 1 : 0.1f), foot.Z - ahead.Z * (ladder ? 1 : 0.1f)));
        bool Step(bool there, Vector3 goal)
        {
            var gap = goal - world.Player.Position;
            there |= gap.Length() < 0.2f;
            // Once there, wherever the camera looks.
            world.Advance(new(there && down ? default : there ? game.FromCamera(0, 1) * 1.9f : Vector3.Normalize(gap with { Y = 0 }) * speed));
            return there;
        }
        bool there = false;
        var above = top + ahead * (ladder ? 0.6f : 0.25f);
        for (int i = 0; down && i < 60 * 15 && !there; i++) there = Step(there, above);
        if (down) there = false;
        for (int i = 0; i < steps; i++)
        {
            there = Step(there, down ? foot - ahead * 0.4f : above);
            film?.Step(i);
        }
    }

    /// <summary>Opens the nearest chest, and shuts it when there is time.</summary>
    private static void Chest(Game game, int steps)
    {
        var place = game.Map.Things.Values.Where(t => game.Models.Baked[t.Model].Lid is not null).Select(game.Map.PlaceOf).MinBy(p => Vector3.Distance(p.Translation, game.World.Player.Position));
        var (chest, front) = (place.Translation, Vector3.TransformNormal(Vector3.UnitZ, place));
        game.World.Restart(new(chest.X + front.X * 1.4f, chest.Z + front.Z * 1.4f));
        for (int i = 0; i < steps; i++)
        {
            bool there = i > 25;
            game.World.Advance(new(there ? default : -front * 1.9f, Use: i is 40 or 240, Aim: -front));
            film?.Step(i);
        }
    }

    /// <summary>Walks or runs over sand, mud and a field, painted behind each other away from the camera.</summary>
    private static void Prints(Game game, Editor editor, int steps, bool run)
    {
        var way = game.FromCamera(0, 1);
        var from = game.World.Player.Position;
        ReadOnlySpan<Paint> kinds = [Paint.Sand, Paint.Mud, Paint.Field];
        for (int k = 0; k < kinds.Length; k++)
            for (int i = 0; i < 90; i++)
            {
                var at = from + way * (3 + k * 7f);
                editor.Changes.Stroke(Brush.Paint, new(at.X, at.Z), 4.2f, 2, 1 / 60f, paint: kinds[k]);
            }
        for (int i = 0; i < steps; i++) game.World.Advance(new(way * (run ? 5.6f : 1.9f)));
        game.Landscape.Refresh(editor.Changes.Changed);
    }

    /// <summary>Paints a patch of every kind of ground side by side.</summary>
    private static void PaintSamples(Game game, Editor editor)
    {
        foreach (var paint in Enum.GetValues<Paint>())
            for (int i = 0; i < 90; i++) editor.Changes.Stroke(Brush.Paint, new(-7 + 3.6f * (int)paint, -4), 2.6f, 2, 1 / 60f, paint: paint);
        for (int i = 0; i < 300; i++) game.World.Advance(default);
        game.Landscape.Refresh(editor.Changes.Changed);
    }

    /// <summary>Makes a lake with a river running in and one running out. Things and the player go into the water.</summary>
    private static void Water(Game game, Editor editor, bool swim, int steps, Vector2 at)
    {
        var terrain = game.Map.Terrain;
        var changes = editor.Changes;
        Vector2 middle = new(18, -20);
        float level = WaterShaper.LevelAt(terrain, middle);
        changes.Reshape(WaterShaper.Lake(terrain, middle, 13, 2.4f, level));
        changes.Reshape(WaterShaper.Lake(terrain, middle + new Vector2(12, -7), 10, 2.4f, level));
        changes.Reshape(WaterShaper.River(terrain, [middle, new(2, -30), new(-14, -26), new(-26, -40), new(-44, -46), new(-60, -70)], 6, 1.8f));
        game.Landscape.Refresh(changes.Changed);
        game.World.Restart(swim ? middle : at);
        for (int i = 0; i < 3; i++) game.World.Place(game.Models.Baked["crate"], middle.X - 2 + i * 1.7f, middle.Y + 3 + i, 3, i);
        for (int i = 0; i < steps; i++) game.World.Advance(new(swim ? game.FromCamera(0, 1) * 2.6f : default));
    }

    /// <summary>Uses every kind of tool once, with the same calls the mouse makes.</summary>
    private static void Edit(Game game, Editor editor)
    {
        var camera = game.Camera;
        void Use(Tool tool, Vector3 from, Vector3 to, float seconds)
        {
            editor.Tool = tool;
            int steps = Math.Max((int)(seconds * 60), 1);
            for (int i = 0; i <= steps; i++)
            {
                var at = Vector3.Lerp(from, to, i / (float)steps);
                at.Y = game.Map.Terrain.Height(at.X, at.Z);
                camera.Target = at;
                (camera.Pitch, camera.Distance) = (1.2f, 30);
                var ray = Vector3.Normalize(at - camera.Position);
                editor.Point(ray, true, pressed: i == 0, down: i < steps, released: i == steps, new(0.5f), 1.6f, 1 / 60f);
            }
            game.Landscape.Refresh(editor.Changes.Changed);
        }
        editor.Radius = 7;
        Use(Tool.Raise, new(8, 0, -9), new(8, 0, -9), 1.0f);
        Use(Tool.Raise, new(1, 0, -13), new(1, 0, -13), 0.7f);
        Use(Tool.Smooth, new(8, 0, -9), new(1, 0, -13), 0.5f);
        editor.Radius = 2.2f;
        (editor.Paint, editor.Strength) = (Paint.Earth, 2);
        Use(Tool.Paint, new(-12, 0, 5), new(6, 0, 3), 2.5f);
        (editor.Paint, editor.Radius) = (Paint.Meadow, 4);
        Use(Tool.Paint, new(-9, 0, -7), new(-7, 0, -8), 0.8f);
        editor.Paint = Paint.Sand;
        Use(Tool.Paint, new(4, 0, 9), new(6, 0, 10), 0.6f);
        editor.Radius = 4;
        Use(Tool.Lake, new(9, 0, 1), new(14, 0, -1), 0.5f);
        editor.RiverWidth = 3;
        Use(Tool.River, new(10, 0, 0), new(-9, 0, 9), 1);
        editor.Model = "birch";
        Use(Tool.Place, new(-6, 0, -4), new(-6, 0, -4), 0);
        editor.Model = "crate";
        Use(Tool.Place, new(2, 0, 0), new(2, 0, 0), 0);
        Use(Tool.Select, new(2, 0, 0), new(3, 0, -1), 0.3f);
    }
}

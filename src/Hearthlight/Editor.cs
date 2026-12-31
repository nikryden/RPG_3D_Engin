using System.Numerics;
using Axiom.Core.World;
using Axiom.Render;

internal enum Tool { Select, Place, Raise, Lower, Smooth, Flatten, Paint, Unpaint, Lake, River, Dry, Mud }

/// <summary>The tools of the in-game editor: what the mouse and keys do. The panels are in EditorPanel, lakes and rivers in EditorWater.</summary>
internal sealed partial class Editor(Game game, string path)
{
    private enum Drag { None, Brush, Move, Turn, Lift, Lake, River }

    private readonly WorldEditor changes = new(game.Map);
    private Drag drag;
    private Vector3 grabbed; // from the thing to the point where it was grabbed
    private float flattenTo, strokeTime;

    public WorldEditor Changes => changes;
    public Game Game => game;
    public Tool Tool { get; set; } = Tool.Select;
    public float Radius { get; set; } = 6;
    public float Strength { get; set; } = 1;
    public Paint Paint { get; set; }
    public string Model { get; set; } = "crate";
    public int? Selected { get; set; }
    /// <summary>A tree or rock that grows by itself. It becomes a placed thing when it is changed.</summary>
    public SceneryItem? SelectedScenery { get; private set; }
    public string Message { get; set; } = "";
    /// <summary>The start hour and weather are not part of undo, but they do need saving.</summary>
    public bool StartChanged { get; set; }
    public bool Unsaved => changes.Unsaved || StartChanged;
    /// <summary>The place under the mouse, if any.</summary>
    public Vector3? Hover { get; private set; }
    public bool IsBrush => Tool >= Tool.Raise;

    public Thing? Thing => Selected is { } id ? game.Map.Things.GetValueOrDefault(id)
        : SelectedScenery is { } s ? new(s.Model, s.Position.X, s.Position.Z, -s.Depth, s.Turn, s.Scale) : null;

    public void Update(GameWindow window, Gui gui, float aspect, float seconds)
    {
        MoveCamera(window, gui, seconds);
        Shortcuts(window);
        var ray = game.Camera.RayAt(window.Mouse, aspect);
        bool free = !gui.WantsMouse && !window.Captured;
        Point(ray, free || drag != Drag.None, window.LeftPressed && free, window.LeftDown, window.LeftReleased, window.Mouse, aspect, seconds);
        game.Landscape.Refresh(changes.Changed);
    }

    /// <summary>Uses the current tool along a line of sight. Also called directly by scripts.</summary>
    public void Point(Vector3 ray, bool active, bool pressed, bool down, bool released, Vector2 mouse, float aspect, float seconds)
    {
        var eye = game.Camera.Position;
        Hover = active ? game.Map.Terrain.Hit(eye, ray) : null;
        if (pressed) Press(eye, ray, mouse, aspect);
        else if (drag != Drag.None && down) Continue(eye, ray, seconds);
        if (released || !down) Release();
    }

    private void Press(Vector3 eye, Vector3 ray, Vector2 mouse, float aspect)
    {
        Release();
        if (IsBrush && Hover is { } ground)
        {
            if (Tool == Tool.Mud) { ChooseWater(new(ground.X, ground.Z)); return; }
            if (Tool is Tool.Lake or Tool.River) { StartWater(new(ground.X, ground.Z)); return; }
            (drag, flattenTo, strokeTime) = (Drag.Brush, ground.Y, 0);
            changes.Begin();
            return;
        }
        if (Tool == Tool.Place)
        {
            var (hit, _, _) = Pick(eye, ray, scenery: false);
            if (hit is null) return;
            var bounds = game.Models.Baked[Model].Bounds;
            // Models that are centered on their origin, such as a crate, have to be lifted onto the ground.
            bool loose = game.Models.Baked[Model] is { IsPlant: false, Mass: <= 45 };
            float lift = hit.Value.Y - game.Map.Terrain.Height(hit.Value.X, hit.Value.Z) + (loose ? 0.01f - bounds.Min.Y : 0);
            Select(changes.Add(new(Model, hit.Value.X, hit.Value.Z, lift, MathF.Round(Random.Shared.NextSingle() * 360), 1, loose)));
            return;
        }
        if (Tool != Tool.Select) return;

        // The handles of the selected thing come first, then things and trees in the world.
        if (Thing is not null)
            foreach (var (kind, place) in Handles())
                if (game.Camera.Project(place, aspect) is { } spot && ((spot - mouse) * new Vector2(aspect, 1)).Length() < 0.02f)
                {
                    drag = kind == Handle.Turn ? Drag.Turn : Drag.Lift;
                    changes.Begin();
                    return;
                }
        var (point, id, tree) = Pick(eye, ray, scenery: true);
        (Selected, SelectedScenery) = (id, tree);
        if (Thing is not { } thing || point is null) return;
        drag = Drag.Move;
        grabbed = OnPlane(eye, ray, game.Map.PositionOf(thing).Y) - game.Map.PositionOf(thing) ?? Vector3.Zero;
        changes.Begin();
    }

    private void Continue(Vector3 eye, Vector3 ray, float seconds)
    {
        if (drag is Drag.Lake or Drag.River)
        {
            if (Hover is { } place) ContinueWater(new(place.X, place.Z));
            return;
        }
        if (drag == Drag.Brush)
        {
            // Work in fixed steps, so a brush is equally strong at any frame rate.
            for (strokeTime = MathF.Min(strokeTime + seconds, 0.1f); strokeTime >= 1 / 60f; strokeTime -= 1 / 60f)
                if (Hover is { } at)
                    changes.Stroke(Tool switch
                    {
                        Tool.Raise => Brush.Raise, Tool.Lower => Brush.Lower, Tool.Smooth => Brush.Smooth,
                        Tool.Flatten => Brush.Flatten, Tool.Paint => Brush.Paint, Tool.Dry => Brush.Dry, _ => Brush.Unpaint,
                    }, new(at.X, at.Z), Radius, Strength, 1 / 60f, flattenTo, Paint);
            return;
        }
        if (Thing is not { } thing) return;
        var center = game.Map.PositionOf(thing);
        if (drag == Drag.Lift)
        {
            // Slide along an upright line through the thing.
            var towards = Vector3.Normalize((eye - center) with { Y = 0 });
            float along = Vector3.Dot(ray, towards);
            if (MathF.Abs(along) < 0.02f) return;
            float height = eye.Y + ray.Y * Vector3.Dot(center - eye, towards) / along;
            Change(thing with { Above = Math.Clamp(height - HandleHeight(thing) - (center.Y - thing.Above), -20, 60) });
            return;
        }
        if (OnPlane(eye, ray, center.Y) is not { } point) return;
        if (drag == Drag.Turn)
        {
            float degrees = MathF.Atan2(point.X - center.X, point.Z - center.Z) * 180 / MathF.PI;
            Change(thing with { Turn = MathF.Round((degrees + 360) % 360) });
        }
        else
        {
            var to = point - grabbed;
            if (Vector3.Distance(to, eye) < 400) Change(thing with { X = to.X, Z = to.Z });
        }
    }

    private void Release()
    {
        if (drag == Drag.None) return;
        if (drag == Drag.River) FinishRiver();
        drag = Drag.None;
        changes.End();
    }

    /// <summary>Ends whatever the mouse was doing, before going back to playing.</summary>
    public void Finish()
    {
        Release();
        game.Landscape.Refresh(changes.Changed);
    }

    /// <summary>Changes the selected thing. A tree that grew by itself is taken over first.</summary>
    public void Change(Thing thing)
    {
        if (thing == Thing) return;
        if (Selected is { } id) { changes.Set(id, thing); return; }
        if (SelectedScenery is { } tree) Select(changes.TakeOver(tree.Cell, thing));
    }

    public void Delete()
    {
        if (Selected is { } id) changes.Set(id, null);
        else if (SelectedScenery is { } tree) changes.Clear(tree.Cell);
        Select(null);
    }

    public void Copy()
    {
        if (Thing is { } thing) Select(changes.Add(thing with { X = thing.X + 1 }));
    }

    public void Select(int? id) => (Selected, SelectedScenery) = (id, null);

    public void Undo() { Release(); changes.Undo(); Select(null); ForgetWater(); }
    public void Redo() { Release(); changes.Redo(); Select(null); ForgetWater(); }

    public void Save()
    {
        Release();
        try
        {
            WorldFile.Save(game.Map, path);
            changes.MarkSaved();
            StartChanged = false;
            File.Delete(Backup);
            Message = $"Saved {Path.GetFileName(path)}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Message = $"Not saved: {e.Message}"; }
    }

    public string Backup => path + ".unsaved";

    /// <summary>Keeps unsaved work in a file next to the world when the game closes.</summary>
    public void Close()
    {
        Release();
        if (!Unsaved) return;
        WorldFile.Save(game.Map, Backup);
        Console.WriteLine($"unsaved changes were kept in {Backup}");
    }

    public enum Handle { Turn, Lift }

    /// <summary>Places of the round handles for turning and lifting the selected thing.</summary>
    public IEnumerable<(Handle Kind, Vector3 Place)> Handles()
    {
        if (Thing is not { } thing) yield break;
        var center = game.Map.PositionOf(thing);
        float turn = thing.Turn * MathF.PI / 180;
        yield return (Handle.Turn, center + new Vector3(MathF.Sin(turn), 0, MathF.Cos(turn)) * TurnRadius(thing));
        yield return (Handle.Lift, center + new Vector3(0, HandleHeight(thing), 0));
    }

    public float TurnRadius(Thing thing) =>
        new Vector2(Size(thing).X, Size(thing).Z).Length() / 2 + 0.06f * game.Camera.Distance;
    private float HandleHeight(Thing thing) =>
        (game.Models.Has(thing.Model) ? game.Models[thing.Model].Bounds.Max.Y * thing.Scale : 1) + 0.05f * game.Camera.Distance;
    private Vector3 Size(Thing thing) => game.Models.Has(thing.Model) ? game.Models[thing.Model].Bounds.Size * thing.Scale : Vector3.One;

    /// <summary>Finds the nearest thing, tree or ground along a line of sight.</summary>
    private (Vector3? Point, int? Thing, SceneryItem? Tree) Pick(Vector3 eye, Vector3 ray, bool scenery)
    {
        var point = game.Map.Terrain.Hit(eye, ray);
        float nearest = point is { } p ? Vector3.Distance(eye, p) : 1000;
        int? thing = null;
        SceneryItem? tree = null;
        foreach (var (id, t) in game.Map.Things)
            if (Reaches(t.Model, game.Map.PlaceOf(t))) (thing, tree) = (id, null);
        if (scenery)
        {
            var (cx, cz) = WorldMap.ChunkOf(game.Camera.Target.X, game.Camera.Target.Z);
            for (int z = cz - 3; z <= cz + 3; z++)
                for (int x = cx - 3; x <= cx + 3; x++)
                    foreach (var item in game.Landscape.SceneryNear((x, z)))
                        if (Reaches(item.Model, item.Transform)) (thing, tree) = (null, item);
        }
        return (point, thing, tree);

        bool Reaches(string model, Matrix4x4 place)
        {
            if (!game.Models.Has(model) || !Matrix4x4.Invert(place, out var inverse)) return false;
            // In the model's own space its box is not turned. The ray keeps its length there, so t is in meters.
            Vector3 from = Vector3.Transform(eye, inverse), along = Vector3.TransformNormal(ray, inverse);
            var bounds = game.Models[model].Bounds;
            Vector3 a = (bounds.Min - from) / along, b = (bounds.Max - from) / along;
            Vector3 low = Vector3.Min(a, b), high = Vector3.Max(a, b);
            float enter = MathF.Max(low.X, MathF.Max(low.Y, low.Z)), leave = MathF.Min(high.X, MathF.Min(high.Y, high.Z));
            if (enter > leave || enter < 0 || enter >= nearest) return false;
            (nearest, point) = (enter, eye + ray * enter);
            return true;
        }
    }

    private static Vector3? OnPlane(Vector3 eye, Vector3 ray, float height)
    {
        float t = (height - eye.Y) / ray.Y;
        return float.IsFinite(t) && t > 0 ? eye + ray * t : null;
    }

    private void MoveCamera(GameWindow window, Gui gui, float seconds)
    {
        var camera = game.Camera;
        camera.Yaw -= window.Look.X * 0.0035f;
        camera.Pitch = Math.Clamp(camera.Pitch + window.Look.Y * 0.0035f, 0.05f, 1.45f);
        if (!gui.WantsMouse) camera.Distance = Math.Clamp(camera.Distance * MathF.Pow(0.86f, window.Wheel), 2, 160);
        float Axis(Key plus, Key minus) => (window.IsDown(plus) ? 1 : 0) - (window.IsDown(minus) ? 1 : 0);
        float speed = (4 + camera.Distance * 0.9f) * (window.IsDown(Key.Run) ? 3 : 1);
        var target = camera.Target + game.FromCamera(Axis(Key.Right, Key.Left), Axis(Key.Forward, Key.Back)) * speed * seconds;
        float ground = game.Map.Terrain.Height(target.X, target.Z) + 1;
        camera.Target = target with { Y = float.Lerp(camera.Target.Y, ground, 1 - MathF.Exp(-seconds * 8)) };
    }

    /// <summary>Keys. While the map is open only those that do not belong to a tool.</summary>
    public void Shortcuts(GameWindow window, bool map = false)
    {
        if (window.WasPressed(Key.Undo)) Undo();
        if (window.WasPressed(Key.Redo)) Redo();
        if (window.WasPressed(Key.Save)) Save();
        if (map) { game.Landscape.Refresh(changes.Changed); return; }
        if (window.WasPressed(Key.Copy)) Copy();
        if (window.WasPressed(Key.Delete)) Delete();
        if (window.WasPressed(Key.Escape)) { Release(); Select(null); Tool = Tool.Select; }
        if (drag == Drag.None && Thing is { } thing && Tool == Tool.Select)
        {
            // 15 degrees per press.
            int turn = (window.WasPressed(Key.TurnLeft) ? 15 : 0) - (window.WasPressed(Key.Use) ? 15 : 0);
            if (turn != 0) Change(thing with { Turn = (thing.Turn + turn + 360) % 360 });
        }
    }
}

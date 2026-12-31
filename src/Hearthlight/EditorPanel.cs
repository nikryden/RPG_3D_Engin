using System.Numerics;
using Axiom.Core.World;
using ImGuiNET;

/// <summary>Everything the editor shows on screen: the panel, the brush circle and the handles.</summary>
internal static class EditorPanel
{
    private const uint Orange = 0xFF479EF2, White = 0xE0FFFFFF; // alpha, blue, green, red

    private static readonly (Tool Tool, string Name, string Help)[] Tools =
    [
        (Tool.Select, "Select", "Click a thing to select it, drag to move it.\nDrag the round handles to turn or lift it.\nQ and E turn, Delete removes, Ctrl+D copies."),
        (Tool.Place, "Place", "Click to place the chosen model.\nYou can also place things on top of others."),
        (Tool.Raise, "Raise", "Hold the left button to raise the ground."),
        (Tool.Lower, "Lower", "Hold the left button to lower the ground."),
        (Tool.Smooth, "Smooth", "Hold the left button to soften bumps."),
        (Tool.Flatten, "Flatten", "Makes the ground as high as the point where you start."),
        (Tool.Paint, "Paint", "Paints the ground with the chosen surface."),
        (Tool.Unpaint, "Unpaint", "Brings the natural ground back."),
        (Tool.Lake, "Lake", "Hold the left button and move to dig a lake and fill it.\nStart in a lake to make it larger."),
        (Tool.River, "River", "Hold the left button and draw a line.\nThe water runs to the lower end. Start or end in a lake to connect them."),
        (Tool.Dry, "Dry", "Takes water away. The ground keeps its shape."),
        (Tool.Mud, "Mud", "Click on a lake or a stream, then choose how muddy it is.\nA stream reaches from one lake to the next."),
    ];

    public static void Show(Editor editor, MapView view, float aspect, float scale)
    {
        if (!view.Open) DrawInWorld(editor, aspect, scale);

        ImGui.SetNextWindowPos(new(12 * scale, 12 * scale));
        ImGui.SetNextWindowSize(new(290 * scale, 0));
        ImGui.Begin("World editor", ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse);
        ToolButtons(editor, view);
        ImGui.Separator();
        if (view.Open) MapPanel.Show(editor, view, scale);
        else if (editor.IsBrush) BrushOptions(editor);
        else if (editor.Tool == Tool.Place) ModelList(editor, scale);
        else SelectedThing(editor);
        ImGui.Separator();
        WorldOptions(editor);
        ImGui.End();

        if (!view.Open) Hint("Right button: look    WASD: move    Wheel: zoom    M: map    F1: play from here", scale);
    }

    /// <summary>One line of text at the bottom of the screen. Line 1 is above line 0.</summary>
    public static void Hint(string text, float scale, int line = 0)
    {
        var size = ImGui.GetIO().DisplaySize;
        ImGui.SetNextWindowPos(new(size.X / 2, size.Y - (24 + 44 * line) * scale), ImGuiCond.Always, new(0.5f, 1));
        ImGui.SetNextWindowBgAlpha(0.55f);
        ImGui.Begin($"hint{line}", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoInputs | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings);
        ImGui.TextUnformatted(text);
        ImGui.End();
    }

    private static void ToolButtons(Editor editor, MapView view)
    {
        float width = (ImGui.GetContentRegionAvail().X - 3 * ImGui.GetStyle().ItemSpacing.X) / 4;
        for (int i = 0; i < Tools.Length; i++)
        {
            var (tool, name, help) = Tools[i];
            if (i % 4 != 0) ImGui.SameLine();
            bool active = editor.Tool == tool && !view.Open;
            if (active) ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetStyle().Colors[(int)ImGuiCol.ButtonActive]);
            if (ImGui.Button(name, new(width, 0)))
            {
                editor.Tool = tool;
                view.Toggle(false, true);
            }
            if (active) ImGui.PopStyleColor();
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(help);
        }
    }

    private static void BrushOptions(Editor editor)
    {
        if (editor.Tool == Tool.Mud) { MudOptions(editor); return; }
        float radius = editor.Radius, strength = editor.Strength, width = editor.RiverWidth, depth = editor.Depth;
        if (editor.Tool == Tool.River)
        {
            if (ImGui.SliderFloat("Width", ref width, 2, 24, "%.1f m", ImGuiSliderFlags.Logarithmic | ImGuiSliderFlags.NoInput)) editor.RiverWidth = width;
        }
        else if (ImGui.SliderFloat("Size", ref radius, 1, 40, "%.1f m", ImGuiSliderFlags.Logarithmic | ImGuiSliderFlags.NoInput)) editor.Radius = radius;
        if (editor.Tool is Tool.Lake or Tool.River)
        {
            if (ImGui.SliderFloat("Depth", ref depth, 0.3f, 8, "%.1f m", ImGuiSliderFlags.Logarithmic | ImGuiSliderFlags.NoInput)) editor.Depth = depth;
            return;
        }
        if (editor.Tool == Tool.Dry) return;
        if (ImGui.SliderFloat("Strength", ref strength, 0.1f, 4, "%.1f", ImGuiSliderFlags.Logarithmic | ImGuiSliderFlags.NoInput)) editor.Strength = strength;
        if (editor.Tool != Tool.Paint) return;
        foreach (var paint in Enum.GetValues<Paint>())
        {
            if ((int)paint % 3 != 0) ImGui.SameLine();
            if (ImGui.RadioButton(paint.ToString(), editor.Paint == paint)) editor.Paint = paint;
        }
    }

    private static void MudOptions(Editor editor)
    {
        if (editor.ChosenWater is not { } water) { ImGui.TextDisabled("Click on a lake or a stream"); return; }
        float mud = editor.ChosenMud ?? editor.Game.Map.Mud;
        ImGui.TextUnformatted(water.Flows ? "This stream" : "This lake");
        bool changed = ImGui.SliderFloat("Mud", ref mud, 0, 1, mud < 0.05f ? "clear" : "%.2f", ImGuiSliderFlags.NoInput);
        // One drag of the slider is one step for undo.
        if (ImGui.IsItemActivated()) editor.Changes.Begin();
        if (changed) editor.MuddyChosen(MathF.Round(mud, 2));
        if (ImGui.IsItemDeactivated()) editor.Changes.End();
        ImGui.BeginDisabled(editor.ChosenMud is null);
        if (ImGui.Button("Like all other water")) editor.MuddyChosen(null);
        ImGui.EndDisabled();
    }

    private static void ModelList(Editor editor, float scale)
    {
        if (!ImGui.BeginListBox("##models", new(-1, 150 * scale))) return;
        foreach (string name in editor.Game.Models.Placeable)
            if (ImGui.Selectable(name, editor.Model == name)) editor.Model = name;
        ImGui.EndListBox();
    }

    private static void SelectedThing(Editor editor)
    {
        if (editor.Thing is not { } thing) { ImGui.TextDisabled("Nothing selected"); return; }
        ImGui.TextUnformatted($"{thing.Model}{(editor.Selected is null ? " (grows here by itself)" : "")}");
        float turn = thing.Turn, above = thing.Above, size = thing.Scale;
        bool loose = thing.Loose;
        // One drag of a slider is one step for undo.
        void Track()
        {
            if (ImGui.IsItemActivated()) editor.Changes.Begin();
            if (ImGui.IsItemDeactivated()) editor.Changes.End();
        }
        bool changed = ImGui.SliderFloat("Turn", ref turn, 0, 360, "%.0f deg", ImGuiSliderFlags.NoInput);
        Track();
        changed |= ImGui.SliderFloat("Height", ref above, -3, 10, "%.2f m", ImGuiSliderFlags.NoInput);
        Track();
        changed |= ImGui.SliderFloat("Scale", ref size, 0.2f, 5, "%.2f", ImGuiSliderFlags.Logarithmic | ImGuiSliderFlags.NoInput);
        Track();
        changed |= ImGui.Checkbox("Loose (can be pushed and carried)", ref loose);
        if (changed) editor.Change(thing with { Turn = turn, Above = above, Scale = size, Loose = loose });
        if (loose && editor.Game.Models.Baked.TryGetValue(thing.Model, out var model))
            ImGui.TextDisabled(FormattableString.Invariant($"{model.Mass * size * size * size:0.0} kg"));
        if (ImGui.Button("Copy")) editor.Copy();
        ImGui.SameLine();
        if (ImGui.Button("Delete")) editor.Delete();
    }

    private static void WorldOptions(Editor editor)
    {
        var map = editor.Game.Map;
        float hour = map.Hour;
        if (ImGui.SliderFloat("Hour", ref hour, 0, 23.99f, $"{(int)hour:00}:{hour % 1 * 60:00}", ImGuiSliderFlags.NoInput)) (map.Hour, editor.StartChanged) = (hour, true);

        // The season, how far it has come, and how many days it takes.
        int season = (int)Year.SeasonAt(map.Year);
        string[] seasons = Enum.GetNames<Season>();
        if (ImGui.Combo("Season", ref season, seasons, seasons.Length)) (map.Year, editor.StartChanged) = (Year.At((Season)season, Year.PartAt(map.Year)), true);
        float part = Year.PartAt(map.Year);
        if (ImGui.SliderFloat("Early or late", ref part, 0, 1, part < 0.33f ? "early" : part < 0.67f ? "middle" : "late", ImGuiSliderFlags.NoInput))
            (map.Year, editor.StartChanged) = (Year.At((Season)season, part), true);
        int days = map.SeasonDays;
        if (ImGui.SliderInt("Days in a season", ref days, 1, 90)) (map.SeasonDays, editor.StartChanged) = (Math.Clamp(days, 1, 90), true);

        int weather = (int)map.Weather;
        string[] kinds = Enum.GetNames<WeatherKind>();
        if (ImGui.Combo("Weather", ref weather, kinds, kinds.Length)) (map.Weather, editor.StartChanged) = ((WeatherKind)weather, true);
        ImGui.TextDisabled(editor.Game.Date(map.Hour));

        float mud = map.Mud;
        if (ImGui.SliderFloat("Mud in all water", ref mud, 0, 1, "%.2f"))
        {
            editor.Changes.MuddyWorld(MathF.Round(mud, 2));
            editor.StartChanged = true;
        }

        void Button(string name, bool enabled, Action action)
        {
            ImGui.BeginDisabled(!enabled);
            if (ImGui.Button(name)) action();
            ImGui.EndDisabled();
        }
        Button("Undo", editor.Changes.CanUndo, editor.Undo);
        ImGui.SameLine();
        Button("Redo", editor.Changes.CanRedo, editor.Redo);
        ImGui.SameLine();
        Button(editor.Unsaved ? "Save *" : "Save", editor.Unsaved, editor.Save);
        string message = editor.Game.Models.Message is { Length: > 0 } m ? m : editor.Message;
        if (message.Length > 0) ImGui.TextWrapped(message);
    }

    private static void DrawInWorld(Editor editor, float aspect, float scale)
    {
        var camera = editor.Game.Camera;
        var size = ImGui.GetIO().DisplaySize;
        var canvas = ImGui.GetBackgroundDrawList();
        Vector2? Spot(Vector3 p) => camera.Project(p, aspect) * size;
        void Line(Vector3 a, Vector3 b, uint color)
        {
            if (Spot(a) is { } from && Spot(b) is { } to) canvas.AddLine(from, to, color, 1.8f * scale);
        }
        void Circle(Func<float, Vector3> point, uint color)
        {
            const int parts = 48;
            for (int i = 0; i < parts; i++) Line(point(MathF.Tau * i / parts), point(MathF.Tau * (i + 1) / parts), color);
        }

        // On the ground, or on the water where there is some.
        Vector3 OnTop(float x, float z)
        {
            var terrain = editor.Game.Map.Terrain;
            return new(x, MathF.Max(terrain.Height(x, z), terrain.WaterAt(x, z)?.Level ?? float.MinValue) + 0.06f, z);
        }

        if (editor.IsBrush && editor.Hover is { } center)
        {
            float brush = editor.Tool switch { Tool.River => editor.RiverWidth / 2, Tool.Mud => 0.5f, _ => editor.Radius };
            Circle(a => OnTop(center.X + MathF.Cos(a) * brush, center.Z + MathF.Sin(a) * brush), White);
        }
        for (int i = 1; i < editor.RiverLine.Count; i++)
            Line(OnTop(editor.RiverLine[i - 1].X, editor.RiverLine[i - 1].Y), OnTop(editor.RiverLine[i].X, editor.RiverLine[i].Y), 0xFFE0A040);

        if (editor.Thing is not { } thing || !editor.Game.Models.Has(thing.Model)) return;
        var place = editor.Game.Map.PlaceOf(thing);
        var bounds = editor.Game.Models[thing.Model].Bounds;
        Vector3 Corner(int i) => Vector3.Transform(bounds.Min + bounds.Size * new Vector3(i & 1, i >> 1 & 1, i >> 2), place);
        for (int i = 0; i < 8; i++)
            for (int axis = 1; axis < 8; axis <<= 1)
                if ((i & axis) == 0) Line(Corner(i), Corner(i | axis), Orange);
        if (editor.Tool != Tool.Select) return;

        var middle = place.Translation;
        float radius = editor.TurnRadius(thing);
        Circle(a => middle + new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * radius, 0x80FFFFFF);
        foreach (var (_, handle) in editor.Handles())
        {
            Line(middle, handle, 0x80FFFFFF);
            if (Spot(handle) is not { } spot) continue;
            canvas.AddCircleFilled(spot, 7 * scale, Orange);
            canvas.AddCircle(spot, 7 * scale, White, 0, 1.5f * scale);
        }
    }
}

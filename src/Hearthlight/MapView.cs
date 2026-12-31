using System.Numerics;
using Axiom.Core.Charts;
using Axiom.Core.Imaging;
using Axiom.Render;
using ImGuiNET;

/// <summary>
/// The map on the screen: a parchment while playing, and a survey while building. It is drawn on another thread, and the
/// last picture stays until the next one is ready.
/// </summary>
internal sealed class MapView(Game game, Gui gui)
{
    private const float Nearest = 60, Furthest = 4000;

    private ChartArea wanted, shown;
    private (ChartArea Area, int Height, int Version, ChartStyle Style) asked;
    private Task<Image>? work;
    private (ChartArea Area, ChartStyle Style) working;
    private ChartStyle shownStyle;
    private nint picture;
    private float quiet;
    private Vector2? pressed;
    private bool moved, movesName;

    public bool Open { get; private set; }
    /// <summary>The name that is being changed.</summary>
    public int? Name { get; set; }
    public ChartArea Area => wanted;

    public void Toggle(bool open, bool building)
    {
        (Open, pressed, Name) = (open, null, null);
        if (!open) return;
        wanted = ChartArea.Of(game.Map);
        if (building && game.Camera.Target is var t && !Holds(wanted, new(t.X, t.Z))) wanted = wanted with { Middle = new(t.X, t.Z) };
    }

    private static bool Holds(ChartArea area, Vector2 place) => area.On(place) is { X: > 0.08f and < 0.92f, Y: > 0.08f and < 0.92f };

    /// <summary>The map while playing. The wheel looks closer at the place where the player is.</summary>
    public void ShowParchment(float wheel, float seconds, bool wait = false)
    {
        var size = ImGui.GetIO().DisplaySize;
        var player = game.World.Player;
        var here = new Vector2(player.Position.X, player.Position.Z);
        var whole = ChartArea.Of(game.Map);
        float high = Math.Clamp(wanted.High * MathF.Pow(0.8f, wheel), Nearest, whole.High);
        // All of it when it holds the player, or else the land around them. It does not slide along with every step.
        if (high >= whole.High * 0.99f && Holds(whole, here)) wanted = whole;
        else if (wheel != 0 || high != wanted.High || !Holds(wanted, here)) wanted = new(here, high * whole.Wide / whole.High, high);

        float tall = MathF.Min(size.Y * 0.94f, size.X * 0.94f * wanted.High / wanted.Wide);
        var paper = new Vector2(tall * wanted.Wide / wanted.High, tall);
        var corner = Vector2.Round((size - paper) / 2);
        Renew(ChartStyle.Parchment, (int)tall, 0, seconds, wait);

        var canvas = ImGui.GetBackgroundDrawList();
        canvas.AddRectFilled(Vector2.Zero, size, 0x70000000);
        Sheet(canvas, corner, paper);
        if (picture == 0) return;
        // Where the player is and looks, in red ink.
        var at = corner + shown.On(here) * paper;
        var way = new Vector2(MathF.Sin(player.Facing), MathF.Cos(player.Facing));
        var side = new Vector2(-way.Y, way.X);
        float u = tall / 1000;
        Vector2[] arrow = [at + way * 17 * u, at - way * 9 * u + side * 9 * u, at - way * 4 * u, at - way * 9 * u - side * 9 * u];
        foreach (var (grow, color) in (ReadOnlySpan<(float, uint)>)[(1.35f, 0xD0A8D4E6), (1, 0xF0201F9E)])
        {
            Vector2 P(int i) => at + (arrow[i] - at) * grow;
            canvas.AddTriangleFilled(P(0), P(1), P(2), color);
            canvas.AddTriangleFilled(P(0), P(2), P(3), color);
        }
    }

    /// <summary>The map while building: drag to move it, turn the wheel to zoom, click to go there. Names can be dragged.</summary>
    public void ShowSurvey(Editor editor, float seconds, bool wait = false)
    {
        float scale = gui.Scale;
        var corner = new Vector2(314 * scale, 12 * scale);
        var paper = ImGui.GetIO().DisplaySize - corner - new Vector2(12 * scale);
        if (paper.X < 100 || paper.Y < 100) return;
        wanted = wanted with { Wide = wanted.High * paper.X / paper.Y };

        ImGui.SetNextWindowPos(corner);
        ImGui.SetNextWindowSize(paper);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.Begin("map", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoBringToFrontOnFocus);
        ImGui.PopStyleVar();
        ImGui.InvisibleButton("sheet", paper);
        var mouse = (ImGui.GetIO().MousePos - corner) / paper;
        if (ImGui.IsItemHovered() || pressed is not null) Steer(editor, mouse, paper, ImGui.IsItemHovered());
        Renew(ChartStyle.Survey, (int)paper.Y, editor.Changes.Version, seconds, wait);

        var canvas = ImGui.GetWindowDrawList();
        canvas.PushClipRect(corner, corner + paper, true);
        Sheet(canvas, corner, paper);
        // The place where the camera is, and which way it looks.
        var target = new Vector2(game.Camera.Target.X, game.Camera.Target.Z);
        var ahead = game.FromCamera(0, 1);
        Vector2 eye = corner + wanted.On(target) * paper, way = Vector2.Normalize(new(ahead.X, ahead.Z)), side = new(-way.Y, way.X);
        canvas.AddTriangleFilled(eye, eye + (way * 34 + side * 17) * scale, eye + (way * 34 - side * 17) * scale, 0x50479EF2);
        canvas.AddCircleFilled(eye, 5 * scale, 0xFF479EF2);
        if (Name is { } id && game.Map.Names.TryGetValue(id, out var name))
            canvas.AddCircle(corner + wanted.On(new(name.X, name.Z)) * paper, 15 * scale, 0xFF479EF2, 0, 2.5f * scale);
        canvas.PopClipRect();
        if (ImGui.IsItemHovered())
        {
            var p = wanted.From(mouse);
            string water = game.Map.Terrain.WaterAt(p.X, p.Y) is { } w && w.Level - game.Map.Terrain.Height(p.X, p.Y) is > 0 and var deep ? FormattableString.Invariant($", water {deep:0.0} m deep") : "";
            EditorPanel.Hint(FormattableString.Invariant($"x {p.X:0}  z {p.Y:0}  height {game.Map.Terrain.Height(p.X, p.Y):0.0} m{water}    Click: go there    Drag: move the map    Wheel: zoom"), scale);
        }
        ImGui.End();
    }

    private void Steer(Editor editor, Vector2 mouse, Vector2 paper, bool over)
    {
        var io = ImGui.GetIO();
        if (over && io.MouseWheel != 0)
        {
            // What is under the mouse stays there.
            var fixedAt = wanted.From(mouse);
            float high = Math.Clamp(wanted.High * MathF.Pow(0.8f, io.MouseWheel), Nearest, Furthest);
            wanted = new(wanted.Middle, high * paper.X / paper.Y, high);
            wanted = wanted with { Middle = wanted.Middle + fixedAt - wanted.From(mouse) };
        }
        if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            (pressed, moved) = (mouse, false);
            bool Near(int id) => game.Map.Names.TryGetValue(id, out var n) && ((wanted.On(new(n.X, n.Z)) - mouse) * paper).Length() < 18 * gui.Scale;
            int hit = game.Map.Names.Keys.FirstOrDefault(Near, -1);
            if (movesName = hit >= 0) Name = hit;
        }
        if (pressed is not { } from) return;
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (!moved && ((mouse - from) * paper).Length() < 5 * gui.Scale) return;
            if (!moved && movesName) editor.Changes.Begin();
            moved = true;
            if (!movesName) wanted = wanted with { Middle = wanted.Middle + wanted.From(from) - wanted.From(mouse) };
            else if (Name is { } id && game.Map.Names.TryGetValue(id, out var name))
            {
                var place = wanted.From(mouse);
                editor.Changes.SetName(id, name with { X = MathF.Round(place.X, 1), Z = MathF.Round(place.Y, 1) });
            }
            pressed = mouse;
            return;
        }
        pressed = null;
        if (moved && movesName) editor.Changes.End();
        if (moved || movesName) return;
        var goal = wanted.From(mouse);
        game.Camera.Target = new(goal.X, game.Map.Terrain.Height(goal.X, goal.Y) + 1, goal.Y);
        Toggle(false, true);
    }

    /// <summary>Puts the last picture where its land is now, also while the next one is being drawn.</summary>
    private void Sheet(ImDrawListPtr canvas, Vector2 corner, Vector2 paper)
    {
        bool survey = asked.Style == ChartStyle.Survey;
        if (survey) canvas.AddRectFilled(corner, corner + paper, 0xFFD4EBF2);
        if (picture == 0 || shownStyle != asked.Style)
        {
            canvas.AddText(corner + paper / 2 - ImGui.CalcTextSize("Drawing the map") / 2, survey ? 0xFF303A45 : 0xE0FFFFFF, "Drawing the map");
            return;
        }
        // A parchment is always the whole sheet. A survey slides and grows with the mouse.
        if (!survey) canvas.AddImage(picture, corner, corner + paper);
        else canvas.AddImage(picture, corner + wanted.On(shown.From(Vector2.Zero)) * paper, corner + wanted.On(shown.From(Vector2.One)) * paper);
    }

    private void Renew(ChartStyle style, int height, int version, float seconds, bool wait)
    {
        if (work is { IsCompleted: true } || wait && work is not null)
        {
            var image = work.GetAwaiter().GetResult();
            if (picture != 0) gui.Remove(picture);
            (picture, shown, shownStyle, work) = (gui.Add(image), working.Area, working.Style, null);
        }
        var now = (wanted, Math.Clamp(height, 200, 3000), version, style);
        quiet = now == asked ? quiet + seconds : 0;
        bool first = shownStyle != style || picture == 0;
        if (now != asked) (asked, pending) = (now, true);
        // Waits until the mouse rests for a moment.
        if (!pending || work is not null || !first && !wait && quiet < 0.12f) return;
        pending = false;
        working = (wanted, style);
        var draw = Chart.Prepare(game.Map, wanted, asked.Height, style, game.RoomIn);
        work = Task.Run(draw);
        if (wait) Renew(style, height, version, seconds, wait);
    }

    private bool pending;
}

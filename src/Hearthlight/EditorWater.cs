using System.Numerics;
using Axiom.Core.World;

/// <summary>Drawing lakes and rivers with the mouse, and choosing how muddy each of them is.</summary>
internal sealed partial class Editor
{
    private readonly List<Vector2> riverLine = [];
    private Vector2 lakeAt;
    private float lakeLevel;

    /// <summary>For new lakes and rivers, in meters.</summary>
    public float Depth { get; set; } = 1.8f;
    public float RiverWidth { get; set; } = 6;
    /// <summary>The river that is being drawn, as X and Z.</summary>
    public IReadOnlyList<Vector2> RiverLine => riverLine;

    /// <summary>The lake or stream that was clicked, whose mud can be changed.</summary>
    public WaterBody? ChosenWater { get; private set; }
    /// <summary>How muddy it is, or null when it is like all water in the world.</summary>
    public float? ChosenMud => ChosenWater is { } water ? game.Map.Terrain.Edits.MudAt(water.Points[0].X, water.Points[0].Z) : null;

    public void ChooseWater(Vector2 at)
    {
        ChosenWater = WaterBody.At(game.Map.Terrain.Edits, at);
        Message = ChosenWater is null ? "Click on a lake or a stream" : "";
    }

    /// <summary>The land may have changed since.</summary>
    private void ForgetWater() => ChosenWater = ChosenWater is { } water ? WaterBody.At(game.Map.Terrain.Edits, new(water.Points[0].X, water.Points[0].Z)) : null;

    public void MuddyChosen(float? mud)
    {
        if (ChosenWater is { } water && mud != ChosenMud) changes.Muddy(water, mud);
    }

    private void StartWater(Vector2 at)
    {
        changes.Begin();
        drag = Tool == Tool.Lake ? Drag.Lake : Drag.River;
        if (drag == Drag.River) { riverLine.Add(at); return; }
        lakeLevel = WaterShaper.LevelAt(game.Map.Terrain, at);
        WidenLake(at);
    }

    private void ContinueWater(Vector2 at)
    {
        if (drag == Drag.Lake && Vector2.Distance(at, lakeAt) > MathF.Max(Radius * 0.12f, 0.5f)) WidenLake(at);
        if (drag == Drag.River && Vector2.Distance(at, riverLine[^1]) > 0.5f) riverLine.Add(at);
    }

    private void WidenLake(Vector2 at)
    {
        lakeAt = at;
        changes.Reshape(WaterShaper.Lake(game.Map.Terrain, at, Radius, Depth, lakeLevel));
    }

    /// <summary>The whole line is needed to know which end is higher, so a river appears when the button is let go.</summary>
    private void FinishRiver()
    {
        var river = WaterShaper.River(game.Map.Terrain, riverLine, RiverWidth, Depth);
        Message = river.Length > 0 ? "" : "Draw a longer line for a river";
        changes.Reshape(river);
        riverLine.Clear();
    }
}

using System.Numerics;
using Axiom.Core.World;

/// <summary>Drawing lakes and rivers with the mouse.</summary>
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

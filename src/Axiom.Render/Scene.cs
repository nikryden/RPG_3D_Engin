using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Render;

/// <summary>Everything to draw in one frame.</summary>
public sealed class Scene
{
    internal List<(GpuModel Model, Matrix4x4 World)> Items { get; } = [];

    public Daylight Light { get; set; } = Daylight.Studio;
    /// <summary>Draw the sky. Without it the background is one flat color.</summary>
    public bool Sky { get; set; }
    /// <summary>Distance in meters where fog hides most of the world. 0 is no fog.</summary>
    public float Fog { get; set; }
    /// <summary>Seconds, for things that move by themselves such as clouds.</summary>
    public float Time { get; set; }

    public void Add(GpuModel model, Matrix4x4 world) => Items.Add((model, world));
    public void Clear() => Items.Clear();
}

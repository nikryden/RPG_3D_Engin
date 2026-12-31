using Axiom.Core.Imaging;
using Axiom.Render;

/// <summary>Takes pictures while a scene plays, every frame drawn as in the real game, and puts them side by side.</summary>
internal sealed class Film(Game game, Renderer renderer, int frames, int from, int steps, int width, int height, float turn)
{
    private const int Columns = 6;
    private readonly List<Image> pictures = [];

    /// <summary>Call after each step of the scene.</summary>
    public void Step(int step)
    {
        // The camera may look from the side, but the scene still goes where it looked at first.
        game.Camera.Yaw += turn;
        bool wanted = pictures.Count < frames && step >= from + pictures.Count * (steps - 1 - from) / Math.Max(frames - 1, 1);
        game.ComposePlay(1, 1 / 60f, wait: wanted);
        if (wanted) pictures.Add(renderer.Capture(game.Scene, game.Camera, width, height));
        game.Camera.Yaw -= turn;
    }

    public void Save(string path)
    {
        int columns = Math.Min(Columns, pictures.Count), rows = (pictures.Count + columns - 1) / columns;
        var all = new byte[columns * width * rows * height * 4];
        for (int i = 0; i < pictures.Count; i++)
            for (int y = 0; y < height; y++)
                pictures[i].Rgba.AsSpan(y * width * 4, width * 4).CopyTo(all.AsSpan(((i / columns * height + y) * columns + i % columns) * width * 4));
        new Image(columns * width, rows * height, all).SavePng(path);
    }
}

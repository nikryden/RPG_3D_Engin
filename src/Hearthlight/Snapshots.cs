using System.Globalization;
using Axiom.Core;
using Axiom.Core.Imaging;
using Axiom.Render;

/// <summary>Takes pictures of the game, without panels and hints, into the pictures folder of the user.</summary>
internal static class Snapshots
{
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Hearthlight");

    /// <summary>Photographs what the camera sees. Saving takes a moment and goes on in the background; the answer says what to tell the player.</summary>
    public static Task<string> Take(Renderer renderer, Scene scene, OrbitCamera camera, int width, int height)
    {
        var gui = renderer.Gui;
        renderer.Gui = null;
        var picture = renderer.Capture(scene, camera, width, height);
        renderer.Gui = gui;
        return Task.Run(() => Save(picture, Folder));
    }

    internal static string Save(Image picture, string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string name = "Hearthlight " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture), path = Path.Combine(folder, name + ".png");
            // Several pictures within a second all stay.
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{name} ({i}).png");
            picture.SavePng(path);
            return $"Picture saved: {path}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"The picture could not be saved: {e.Message}";
        }
    }
}

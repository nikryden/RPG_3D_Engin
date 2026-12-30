/// <summary>Finds the content folder next to the program, or above it while developing.</summary>
internal static class Content
{
    public static string Root { get; } = FindRoot();

    public static string Find(string name) => Path.Combine(Root, name);

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string path = Path.Combine(folder.FullName, "content");
            if (Directory.Exists(Path.Combine(path, "models"))) return path;
        }
        throw new DirectoryNotFoundException("the content folder was not found");
    }
}

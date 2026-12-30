/// <summary>Finds the content folder next to the program, or above it while developing.</summary>
internal static class Content
{
    public static string Find(string name)
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string path = Path.Combine(folder.FullName, "content", name);
            if (File.Exists(path)) return path;
        }
        throw new FileNotFoundException($"content/{name} was not found");
    }
}

using Axiom.Core.Meshing;

internal static class Repo
{
    public static string Model(string name)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "Axiom.slnx"))) folder = folder.Parent;
        return Path.Combine(folder.FullName, "content", "models", name + ".sdf");
    }

    public static BakedModel Crate { get; } = BakedModel.Load(Model("crate"), levels: false);
    public static BakedModel Lantern { get; } = BakedModel.Load(Model("lantern"), levels: false);
}

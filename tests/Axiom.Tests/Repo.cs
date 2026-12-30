using Axiom.Core.Meshing;

internal static class Repo
{
    public static string Root { get; } = FindRoot();

    public static string Model(string name) => Path.Combine(Root, "content", "models", name + ".sdf");

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "Axiom.slnx"))) folder = folder.Parent;
        return folder.FullName;
    }

    public static BakedModel Crate { get; } = BakedModel.Load(Model("crate"), levels: false);
    public static BakedModel Lantern { get; } = BakedModel.Load(Model("lantern"), levels: false);
}

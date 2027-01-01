using Axiom.Core.Meshing;

internal static class Repo
{
    public static string Root { get; } = FindRoot();

    public static string Model(string name) => Path.Combine(Root, "content", "models", name + ".sdf");

    /// <summary>For tests with whole villages. Finished models are kept beside the tests until the engine or the model changes.</summary>
    public static BakedModel Baked(string name) => BakedModel.Load(Model(name), Path.Combine(AppContext.BaseDirectory, "model-cache"), levels: false);

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "Axiom.slnx"))) folder = folder.Parent;
        return folder.FullName;
    }

    public static BakedModel Crate { get; } = BakedModel.Load(Model("crate"), levels: false);
    public static BakedModel Lantern { get; } = BakedModel.Load(Model("lantern"), levels: false);
}

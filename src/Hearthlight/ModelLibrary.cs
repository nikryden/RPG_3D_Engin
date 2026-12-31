using System.Collections.Concurrent;
using System.Diagnostics;
using Axiom.Core.Meshing;
using Axiom.Core.Sdf;
using Axiom.Render;

/// <summary>All models in content/models, by file name. A model that is saved while the game runs is replaced at once.</summary>
internal sealed class ModelLibrary : IDisposable
{
    private readonly GpuDevice device;
    private readonly string folder = Content.Find("models"), kept = Path.Combine(AppContext.BaseDirectory, "model-cache");
    private readonly Dictionary<string, BakedModel> baked = [];
    private readonly Dictionary<string, GpuModel> graphics = [];
    private readonly Dictionary<string, Task<BakedModel>> loading = [];
    private readonly ConcurrentDictionary<string, long> touched = [];
    private readonly FileSystemWatcher watcher;

    public IReadOnlyDictionary<string, BakedModel> Baked => baked;
    public GpuModel this[string name] => graphics[name];
    /// <summary>Models that can be placed. Those in subfolders are parts of something else.</summary>
    public IEnumerable<string> Placeable => baked.Keys.Where(n => !n.Contains('/')).Order();
    /// <summary>What happened at the last reload, for the editor to show.</summary>
    public string Message { get; private set; } = "";

    public ModelLibrary(GpuDevice device)
    {
        this.device = device;
        var names = Directory.GetFiles(folder, "*.sdf", SearchOption.AllDirectories).Select(NameOf).ToList();
        foreach (var (name, model) in names.AsParallel().Select(n => (n, BakedModel.Load(PathOf(n), kept))).ToList()) Put(name, model);

        watcher = new(folder, "*.sdf") { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
        void Touch(string path) => touched[NameOf(path)] = Stopwatch.GetTimestamp();
        watcher.Changed += (_, e) => Touch(e.FullPath);
        watcher.Created += (_, e) => Touch(e.FullPath);
        watcher.Renamed += (_, e) => Touch(e.FullPath);
        watcher.EnableRaisingEvents = true;
    }

    public bool Has(string name) => graphics.ContainsKey(name);

    /// <summary>Call every frame. Returns the names of models that were replaced.</summary>
    public IReadOnlyList<string> Update()
    {
        List<string>? replaced = null;
        foreach (var (name, when) in touched)
        {
            // Programs often save a file in several steps, so wait until it has been quiet for a moment.
            if (Stopwatch.GetElapsedTime(when).TotalMilliseconds < 150 || loading.ContainsKey(name)) continue;
            touched.TryRemove(new(name, when));
            if (!File.Exists(PathOf(name))) continue;
            string changed = Path.GetFullPath(PathOf(name));
            // A window that changes changes every house it is in.
            foreach (string user in baked.Keys.Where(n => n != name && File.Exists(PathOf(n)) && ModelParser.UsedBy(PathOf(n)).Contains(changed))) touched.TryAdd(user, when);
            loading[name] = Task.Run(() => BakedModel.Load(PathOf(name), kept));
        }
        foreach (var (name, task) in loading)
        {
            if (!task.IsCompleted) continue;
            loading.Remove(name);
            if (task.IsCompletedSuccessfully)
            {
                Put(name, task.Result);
                Message = $"{name} reloaded";
                (replaced ??= []).Add(name);
            }
            // A mistake in the file keeps the old model on screen.
            else Message = $"{name}: {task.Exception!.InnerException!.Message}";
        }
        return replaced ?? [];
    }

    private void Put(string name, BakedModel model)
    {
        var fresh = new GpuModel(device, model);
        if (graphics.TryGetValue(name, out var old)) old.Dispose();
        (baked[name], graphics[name]) = (model, fresh);
    }

    private string NameOf(string path) => Path.GetRelativePath(folder, path)[..^4].Replace('\\', '/');
    private string PathOf(string name) => Path.Combine(folder, name + ".sdf");

    public void Dispose()
    {
        watcher.Dispose();
        foreach (var model in graphics.Values) model.Dispose();
    }
}

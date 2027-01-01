using System.Numerics;
using Axiom.Core.Meshing;
using JoltPhysicsSharp;
using JoltMesh = JoltPhysicsSharp.MeshShapeSettings;
using Mesh = Axiom.Core.Meshing.Mesh;

namespace Axiom.Sim;

/// <summary>Which things can touch each other.</summary>
internal static class Layers
{
    public static readonly ObjectLayer Ground = 0, Loose = 1, Carried = 2, Walker = 3, Person = 4;
    public const int Count = 5;
}

/// <summary>Wraps the Jolt physics library. The rest of the engine never sees Jolt types.</summary>
public sealed class Physics : IDisposable
{
    public const float Step = 1 / 60f;
    public const float Gravity = 14; // a little above real, which feels less floaty in third person

    private static readonly Lock StartLock = new();
    private static bool started;

    internal PhysicsSystem System { get; }
    internal TempAllocator Memory { get; }
    private readonly JobSystemThreadPool jobs;
    private readonly List<LooseBody> loose = [];
    private readonly List<BodyID> ground = [];

    public IReadOnlyList<LooseBody> Loose => loose;

    public Physics()
    {
        lock (StartLock)
            if (!started) started = Foundation.Init(false) ? true : throw new InvalidOperationException("Jolt did not start");

        // Nothing from Jolt may be created before the start above, so no field initializers here.
        Memory = TempAllocator.CreateImplWithMallocFallback(16 * 1024 * 1024);
        var pairs = new ObjectLayerPairFilterTable(Layers.Count);
        pairs.EnableCollision(Layers.Loose, Layers.Ground);
        pairs.EnableCollision(Layers.Loose, Layers.Loose);
        pairs.EnableCollision(Layers.Loose, Layers.Carried);
        pairs.EnableCollision(Layers.Loose, Layers.Walker);
        pairs.EnableCollision(Layers.Carried, Layers.Ground);
        pairs.EnableCollision(Layers.Walker, Layers.Ground);
        pairs.EnableCollision(Layers.Walker, Layers.Person);
        pairs.EnableCollision(Layers.Loose, Layers.Person);
        BroadPhaseLayer still = 0, moving = 1;
        var broad = new BroadPhaseLayerInterfaceTable(Layers.Count, 2);
        broad.MapObjectToBroadPhaseLayer(Layers.Ground, still);
        broad.MapObjectToBroadPhaseLayer(Layers.Loose, moving);
        broad.MapObjectToBroadPhaseLayer(Layers.Carried, moving);
        broad.MapObjectToBroadPhaseLayer(Layers.Walker, moving);
        broad.MapObjectToBroadPhaseLayer(Layers.Person, moving);

        jobs = new JobSystemThreadPool();
        System = new PhysicsSystem(new PhysicsSystemSettings
        {
            MaxBodies = 16384,
            MaxBodyPairs = 16384,
            MaxContactConstraints = 8192,
            ObjectLayerPairFilter = pairs,
            BroadPhaseLayerInterface = broad,
            ObjectVsBroadPhaseLayerFilter = new ObjectVsBroadPhaseLayerFilterTable(broad, 2, pairs, Layers.Count),
        })
        { Gravity = new(0, -Gravity, 0) };
    }

    /// <summary>Prepares solid ground. Slow, and safe to call from any thread.</summary>
    public static GroundShape PrepareGround(Mesh mesh)
    {
        Vector3[] points = [.. mesh.Vertices.Select(v => v.Position)];
        var triangles = new IndexedTriangle[mesh.TriangleCount];
        for (int i = 0; i < triangles.Length; i++)
            triangles[i] = new(mesh.Indices[i * 3], mesh.Indices[i * 3 + 1], mesh.Indices[i * 3 + 2]);
        using var settings = new JoltMesh(points, triangles);
        return new(new MeshShape(settings));
    }

    /// <summary>Returns what <see cref="RemoveGround"/> takes away again.</summary>
    public object AddGround(GroundShape shape, float friction = 0.8f)
    {
        using var settings = new BodyCreationSettings(shape.Shape, Vector3.Zero, Quaternion.Identity, MotionType.Static, Layers.Ground)
        { Friction = friction };
        var id = System.BodyInterface.CreateAndAddBody(settings, Activation.DontActivate);
        GC.KeepAlive(shape.Shape);
        ground.Add(id);
        return id;
    }

    internal void RemoveGround(object one)
    {
        if (ground.Remove((BodyID)one)) System.BodyInterface.RemoveAndDestroyBody((BodyID)one);
    }

    /// <summary>Adds a thing that can be pushed, carried and thrown. It collides as the hull around the model.</summary>
    public LooseBody AddLoose(BakedModel model, Vector3 position, Quaternion rotation, float scale = 1, string? name = null)
    {
        // Rounded to 2 mm, so flat sides are exactly flat. Otherwise things rest on tiny facets and tip over.
        static float Round(float v) => MathF.Round(v * 500) / 500;
        Vector3[] points = [.. model.Solid.Vertices
            .Select(v => v.Position * scale).Select(p => new Vector3(Round(p.X), Round(p.Y), Round(p.Z))).Distinct()];
        // Jolt must be done with its objects before C# may clean them up, or the game crashes now and then.
        using var hull = new ConvexHullShapeSettings(points, 0.01f);
        var shape = new ConvexHullShape(hull);
        using var settings = new BodyCreationSettings(shape, position, rotation, MotionType.Dynamic, Layers.Loose)
        {
            Friction = 0.6f,
            Restitution = 0.12f,
            AngularDamping = 0.15f,
            MotionQuality = MotionQuality.LinearCast, // fast throws must not pass through the ground
            OverrideMassProperties = OverrideMassProperties.CalculateInertia,
            MassPropertiesOverride = new() { Mass = model.Mass * scale * scale * scale },
        };
        var body = new LooseBody(this, System.BodyInterface.CreateAndAddBody(settings, Activation.Activate), name ?? model.Name, model, position, rotation, scale);
        GC.KeepAlive(shape);
        loose.Add(body);
        return body;
    }

    internal void Remove(LooseBody body)
    {
        if (loose.Remove(body)) System.BodyInterface.RemoveAndDestroyBody(body.Id);
    }

    /// <summary>Adds somebody who goes where they want to, and pushes loose things aside.</summary>
    internal BodyID AddPerson(Vector3 position, float size = 1)
    {
        var shape = new CapsuleShape((Walker.Height / 2 - 0.25f) * size, 0.25f * size);
        using var settings = new BodyCreationSettings(shape, position + new Vector3(0, Walker.Height / 2 * size, 0), Quaternion.Identity, MotionType.Kinematic, Layers.Person);
        var id = System.BodyInterface.CreateAndAddBody(settings, Activation.Activate);
        GC.KeepAlive(shape);
        ground.Add(id);
        return id;
    }

    /// <summary>Removes everything except the walkers.</summary>
    internal void Clear()
    {
        foreach (var body in loose) System.BodyInterface.RemoveAndDestroyBody(body.Id);
        foreach (var id in ground) System.BodyInterface.RemoveAndDestroyBody(id);
        loose.Clear();
        ground.Clear();
    }

    internal void Advance()
    {
        foreach (var body in loose) body.BeforeStep();
        var error = System.Update(Step, 1, Memory, jobs);
        if (error != PhysicsUpdateError.None) throw new InvalidOperationException($"physics: {error}");
        foreach (var body in loose) body.AfterStep();
    }

    public void Dispose()
    {
        System.Dispose();
        jobs.Dispose();
        Memory.Dispose();
    }
}

/// <summary>Ground that is ready to be added to the world.</summary>
public sealed class GroundShape
{
    internal Shape Shape { get; }
    internal GroundShape(Shape shape) => Shape = shape;
}

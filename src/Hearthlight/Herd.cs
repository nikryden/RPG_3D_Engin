using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Pose = Axiom.Core.People.Pose;
using Axiom.Render;
using Axiom.Sim;
using Axiom.Sim.Wild;

/// <summary>Draws the animals.</summary>
internal sealed class Herd(ModelLibrary models, GpuDevice device) : IDisposable
{
    /// <summary>Animals further away than this are too small to see.</summary>
    private const float SmallSight = 34;

    private readonly GpuModel[] pads = [.. Enumerable.Range(0, LilyShapes.Pads).Select(i => new GpuModel(device, LilyShapes.Pad(i)))];
    private readonly GpuModel[] blooms = [.. Enumerable.Range(0, LilyShapes.Blooms).Select(i => new GpuModel(device, LilyShapes.Bloom(i)))];
    private readonly GpuModel stem = new(device, LilyShapes.Root());

    public void Dispose()
    {
        foreach (var model in pads.Concat(blooms).Append(stem)) model.Dispose();
    }

    public void AddTo(Scene scene, GameWorld world, Vector3 eye, float between, float seconds)
    {
        foreach (var fish in world.Wildlife.Water.Fish) AddFish(scene, fish, eye, between);
        foreach (var pet in world.Wildlife.Pets) AddPet(scene, world, pet, eye, between, seconds);
        foreach (var cow in world.Wildlife.Pastures.SelectMany(p => p.Animals)) AddCow(scene, world, cow, eye, between, seconds);
        foreach (var lily in world.Wildlife.Shore.Lilies) AddLily(scene, world, lily, eye);
        foreach (var frog in world.Wildlife.Shore.Frogs) AddFrog(scene, world, frog, eye, between);
        foreach (var butterfly in world.Wildlife.Shore.Butterflies) AddButterfly(scene, butterfly, eye, between);
    }

    private readonly Dictionary<string, BeastMover> movers = [];

    private void AddPet(Scene scene, GameWorld world, Pet pet, Vector3 eye, float between, float seconds)
    {
        if (!models.Has(pet.Model) || models[pet.Model].Rig is not { } rig) return;
        if (!movers.TryGetValue(pet.Name, out var mover) || mover.Body.Rig != rig) movers[pet.Name] = mover = new(new(rig), pet.Cat, pet.Own);
        var at = pet.PositionAt(between);
        float far = Vector3.Distance(at, eye);
        var pose = mover.Update(new(at, pet.FacingAt(between))
        {
            Stride = pet.StrideAt(between), Speed = pet.Speed, Act = pet.Act, ActTime = pet.ActTime + between * Physics.Step, Wag = pet.Wag, Prowl = pet.Prowl,
            Sniffing = pet.Sniffing, Panting = pet.Panting, Air = pet.Air, LookAt = pet.LookAt,
            Ground = pet.Balancing || far > 24 ? null : (x, z) => world.FootingAt(x, z, at.Y),
        }, seconds);
        // Fur is many thin layers. Further away fewer will do.
        int layers = far < 4 ? 16 : far < 9 ? 9 : far < 22 ? 5 : 0;
        var (place, head) = (Place(at, pet.FacingAt(between)), rig["head"]);
        scene.Breaths.Add(new(Vector3.Transform(pose.End(head), place), Vector3.TransformNormal(Vector3.Normalize(pose.End(head) - pose.At(head).Translation), place), pet.Speed, 1.9f, pet.Own));
        scene.Add(models[pet.Model], place, pose, pet.Coat, pet.Own, layers, world.Terrain.WaterAt(at.X, at.Z)?.Level);
    }

    private readonly Dictionary<Grazer, BeastMover> cattle = [];

    private void AddCow(Scene scene, GameWorld world, Grazer cow, Vector3 eye, float between, float seconds)
    {
        var at = cow.PositionAt(between);
        float far = Vector3.Distance(at, eye), size = cow.Size;
        if (far > (cow.Mother is not null ? 70 : cow.Woolly || cow.Pig ? 110 : 150) || !models.Has(cow.Model) || models[cow.Model].Rig is not { } rig) { cattle.Remove(cow); return; }
        if (!cattle.TryGetValue(cow, out var mover) || mover.Body.Rig != rig) cattle[cow] = mover = new(new(rig), false, cow.Own);
        // A calf is a small cow: it is posed as a grown one, in a world that is larger.
        var pose = mover.Update(new(at / size, cow.FacingAt(between))
        {
            Stride = cow.StrideAt(between), Speed = cow.Speed / size, Act = cow.Act, ActTime = cow.ActTime + between * Physics.Step, LookAt = cow.LookAt / size, Flies = cow.Flies,
            Ground = far > 40 || cow.Act == BeastAct.Flop ? null : (x, z) => world.Terrain.Height(x * size, z * size) / size,
        }, seconds);
        // Calves have neither horns nor an udder, and the black and white cows no horns.
        if (!cow.Woolly && !cow.Pig && (size < 0.8f || cow.Coat == Coat.PiedCow)) foreach (string horn in (ReadOnlySpan<string>)["hornL", "hornR"]) pose.Size(horn, 0.05f);
        if (size < 0.8f) pose.Size("udder", 0.05f);
        var (place, head) = (mover.Lay() * Matrix4x4.CreateScale(size) * Place(at, cow.FacingAt(between)), rig["head"]);
        if (far < 30) scene.Breaths.Add(new(Vector3.Transform(pose.End(head), place), Vector3.TransformNormal(Vector3.Normalize(pose.End(head) - pose.At(head).Translation), place), cow.Speed, 2.6f, cow.Own));
        scene.Add(models[cow.Model], place, pose, cow.Coat, cow.Own, cow.Woolly ? far < 5 ? 14 : far < 12 ? 9 : far < 30 ? 5 : far < 50 ? 3 : 0 : far < 5 ? 10 : far < 12 ? 6 : far < 24 ? 3 : 0, world.Terrain.WaterAt(at.X, at.Z)?.Level);
    }

    /// <summary>Lily pads lie on the waves and follow their slope. Flowers open in the morning and close in the evening.</summary>
    private void AddLily(Scene scene, GameWorld world, Lily lily, Vector3 eye)
    {
        float far = Vector3.Distance(lily.Position, eye);
        // Pads unroll in spring and rot in autumn, each in its own time.
        float t = world.Climate.Time, grown = Terrain.Smooth(0.35f * lily.Own, 0.65f + 0.35f * lily.Own, lily.Flower ? Year.Bloom(t) : Year.Pads(t));
        if (far > 60 || grown < 0.04f) return;
        var (at, turn, up) = lily.At(scene.WaterTime, world.Wind);
        at.Y += world.Wake.LiftAt(at.X, at.Z);
        var place = Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateFromQuaternion(Pose.Between(Vector3.UnitY, up)) * Matrix4x4.CreateTranslation(at);
        float hour = world.Hour + lily.Own, open = Terrain.Smooth(6, 9.5f, hour) * (1 - Terrain.Smooth(17, 20.5f, hour)) * (0.72f + 0.28f * MathF.Abs(MathF.Sin(lily.Own * 90)));
        var model = lily.Flower ? blooms[(int)MathF.Round(open * (LilyShapes.Blooms - 1))] : pads[(int)(lily.Own * 97) % LilyShapes.Pads];
        scene.Add(model, Matrix4x4.CreateScale(lily.Scale * grown) * place, lily.Own, true);
        if (far < 14) scene.Add(stem, Matrix4x4.CreateScale(1, lily.Depth, 1) * Matrix4x4.CreateRotationY(turn) * Matrix4x4.CreateTranslation(at));
    }

    private void AddFrog(Scene scene, GameWorld world, Frog frog, Vector3 eye, float between)
    {
        if (frog.Buried) return;
        var at = frog.PositionAt(between);
        if (Vector3.Distance(at, eye) > SmallSight || !models.Has("beasts/frog") || models["beasts/frog"].Rig is not { } rig) return;
        var pose = new RigPose(rig);
        FrogStance.At(frog.Act, frog.ActTimeAt(between), frog.Flight).Pose(pose, frog.Breath, frog.Sac);
        // On the ground it sits as steep as the shore is.
        var turn = Matrix4x4.CreateRotationY(frog.FacingAt(between));
        if (frog.Act == FrogAct.Sit && !world.Terrain.WaterAt(at.X, at.Z).HasValue || frog.Act == FrogAct.Sit && MathF.Abs(world.Terrain.Height(at.X, at.Z) - at.Y) < 0.02f)
            turn *= Matrix4x4.CreateFromQuaternion(Pose.Between(Vector3.UnitY, world.Terrain.Normal(at.X, at.Z)));
        scene.Add(models["beasts/frog"], Matrix4x4.CreateScale(frog.Size) * turn * Matrix4x4.CreateTranslation(at), pose, Coat.Frog, frog.Own, water: world.Terrain.WaterAt(at.X, at.Z)?.Level);
    }

    private void AddButterfly(Scene scene, Butterfly butterfly, Vector3 eye, float between)
    {
        string name = "beasts/" + butterfly.Coat.ToString().ToLowerInvariant();
        if (butterfly.Away) return;
        var at = butterfly.PositionAt(between);
        if (Vector3.Distance(at, eye) > SmallSight || !models.Has(name) || models[name].Rig is not { } rig) return;
        var pose = new RigPose(rig);
        float nose = butterfly.NoseAt(between);
        Flutter.Pose(pose, butterfly.WingsAt(between), nose);
        scene.Add(models[name], Matrix4x4.CreateRotationZ(-butterfly.RollAt(between)) * Place(at, butterfly.FacingAt(between), nose, 1.25f), pose, butterfly.Coat, butterfly.Own);
    }

    /// <summary>The animal of a sort that is closest to the player, for pictures.</summary>
    public static Vector3? Find(GameWorld world, string sort)
    {
        if (sort == "lily") return world.Wildlife.Shore.Lilies.Select(l => (Vector3?)l.Position).MinBy(p => Vector3.DistanceSquared(p!.Value, world.Player.Position));
        IEnumerable<Creature> all = sort switch
        {
            "cow" or "sheep" or "lamb" or "pig" or "piglet" => world.Wildlife.Pastures.SelectMany(p => p.Animals).Where(a => a.Model.EndsWith(sort)),
            "frog" => world.Wildlife.Shore.Frogs,
            "dog" => world.Wildlife.Pets.Where(p => !p.Cat),
            "cat" => world.Wildlife.Pets.Where(p => p.Cat),
            _ when world.Wildlife.Pets.Any(p => p.Name == sort) => world.Wildlife.Pets.Where(p => p.Name == sort),
            "butterfly" => world.Wildlife.Shore.Butterflies,
            _ => world.Wildlife.Water.Fish.Where(f => f.Kind.Model.EndsWith(sort) || sort == "fish"),
        };
        return all.MinBy(c => Vector3.DistanceSquared(c.Position, world.Player.Position))?.PositionAt(1) + new Vector3(0, sort switch { "cow" => 0.9f, "sheep" or "lamb" or "pig" => 0.4f, "piglet" => 0.15f, _ => 0 }, 0);
    }

    private void AddFish(Scene scene, Fish fish, Vector3 eye, float between)
    {
        var at = fish.PositionAt(between);
        if (Vector3.Distance(at, eye) > SmallSight * fish.Length / 0.25f || !models.Has(fish.Kind.Model) || models[fish.Kind.Model].Rig is not { } rig) return;
        var pose = new RigPose(rig);
        FishSwim.Pose(pose, fish.MotionAt(between));
        scene.Add(models[fish.Kind.Model], Place(at, fish.FacingAt(between), fish.Pitch, fish.Size), pose, fish.Kind.Coat, fish.Own);
    }

    private static Matrix4x4 Place(Vector3 at, float facing, float up = 0, float size = 1) =>
        Matrix4x4.CreateScale(size) * Matrix4x4.CreateRotationX(-up) * Matrix4x4.CreateRotationY(facing) * Matrix4x4.CreateTranslation(at);
}

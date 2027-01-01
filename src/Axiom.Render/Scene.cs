using System.Numerics;
using Axiom.Core.Beasts;
using Axiom.Core.People;
using Axiom.Core.World;

namespace Axiom.Render;

/// <summary>Everything to draw in one frame.</summary>
public sealed class Scene
{
    internal List<(GpuModel Model, Matrix4x4 World)> Items { get; } = [];
    /// <summary>The poses of all people, one after another.</summary>
    internal List<Matrix4x4> Bones { get; } = [];

    /// <summary>The ground where grass grows, or null for no grass.</summary>
    public GroundGrid? Grass { get; set; }
    /// <summary>Things that press the grass down: a position and, in W, a radius. The first 16 count.</summary>
    public List<Vector4> Pressed { get; } = [];
    /// <summary>Where people push plants aside, and did a moment ago. The nearest 32 count.</summary>
    public List<Push> Pushes { get; } = [];
    /// <summary>Footprints, or null for none.</summary>
    public Traces? Traces { get; set; }
    /// <summary>The insides of houses. The nearest 4 are dark and dry, and keep the light of their lamps.</summary>
    public List<Room> Rooms { get; } = [];
    /// <summary>The surfaces of lakes and rivers, in world coordinates.</summary>
    public List<GpuModel> Water { get; } = [];
    /// <summary>Where waterfalls land. The nearest 32 have mist.</summary>
    public List<Waterfall> Falls { get; } = [];
    /// <summary>The tops of chimneys and fires that smoke, and how hot the fire below is. The nearest 32 falls and 32 smokes are drawn.</summary>
    public List<Vector4> Smokes { get; } = [];
    /// <summary>Wells: the middle at the height of the ground and, in W, the radius. The nearest 4 are open.</summary>
    public List<Vector4> Pits { get; } = [];
    /// <summary>How the air moves at a place, in meters per second. Flames and cloth ask for it.</summary>
    public Func<Vector3, Vector3> Air { get; set; } = _ => default;
    /// <summary>Things that burn less than usual, by their number in <see cref="Items"/>.</summary>
    internal Dictionary<int, float> Heats { get; } = [];
    /// <summary>Vapor over streams in the cold: the place, in W how much, and where the water flows.</summary>
    public List<(Vector4 Place, Vector2 Flow)> Vapors { get; } = [];
    /// <summary>Mouths that breathe. Visible is the breath only in the cold.</summary>
    public List<Breath> Breaths { get; } = [];
    /// <summary>The mouths outdoors. Houses are warm inside, on every floor.</summary>
    internal IEnumerable<Breath> BreathsOutdoors => Breaths.Where(b => !Rooms.Any(r => r.Holds(b.Mouth)));
    /// <summary>Flames: the place and the width of the fire.</summary>
    public List<Vector4> Fires { get; } = [];
    /// <summary>Rings that grow in the water: a position and, in W, a strength from 0 to 1, and an age in seconds. The last 48 count.</summary>
    public List<(Vector4 Place, float Age)> Ripples { get; } = [];
    /// <summary>Clouds of mud in the water: a position and, in W, how thick from 0 to 1, and an age in seconds. The last 24 count.</summary>
    public List<(Vector4 Place, float Age)> Silt { get; } = [];
    /// <summary>How muddy the water is, from 0 to 1.</summary>
    public float Mud { get; set; }
    /// <summary>Seconds, for waves. Separate, so things float exactly on the waves of the simulation.</summary>
    public float WaterTime { get; set; }
    public Weather Weather { get; set; } = Weather.Of(WeatherKind.Sunny);

    /// <summary>What the season does to plants, water and ground.</summary>
    public Nature Nature { get; set; } = Nature.Summer;

    public Daylight Light { get; set; } = Daylight.Studio;
    /// <summary>Draw the sky. Without it the background is one flat color.</summary>
    public bool Sky { get; set; }
    /// <summary>Distance in meters where fog hides most of the world. 0 is no fog.</summary>
    public float Fog { get; set; }
    /// <summary>Seconds, for things that move by themselves such as clouds.</summary>
    public float Time { get; set; }

    /// <summary>Adds a model. What lies below the level of the water around it is wet. Heat, from 0 to 1, is how well its fire burns.</summary>
    public void Add(GpuModel model, Matrix4x4 world, float? water = null, float heat = 1)
    {
        if (model.Rig is { } rig)
        {
            Add(model, world, new RigPose(rig), rig.Coat, 0.5f, 16, water);
            return;
        }
        // A placement never uses its fourth column, so the level travels there. 0 means no water.
        world.M14 = water ?? 0;
        foreach (var fire in model.Fires) Fires.Add(new(Vector3.Transform(fire.AsVector3(), world), fire.W * world.GetRow(1).AsVector3().Length() * (fire.W < FireLayer.Thinnest ? 1 : 0.45f + 0.55f * heat)));
        if (model.Pit is { } pit) Pits.Add(new(world.Translation, pit.X * world.GetRow(1).AsVector3().Length()));
        foreach (var smoke in model.Smokes) Smokes.Add(new(Vector3.Transform(smoke, world), heat));
        if (heat < 1) Heats[Items.Count] = heat;
        Items.Add((model, world));
    }

    /// <summary>Adds one of many that look a little different: own, from 0 to 1, takes the place of the first byte of the data of its vertices.</summary>
    public void Add(GpuModel model, Matrix4x4 world, float own, bool different)
    {
        world.M24 = different ? -1 - own : 0;
        Items.Add((model, world));
    }

    /// <summary>Adds dough. The vertex shader folds and flattens it, in the space of whoever kneads it.</summary>
    public void Add(GpuModel model, in Dough dough, Matrix4x4 person)
    {
        var world = Matrix4x4.CreateTranslation(dough.At) * person;
        (world.M24, world.M34, world.M44) = (1 + dough.Press, dough.Turn, dough.Fold);
        Items.Add((model, world));
    }

    /// <summary>Adds a person in a pose.</summary>
    public void Add(GpuModel model, Matrix4x4 world, Pose pose, float? water = null)
    {
        // The fourth column also says where the pose starts.
        world.M24 = Bones.Count;
        pose.AddTo(Bones);
        // One more after the joints: how the hair hangs.
        Bones.Add(new() { M11 = pose.Hair.X, M12 = pose.Hair.Y, M13 = pose.Hair.Z });
        Add(model, world, water);
    }

    /// <summary>
    /// Adds an animal in a pose. Coat chooses its colors, see beast.hlsl. Fur is drawn as layers around the skin:
    /// the more, the finer it looks from nearby. Own is a number from 0 to 1 that makes this one a little different.
    /// </summary>
    public void Add(GpuModel model, Matrix4x4 world, RigPose pose, Coat coat, float own, int layers = 0, float? water = null)
    {
        (world.M14, world.M24, world.M44) = (water ?? 0, Bones.Count, (int)coat + Math.Clamp(own, 0, 0.99f));
        pose.AddTo(Bones);
        for (int i = 0; i <= layers; i++)
        {
            world.M34 = layers == 0 ? 0 : (float)i / layers;
            Items.Add((model, world));
        }
    }

    public void Clear()
    {
        Items.Clear();
        Bones.Clear();
        Pressed.Clear();
        Pushes.Clear();
        Water.Clear();
        Rooms.Clear();
        Falls.Clear();
        Smokes.Clear();
        Pits.Clear();
        Heats.Clear();
        Vapors.Clear();
        Breaths.Clear();
        Fires.Clear();
        Ripples.Clear();
        Silt.Clear();
    }
}

/// <summary>A mouth, the way it blows, how fast its owner walks, the seconds from one breath to the next, and a number of its own from 0 to 1.</summary>
public readonly record struct Breath(Vector3 Mouth, Vector3 Way, float Speed, float Period, float Own);

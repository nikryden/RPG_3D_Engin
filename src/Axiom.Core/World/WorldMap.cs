using System.Numerics;

namespace Axiom.Core.World;

/// <summary>
/// Something placed by hand. Above is the height of its origin over the ground, so it follows the
/// ground when that is reshaped. Loose things can be pushed and carried. Turn is in degrees.
/// </summary>
public sealed record Thing(string Model, float X, float Z, float Above = 0, float Turn = 0, float Scale = 1, bool Loose = false);

/// <summary>A spot where people do something, such as a bench or a bed. Turn is the way they face, in degrees.</summary>
public sealed record Place(float X, float Z, float Turn = 0, float Above = 0);

/// <summary>A dog or a cat, and where it sleeps.</summary>
public sealed record Animal(Beasts.Coat Coat, float X, float Z, float Turn = 0);

/// <summary>A herd of cows, sheep or pigs, and the fenced ground it lives on: its middle, how wide and deep it is, and its turn.</summary>
public sealed record Livestock(Beasts.Coat Coat, int Count, float X, float Z, float Width, float Depth, float Turn = 0);

public enum NameKind { Town, Water, Wood, Hill, Land, Farm }

/// <summary>A name that is written on the map of the world. Turn is in degrees.</summary>
public sealed record PlaceName(string Text, float X, float Z, NameKind Kind = NameKind.Town, float Turn = 0);

/// <summary>A world as it is when the game starts: the height formula plus everything done by hand.</summary>
public sealed class WorldMap
{
    public string Name { get; set; } = "untitled";
    /// <summary>Hour of the day at the start.</summary>
    public float Hour { get; set; } = 17.2f;
    public WeatherKind Weather { get; set; }
    /// <summary>The time of the year at the start, from 0 on the first day of spring to 1.</summary>
    public float Year { get; set; } = 0.29f;
    /// <summary>How many days a season has.</summary>
    public int SeasonDays { get; set; } = 4;
    /// <summary>How muddy lakes and rivers are, from 0 for a mountain lake to 1 for a pond.</summary>
    public float Mud { get; set; } = UsualMud;
    public const float UsualMud = 0.85f;
    /// <summary>How muddy the water at a place is. Every lake and stream can have its own.</summary>
    public float MudAt(float x, float z) => Terrain.Edits.MudAt((int)MathF.Round(x), (int)MathF.Round(z)) ?? Mud;
    public Vector2 Start { get; set; }
    public Terrain Terrain { get; } = new();
    public SortedDictionary<int, Thing> Things { get; } = [];
    /// <summary>Cells where the tree or rock that would grow there has been removed.</summary>
    public HashSet<(int X, int Z)> Cleared { get; } = [];

    /// <summary>Spots with a name, for the daily plans of the people.</summary>
    public SortedDictionary<string, Place> Places { get; } = [];
    /// <summary>Who lives here. Each is the name of a file in content/people.</summary>
    public SortedSet<string> People { get; } = [];

    /// <summary>The dogs and cats of the village, by name.</summary>
    public SortedDictionary<string, Animal> Animals { get; } = [];

    /// <summary>The herds of the farms, by name.</summary>
    public SortedDictionary<string, Livestock> Herds { get; } = [];

    /// <summary>Names of villages, lakes and woods, for the map.</summary>
    public SortedDictionary<int, PlaceName> Names { get; } = [];

    public int NextId => Things.Count == 0 ? 1 : Things.Keys.Last() + 1;

    public Vector3 PositionOf(Thing t) => new(t.X, Terrain.Height(t.X, t.Z) + t.Above, t.Z);

    public Vector3 PositionOf(Place p) => new(p.X, Terrain.Height(p.X, p.Z) + p.Above, p.Z);

    public Matrix4x4 PlaceOf(Thing t) => Matrix4x4.CreateScale(t.Scale)
        * Matrix4x4.CreateRotationY(t.Turn * MathF.PI / 180) * Matrix4x4.CreateTranslation(PositionOf(t));

    /// <summary>The trees and rocks that grow in a chunk by themselves. Trees keep out of the water; rocks do not mind.</summary>
    public List<SceneryItem> SceneryIn(int chunkX, int chunkZ)
    {
        var items = Scenery.ForChunk(Terrain, chunkX, chunkZ);
        items.AddRange(Rocks.ForChunk(Terrain, chunkX, chunkZ));
        items.RemoveAll(i => Cleared.Contains(i.Cell)
            || i.Kind < SceneryKind.Rock && Terrain.WaterAt(i.Position.X, i.Position.Z) is { } water && water.Level > i.Position.Y - 0.25f);
        return items;
    }

    public static (int X, int Z) ChunkOf(float x, float z) =>
        ((int)MathF.Floor(x / Terrain.ChunkSize), (int)MathF.Floor(z / Terrain.ChunkSize));
}

using System.Numerics;
using Axiom.Core.People;
using Axiom.Core.World;

namespace Axiom.Sim;

/// <summary>The service in a church: bells call people before it begins, and then there is a sermon, another one each day.</summary>
public sealed class Service
{
    /// <summary>The bell begins so many hours before, and strikes every so many seconds, so many times.</summary>
    private const float Before = 0.9f, Stroke = 2.6f;
    private const int Strokes = 12;
    private readonly Duty duty;
    private readonly Vector3 tower;
    private int struck;

    public Villager Priest { get; }
    /// <summary>What is said at this moment.</summary>
    public string? Line { get; private set; }
    /// <summary>True while words are spoken, and not in the silence after them.</summary>
    public bool Speaking { get; private set; }
    public bool IsOn => Priest.Act == Act.Preach && !Priest.Walking;

    private Service(Villager priest, Duty duty, Vector3 tower) => (Priest, this.duty, this.tower) = (priest, duty, tower);

    internal static List<Service> Of(WorldMap map, IEnumerable<Villager> people) =>
        [.. people.Where(p => p.Card.Sermons.Count > 0 && p.Card.Day.Any(d => d.Act == Act.Preach && map.Places.ContainsKey(d.Place)))
            .Select(p => (Person: p, Duty: p.Card.Day.First(d => d.Act == Act.Preach)))
            .Select(x => new Service(x.Person, x.Duty, Tower(map, map.PositionOf(map.Places[x.Duty.Place]))))];

    /// <summary>The bell hangs in the closest tower, else above the pulpit.</summary>
    private static Vector3 Tower(WorldMap map, Vector3 pulpit) =>
        map.Things.Values.Where(t => t.Model.EndsWith("-tower")).Select(map.PositionOf).Where(t => Vector3.Distance(t, pulpit) < 60).OrderBy(t => Vector3.Distance(t, pulpit)).FirstOrDefault(pulpit) + new Vector3(0, 12, 0);

    internal void Advance(float hour, float hoursPerSecond, int day, Village village)
    {
        // The strokes follow from the hour, so that nobody hears them twice.
        float since = (hour - (duty.Hour - Before)) / MathF.Max(hoursPerSecond, 1e-6f) / Stroke;
        int now = since >= 0 && since < Strokes && hoursPerSecond < 0.1f ? (int)since + 1 : 0;
        if (now > struck) village.Tell(new(SoundKind.Bell, tower, 1));
        struck = now;

        (Line, Speaking) = (null, false);
        if (!IsOn || Priest.Listening) return;
        var sermon = Priest.Card.Sermons[day % Priest.Card.Sermons.Count];
        if (sermon.At(Priest.ActTime) is var (line, speaking)) (Line, Speaking) = (line, speaking);
    }
}

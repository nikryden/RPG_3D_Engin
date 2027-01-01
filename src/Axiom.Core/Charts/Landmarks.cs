using System.Numerics;
using Axiom.Core.World;

namespace Axiom.Core.Charts;

/// <summary>What a map of a whole land shows instead of single houses and trees: castles, roads and forests.</summary>
public sealed partial class Chart
{
    /// <summary>True when the sheet shows kilometers of a planned land.</summary>
    private bool Far => land.Area.High > 1200 && land.Terrain.Land is not null;

    /// <summary>Roads as rows of dashes. They stop at water, except where a bridge goes over it.</summary>
    private void Roads()
    {
        foreach (var (plan, line) in land.Terrain.Land!.Roads)
        {
            float gone = 0;
            for (int i = 1; i < line.Points.Count; i++)
            {
                Vector2 a = land.Pixel(line.Points[i - 1]), b = land.Pixel(line.Points[i]);
                float length = Vector2.Distance(a, b);
                bool dash = gone % (9 * unit) < 5.8f * unit;
                gone += length;
                if (dash && land.At(land.Wet, (a + b) / 2) < 0.1f) pen.Line(a, b, 2.1f * unit, 2.1f * unit, Old ? new(0.42f, 0.20f, 0.12f) : Ink, 0.85f);
            }
        }
    }

    /// <summary>The drawing that stands for something large, and its size. Null for everything else.</summary>
    private (float Size, Action<Vector2, float> Draw)? Landmark(Thing thing) => thing.Model switch
    {
        "castle/hall" => (52, symbols.Castle),
        "castle/keep" when land.Things.Any(t => t.Model == "castle/gate" && Vector2.Distance(new(t.X, t.Z), new(thing.X, thing.Z)) < 40) => (52, symbols.Castle),
        "castle/keep" => (34, symbols.Tower),
        "town/church" => (38, symbols.Church),
        "town/treetown" => (46, symbols.TreeTown),
        "town/menhir" => thing.Scale > 0.8f ? (17, symbols.Stone) : (6, symbols.Stone),
        _ => null,
    };

    /// <summary>What stands in the towns. Of houses that would cover each other only the first is drawn.</summary>
    private List<(Vector2 At, float Size)> Towns(List<(Vector2 Foot, Action Draw)> all)
    {
        var taken = new List<(Vector2 At, float Size)>();
        foreach (var thing in land.Things)
            if (Landmark(thing) is var (size, draw))
            {
                var at = land.Pixel(new(thing.X, thing.Z));
                all.Add((at, () => draw(at, size)));
                taken.Add((at - new Vector2(0, 0.35f * size * unit), size));
            }
        foreach (var thing in land.Things.Where(t => t.Model.EndsWith("-roof") && !t.Model.StartsWith("town/church")))
        {
            const float size = 17;
            // Villages are drawn larger than they are, or their houses would lie on top of each other.
            var place = new Vector2(thing.X, thing.Z);
            foreach (var site in land.Terrain.Land!.Plan.Sites)
                if (Vector2.Distance(site.At, place) < site.Radius) { place = site.At + (place - site.At) * 1.7f; break; }
            var at = land.Pixel(place);
            if (taken.Exists(t => Vector2.Distance(t.At, at) < (t.Size + size) * 0.42f * unit)) continue;
            taken.Add((at, size));
            all.Add((at + new Vector2(0, 0.4f * size * unit), () => symbols.House(at, size, MathF.Abs(MathF.Sin(thing.Turn * MathF.PI / 180)) > 0.7f, thing.Model.Contains("barn"))));
        }
        return taken;
    }

    /// <summary>Forests, drawn where the plan has them and not tree by tree.</summary>
    private void Forests(List<(Vector2 Foot, Action Draw)> all, Func<Vector2, float, bool> free)
    {
        var shape = land.Terrain.Land!;
        Everywhere(Old ? 13.5f : 7, 23, (at, dice) =>
        {
            var place = land.World(at);
            var (thick, needles, old) = shape.WoodAt(place.X, place.Y);
            bool lone = dice.NextSingle() < (Old ? 0.035f : 0.02f);
            if (!lone && thick * (1 - old) < 0.28f + 0.3f * dice.NextSingle()) return;
            if (shape.PeakAt(place.X, place.Y) > 34 || land.At(land.Wet, at) > -0.25f || shape.IsKept(place.X, place.Y) || !free(at, 5)) return;
            bool pine = dice.NextSingle() < (lone ? 0.4f : needles);
            float size = (Old ? 15 : 9) * (0.88f + 0.24f * dice.NextSingle());
            all.Add((at, () => { if (!Old) symbols.Dot(at, pine); else if (pine) symbols.Needles(at, size, dice); else symbols.Leafy(at, size, dice); }));
        });
    }
}

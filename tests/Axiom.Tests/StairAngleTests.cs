using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

/// <summary>Houses stand in every direction, and the squares of the ways do not turn with them.</summary>
public class StairAngleTests
{
    [Theory, InlineData("cottage"), InlineData("farmhouse"), InlineData("fisher-cottage")]
    public void StairsLeadUpAtEveryAngle(string house)
    {
        var body = BakedModel.Load(Repo.Model(house), levels: false);
        var terrain = new WorldMap().Terrain;
        var rise = Assert.Single(body.Rises);
        var closed = Enumerable.Range(0, 90).AsParallel().Where(k =>
        {
            var place = Matrix4x4.CreateRotationY((k * 4 + 0.7f) * MathF.PI / 180) * Matrix4x4.CreateTranslation(k * 0.037f, terrain.Height(0, 0) + 0.06f, k * 0.071f);
            var paths = new Paths(terrain, new(-9, -9), new(12, 15), [(body.Solid, place)], [(rise, place)]);
            var down = Vector3.Transform(new(0.4f, 0.04f, 0.3f), place);
            var up = Vector3.Transform(new(rise.Ladder ? -0.6f : rise.Top.X - 1.6f, rise.Top.Y, rise.Ladder ? 0.2f : -0.3f), place);
            return !paths.Leads(down, up);
        }).Select(k => k * 4).Order().ToList();
        Assert.True(closed.Count == 0, $"no way up at {string.Join(' ', closed)} degrees");
    }
}

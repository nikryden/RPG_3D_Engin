using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Sim;
using Xunit;

namespace Axiom.Tests;

public class PhysicsMemoryTests
{
    /// <summary>What belongs to Jolt must stay alive while Jolt reads it, also when memory is cleaned up at that moment.</summary>
    [Fact]
    public async Task Things_can_be_added_while_memory_is_cleaned_up()
    {
        var model = Repo.Crate;
        using var physics = new Physics();
        using var stop = new CancellationTokenSource();
        var cleaner = Task.Run(() => { while (!stop.IsCancellationRequested) { GC.Collect(0); GC.WaitForPendingFinalizers(); } });
        for (int i = 0; i < 4000; i++)
        {
            physics.AddLoose(model, new(i % 60 * 3, 5, i / 60 * 3), Quaternion.Identity);
            if (i % 4 == 0) physics.AddGround(Physics.PrepareGround(model.Solid));
        }
        stop.Cancel();
        await cleaner;
        Assert.Equal(4000, physics.Loose.Count);
    }
}

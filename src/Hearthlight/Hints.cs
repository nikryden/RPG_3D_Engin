using Axiom.Core.People;
using Axiom.Sim;

/// <summary>Short help at the bottom of the screen about what is possible right now.</summary>
internal static class Hints
{
    public static string? For(GameWorld world, bool playing) =>
        !playing ? "Click to play    M: map    F1: edit the world    Esc: quit"
        : world.Carrying is not null ? "E: put down    Click: throw"
        : world.Village.Near is { } person ? $"E: talk to the {person.Card.Work}"
        : world.Player.Ahead is { } climb ? climb switch { ClimbKind.Over => "Space: jump over", ClimbKind.Up => "Space: climb up", _ => "Space: climb the rock" }
        : world.Player.Climbing is { Kind: ClimbKind.Ladder } ? "W and S: up and down    Space: let go"
        : world.Player.Climbing is { Kind: ClimbKind.Wall } ? "WASD: climb    Space: let go"
        : world.Chests.InReach is { } chest ? chest.Open ? "E: shut the chest" : "E: open the chest"
        : world.InReach is { } body ? $"E: pick up {body.Name}"
        : null;
}

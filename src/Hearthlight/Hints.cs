using Axiom.Sim;

/// <summary>Short help at the bottom of the screen about what is possible right now.</summary>
internal static class Hints
{
    public static string? For(GameWorld world, bool playing) =>
        !playing ? "Click to play    F1: edit the world    Esc: quit"
        : world.Carrying is not null ? "E: put down    Click: throw"
        : world.Village.Near is { } person ? $"E: talk to the {person.Card.Work}"
        : world.InReach is { } body ? $"E: pick up {body.Name}"
        : null;
}

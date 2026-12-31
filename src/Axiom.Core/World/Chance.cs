namespace Axiom.Core.World;

/// <summary>Dice that fall the same way every time for the same place.</summary>
public static class Chance
{
    public static Random At(int salt, int x, int z) => new(unchecked(x * 73856093 ^ z * 19349663 ^ salt * 83492791) & int.MaxValue);
}

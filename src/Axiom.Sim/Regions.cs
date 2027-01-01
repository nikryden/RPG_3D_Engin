namespace Axiom.Sim;

/// <summary>
/// Which squares of all floors hang together, so that nobody searches a whole village for a way that does not exist.
/// Lakes count as frozen here: in summer two regions may be one only on paper, but what is apart stays apart.
/// </summary>
internal sealed class Regions
{
    /// <summary>Smaller than this, in squares, is a corner between furniture and not a place to go to.</summary>
    private const int Room = 400;
    private readonly int[] region;
    private readonly List<int> sizes = [0];

    /// <summary>A number has the floor in its highest byte. The first square of each floor has the index that is given.</summary>
    public Regions(List<Floor> floors, (int From, int To)[] links, int[] first)
    {
        region = new int[first[^1]];
        var next = new Stack<int>();
        Span<(int Cell, float Far)> around = stackalloc (int, float)[8];
        for (int floor = 0; floor < floors.Count; floor++)
            for (int cell = 0; cell < floors[floor].Size; cell++)
            {
                if (region[first[floor] + cell] != 0 || floors[floor].Around(cell, around, frozen: true) == 0) continue;
                int name = sizes.Count, size = 0;
                Join(floor << 24 | cell);
                while (next.TryPop(out int at))
                {
                    size++;
                    int f = at >> 24;
                    foreach (var (near, _) in around[..floors[f].Around(at & 0xffffff, around, frozen: true)]) Join(f << 24 | near);
                    foreach (var (from, to) in links)
                        if (from == at) Join(to);
                        else if (to == at) Join(from);
                }
                sizes.Add(size);

                void Join(int at)
                {
                    ref int r = ref region[first[at >> 24] + (at & 0xffffff)];
                    if (r != 0) return;
                    r = name;
                    next.Push(at);
                }
            }
    }

    public bool HasRoom(int index) => sizes[region[index]] >= Room;
    public bool Joined(int a, int b) => a == b || region[a] == region[b] && region[a] != 0;
}

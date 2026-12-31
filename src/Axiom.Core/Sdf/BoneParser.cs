using System.Numerics;
using Axiom.Core.Beasts;

namespace Axiom.Core.Sdf;

public static partial class ModelParser
{
    /// <summary>bone NAME PARENT X Y Z X Y Z fur=1 thick=0.05 — the first one has no parent, written as '-'.</summary>
    private static Bone ReadBone(Line line, List<Bone> known)
    {
        string name = Word(line, 1, "a name"), parent = Word(line, 2, "the name of its parent, or -");
        float At(int k) => Number(line, Word(line, k, "x y z x y z"));
        int number = known.FindIndex(b => b.Name == parent);
        if (parent == "-" != (known.Count == 0)) throw new ModelException(line.Number, "only the first bone has no parent");
        if (number < 0 && parent != "-") throw new ModelException(line.Number, $"there is no bone '{parent}' above this line");
        if (known.Any(b => b.Name == name)) throw new ModelException(line.Number, $"there are two bones '{name}'");
        float fur = 1, thick = 0.05f;
        foreach (var (key, value) in Settings(line, 9))
            _ = key switch
            {
                "fur" => fur = Math.Clamp(Number(line, value), 0, 2),
                "thick" => thick = MathF.Max(Number(line, value), 0.0005f),
                _ => throw new ModelException(line.Number, $"unknown setting '{key}'"),
            };
        return new(name, Math.Max(number, 0), new(At(3), At(4), At(5)), new(At(6), At(7), At(8)), fur, thick);
    }

    /// <summary>mirror — repeats every bone and part so far whose name ends in L as one that ends in R, on the other side.</summary>
    private static void Mirror(List<Bone> bones, List<ModelPart> parts)
    {
        static string Other(string name) => name[..^1] + "R";
        static Vector3 Flip(Vector3 p) => p with { X = -p.X };
        foreach (var bone in bones.Where(b => b.Name.EndsWith('L')).ToList())
        {
            string parent = bones[bone.Parent].Name;
            int number = parent.EndsWith('L') ? bones.FindIndex(b => b.Name == Other(parent)) : bone.Parent;
            bones.Add(new(Other(bone.Name), number, Flip(bone.From), Flip(bone.To), bone.Fur, bone.Thick));
        }
        foreach (var part in parts.Where(p => p.Name.EndsWith('L')).ToList())
            parts.Add(part with { Name = Other(part.Name), Shape = new Mirrored(part.Shape), Bone = part.Bone is { } b && b.EndsWith('L') ? Other(b) : part.Bone });
    }
}

/// <summary>The same shape on the other side of X = 0.</summary>
public sealed class Mirrored(SdfNode inner) : SdfNode
{
    public override float Distance(Vector3 p) => inner.Distance(p with { X = -p.X });
    public override Bounds Bounds => inner.Bounds is var b && b.IsEmpty ? b : new(b.Min with { X = -b.Max.X }, b.Max with { X = -b.Min.X });
}

/// <summary>A shape at the left, X above 0, together with its mirror image at the right.</summary>
public sealed class Both(SdfNode inner) : SdfNode
{
    public override float Distance(Vector3 p) => inner.Distance(p with { X = MathF.Abs(p.X) });
    public override Bounds Bounds => inner.Bounds is var b && b.IsEmpty ? b : new(b.Min with { X = -b.Max.X }, b.Max);
}

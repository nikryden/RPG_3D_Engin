using System.Numerics;
using Axiom.Core.Meshing;

namespace Axiom.Core.World;

/// <summary>A piece of cloth on a model. It hangs from its upper edge, or flies from a pole along its left one. Color and pattern are those of its material, see Flagged in cloth.hlsl.</summary>
public readonly record struct Sheet(Vector3 At, float Length, float Height, float Flies, Vector3 Color, float Pattern);

/// <summary>
/// Cloth that is worked out: points with weight, held together by threads. Gravity pulls it down, and the air pushes on
/// every small square as far as it stands across the wind. X is along the cloth, and Y goes down from its upper edge.
/// </summary>
public sealed class Cloth
{
    private const float Step = 1 / 120f, Gravity = 9.8f, Weight = 0.24f, Air = 1.2f;
    private const int Rounds = 7;
    private readonly Vector3[] now, before, pushes;
    private readonly (int A, int B, float Long, float Firm)[] threads;
    private readonly bool flies;
    private float left, time;

    /// <summary>Points along the length, and from top to bottom.</summary>
    public int Across { get; }
    public int Down { get; }
    public float Length { get; }
    public float Height { get; }
    public IReadOnlyList<Vector3> Points => now;

    public Cloth(Sheet sheet)
    {
        (Length, Height, flies) = (sheet.Length, sheet.Height, sheet.Flies > 0);
        (Across, Down) = (Math.Clamp((int)(Length / 0.13f), 5, 22) + 1, Math.Clamp((int)(Height / 0.13f), 3, 16) + 1);
        now = new Vector3[Across * Down];
        pushes = new Vector3[now.Length];
        for (int j = 0; j < Down; j++)
            for (int i = 0; i < Across; i++)
            {
                float u = (float)i / (Across - 1), v = (float)j / (Down - 1);
                // Not quite flat, or it would not know to which side it should fold.
                now[j * Across + i] = sheet.At + new Vector3(u * Length * (flies ? 1 : 0.97f), -v * Height, 0.02f * MathF.Sin(u * 9 + v * 4));
            }
        before = [.. now];
        var all = new List<(int, int, float, float)>();
        float wide = Length / (Across - 1), high = Height / (Down - 1);
        void Tie(int i, int j, int a, int b, float firm)
        {
            if (i + a < Across && i + a >= 0 && j + b < Down) all.Add((j * Across + i, (j + b) * Across + i + a, MathF.Sqrt(a * a * wide * wide + b * b * high * high), firm));
        }
        for (int j = 0; j < Down; j++)
            for (int i = 0; i < Across; i++)
            {
                Tie(i, j, 1, 0, 1); Tie(i, j, 0, 1, 1);
                Tie(i, j, 1, 1, 0.35f); Tie(i, j, -1, 1, 0.35f); // on the slant it gives
                Tie(i, j, 2, 0, 0.04f); Tie(i, j, 0, 2, 0.04f); // and it folds easily
            }
        threads = [.. all];
    }

    private bool Held(int at) => flies ? at % Across == 0 : at < Across;

    /// <summary>Goes on for some time. The wind is asked at places of the model, and tells how the air moves there.</summary>
    public void Advance(float seconds, Func<Vector3, Vector3> wind)
    {
        // After a pause it only catches up a little.
        for (left = MathF.Min(left + seconds, 0.1f); left >= Step; left -= Step) Move(wind);
    }

    private void Move(Func<Vector3, Vector3> wind)
    {
        time += Step;
        Array.Clear(pushes);
        float area = Length * Height / ((Across - 1) * (Down - 1)), heavy = Weight * Length * Height / now.Length;
        // The wind changes slowly from one end of a cloth to the other.
        var blowing = wind(now[now.Length / 2]);
        float fast = blowing.Length();
        for (int j = 0; j + 1 < Down; j++)
            for (int i = 0; i + 1 < Across; i++)
            {
                int a = j * Across + i, b = a + 1, c = a + Across, d = c + 1;
                var normal = Vector3.Cross(now[d] - now[a], now[c] - now[b]);
                if (normal.LengthSquared() < 1e-10f) continue;
                normal = Vector3.Normalize(normal);
                var moves = (now[a] + now[b] + now[c] + now[d] - before[a] - before[b] - before[c] - before[d]) / (4 * Step);
                // Behind the pole and along the cloth the air rolls up into eddies, which travel with the wind. They make it flutter.
                float eddy = Airflow.ValueNoise(new(i * 0.55f - time * fast * 1.9f, j * 0.30f, time * 0.7f)) - 0.5f;
                var air = blowing + normal * (eddy * fast * 1.1f) - moves;
                float across = Vector3.Dot(air, normal);
                var push = normal * (0.5f * Air * area * across * MathF.Min(MathF.Abs(across) + 0.25f * air.Length(), 30)) + (air - normal * across) * (0.012f * Air * area * air.Length());
                pushes[a] += push / 4; pushes[b] += push / 4; pushes[c] += push / 4; pushes[d] += push / 4;
            }
        for (int k = 0; k < now.Length; k++)
        {
            if (Held(k)) continue;
            var step = (now[k] - before[k]) * 0.996f;
            before[k] = now[k];
            now[k] += step + (pushes[k] / heavy - new Vector3(0, Gravity, 0)) * (Step * Step);
        }
        for (int round = 0; round < Rounds; round++)
            foreach (var (a, b, full, firm) in threads)
            {
                var way = now[b] - now[a];
                float far = way.Length();
                if (far < 1e-6f) continue;
                way *= (far - full) / far * firm;
                bool x = Held(a), y = Held(b);
                if (!x) now[a] += way * (y ? 1 : 0.5f);
                if (!y) now[b] -= way * (x ? 1 : 0.5f);
            }
    }

    /// <summary>Both sides of it. The data of a vertex says where on the cloth it is, so that the pattern moves along.</summary>
    public Mesh ToMesh()
    {
        int count = now.Length;
        var vertices = new Vertex[count * 2];
        for (int j = 0; j < Down; j++)
            for (int i = 0; i < Across; i++)
            {
                int k = j * Across + i;
                var along = now[j * Across + Math.Min(i + 1, Across - 1)] - now[j * Across + Math.Max(i - 1, 0)];
                var down = now[Math.Min(j + 1, Down - 1) * Across + i] - now[Math.Max(j - 1, 0) * Across + i];
                var normal = Vector3.Normalize(Vector3.Cross(down, along) + new Vector3(0, 1e-6f, 0));
                ulong data = (uint)(255 * i / (Across - 1) | 255 * j / (Down - 1) << 8);
                vertices[k] = new(now[k], normal, data);
                vertices[count + k] = new(now[k], -normal, data);
            }
        var indices = new List<uint>();
        for (int j = 0; j + 1 < Down; j++)
            for (int i = 0; i + 1 < Across; i++)
            {
                uint a = (uint)(j * Across + i), b = a + 1, c = a + (uint)Across, d = c + 1, n = (uint)count;
                indices.AddRange([a, c, b, b, c, d, n + a, n + b, n + c, n + b, n + d, n + c]);
            }
        return new(vertices, [.. indices]);
    }
}

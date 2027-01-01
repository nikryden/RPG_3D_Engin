using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Axiom.Core;
using Axiom.Core.Sdf;
using Axiom.Core.World;

namespace Axiom.Render;

[InlineArray(3)] internal struct SunMatrices { private Matrix4x4 first; }
[InlineArray(6)] internal struct LampMatrices { private Matrix4x4 first; }
[InlineArray(20)] internal struct SmallLamps { private Vector4 first; }
[InlineArray(8)] internal struct Rooms { private Vector4 first; }
[InlineArray(4)] internal struct Pits { private Vector4 first; }

/// <summary>Must match the Frame block in common.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct FrameUniforms
{
    public Vector4 CameraPosition, SunDirection, LightDirection, LightColor, Zenith, Horizon, Glow, Ground;
    public Vector4 LampPosition, LampColor, Air, Weather, ShadowTexel;
    /// <summary>Where footprints are known: the middle in x and z, half the size, and what 1 means in meters.</summary>
    public Vector4 Prints;
    public SunMatrices SunMaps;
    public LampMatrices LampMaps;
    /// <summary>Lamps without shadows: place and color of each.</summary>
    public SmallLamps Others;
    /// <summary>See <see cref="FromAbove.Place"/>.</summary>
    public Vector4 Above;
    /// <summary>Houses nearby, see RoomAt in common.hlsl.</summary>
    public Rooms Rooms;
    /// <summary>See <see cref="Nature"/>.</summary>
    public Vector4 Plants, Cold, Strewn, Ripe;
    /// <summary>See <see cref="Scene.Pits"/>.</summary>
    public Pits Pits;
}

/// <summary>Must match the View block in vertex.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ViewUniforms
{
    public Matrix4x4 ViewProjection;
    public Vector4 RayRight, RayUp, RayForward;
    public Vector4 Eye, Wind, Falling, Above, Plants, Cold, Strewn, Ripe;
    public uint FirstInstance;
    /// <summary>How far plants give way to people: 0 not at all, 1 like flowers. Below 0 only the twigs of a tree do.</summary>
    public float Give;
    /// <summary>How long the fur of an animal is, in meters.</summary>
    public float Fur;
    /// <summary>1 for leaves that fall in autumn, 2 for flowers, 3 for the blossoms of fruit trees, 4 for fruit, and 0 for everything that stays.</summary>
    public float Sheds;
}

/// <summary>Must match the Surface block in building.hlsl.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SurfaceUniforms
{
    /// <summary>Autumn is the color that leaves turn to. W is 1 if they do.</summary>
    public Vector4 BaseColor, Look, Autumn;

    public static SurfaceUniforms Of(Material m) =>
        new() { BaseColor = new(m.Color, 1), Look = new((float)m.Kind, m.Roughness, m.Scale, m.Kind == MaterialKind.Foliage ? (float)m.Leaf : m.Glow), Autumn = m.Sheds ? new(m.Autumn == default ? Usual(m.Leaf) : m.Autumn, 1) : default };

    private static Vector3 Usual(LeafShape leaf) => leaf switch
    {
        LeafShape.Oak => new(0.42f, 0.155f, 0.030f),
        LeafShape.Ivy => new(0.33f, 0.028f, 0.022f),
        LeafShape.Lance => new(0.36f, 0.27f, 0.115f),
        _ => new(0.62f, 0.37f, 0.035f),
    };
}

/// <summary>Works out what the camera and the lights see.</summary>
internal static class Views
{
    public const int SunMapSize = 2048, LampMapSize = 1024;
    public const float LampRange = 12;
    private const int MostLamps = 10, MostRooms = 4;

    /// <summary>Radius in meters of the area each sun shadow map covers, near to far.</summary>
    private static readonly float[] SunRadius = [7, 28, 120];

    public static FrameUniforms Describe(Scene scene, OrbitCamera camera, FireLayer burning)
    {
        var light = scene.Light;
        var frame = new FrameUniforms
        {
            CameraPosition = new(camera.Position, 1),
            SunDirection = new(light.SunDirection, 0),
            LightDirection = new(light.LightDirection, 0),
            LightColor = new(light.LightColor, 0),
            Zenith = new(light.Zenith, 0),
            Horizon = new(light.Horizon, 0),
            Glow = new(light.Glow, 0),
            Ground = new(light.Ground, 0),
            Plants = scene.Nature.Plants, Cold = scene.Nature.Cold, Strewn = scene.Nature.Strewn, Ripe = scene.Nature.Ripe,
            Air = new(scene.Fog, scene.Time, light.Stars, 0),
            Weather = new(scene.Weather.Wet, scene.Weather.Snow, scene.Weather.Clouds, scene.Weather.Rain),
            Prints = scene.Traces is { } traces ? new(traces.Center, Traces.Side / 2f / Traces.PerMeter - 1, TraceLayer.Highest) : default,
        };
        var forward = Vector3.Normalize(camera.Target - camera.Position);
        for (int i = 0; i < 3; i++)
        {
            // Seen from far above, as in the editor, shadows have to reach further.
            float radius = SunRadius[i] * Math.Clamp(camera.Distance / 8, 1, 8);
            frame.SunMaps[i] = SunView(light.LightDirection, camera.Position + forward * radius * 0.75f, radius);
            frame.ShadowTexel[i] = 2 * radius / SunMapSize;
        }

        int pits = 0;
        foreach (var pit in scene.Pits.OrderBy(p => Vector3.DistanceSquared(p.AsVector3(), camera.Target)).Take(4)) frame.Pits[pits++] = pit;

        // By day the eye is used to the sun, and lamps seem weak.
        float dim = 1 - 0.80f * Terrain.Smooth(0.02f, 0.30f, scene.Light.SunDirection.Y) * (scene.Sky ? 1 : 0);
        // The lamp that matters most where the camera looks casts shadows. A few others only give light.
        var rooms = scene.Rooms.OrderBy(r => Vector3.DistanceSquared(r.At, camera.Target)).Take(MostRooms).ToList();
        for (int i = 0; i < rooms.Count; i++)
        {
            var ((at, turn, size), (sin, cos)) = (rooms[i], MathF.SinCos(rooms[i].Turn));
            (frame.Rooms[i * 2], frame.Rooms[i * 2 + 1]) = (new(at.X, at.Z, sin, cos), new(size.X / 2, size.Y / 2, at.Y + size.Z, at.Y + size.W));
        }
        int home = rooms.FindIndex(r => r.Holds(camera.Target));
        var lamps = new List<(float Weight, Vector3 Position, Vector3 Color, int Room)>();
        for (int i = 0; i < scene.Items.Count; i++)
        {
            var (model, world) = scene.Items[i];
            if (model.Light is not { } lamp) continue;
            var position = Vector3.Transform(lamp.Position, world);
            float distance = Vector3.DistanceSquared(position, camera.Target);
            float flicker = 1;
            var color = lamp.Color;
            if (model.Fires.Count > 0)
            {
                // Firelight is never still.
                float t = scene.Time + position.X;
                var air = distance < 60 * 60 ? scene.Air(position) : default;
                var largest = model.Fires.MaxBy(f => f.W);
                if (largest.W >= FireLayer.Thinnest)
                {
                    // It comes from the gas itself: how bright, how hot and where that is at this moment.
                    float heat = scene.Heats.GetValueOrDefault(i, 1);
                    flicker = (0.45f + 0.55f * burning.Glow) * (0.3f + 0.7f * heat);
                    color *= Blackbody.Of(burning.Kelvin - 150 * (1 - heat)) / Blackbody.Of(2000);
                    position += burning.ShiftOf(new(Vector3.Transform(largest.AsVector3(), world), largest.W * (0.45f + 0.55f * heat)), air);
                }
                else
                {
                    // A candle hardly moves until air streams past it.
                    float rough = 0.35f + MathF.Min(air.Length(), 3) * 0.9f;
                    flicker = 1 + rough * (0.09f * MathF.Sin(t * 9.1f) + 0.07f * MathF.Sin(t * 14.3f + 1) + 0.05f * MathF.Sin(t * 23.7f));
                    position += new Vector3(MathF.Sin(t * 7.3f), MathF.Sin(t * 11.9f), MathF.Sin(t * 8.7f)) * 0.014f * rough;
                }
            }
            // Lamps in a house light only that house, and are not seen from far away.
            int room = rooms.FindIndex(r => r.Holds(position));
            if (distance > 60 * 60 || room != home && (room >= 0 && distance > 20 * 20 || scene.Rooms.Count > MostRooms && room < 0 && scene.Rooms.Any(r => r.Holds(position)))) continue;
            // Whoever is indoors after dark gets used to the warm light, and white cloth looks white again. From outside the same window is orange.
            if (room >= 0 && room == home) color = Vector3.Lerp(color, new(Vector3.Dot(color, new(0.2126f, 0.7152f, 0.0722f))), 0.34f);
            float strength = room >= 0 && room == home ? MathF.Max(dim, 0.6f) : dim;
            lamps.Add((lamp.Power / (distance + 2) * (room == home ? 1 : 0.4f), position, color * (lamp.Power * strength * flicker), room + 1));
        }
        // Nobody sees the shadows in a room from outside, and working them out takes long.
        lamps.Sort((a, b) => b.Weight.CompareTo(a.Weight));
        int main = lamps.FindIndex(l => l.Room == 0 || l.Room == home + 1);
        if (main > 0) lamps.Insert(0, lamps[main]);
        if (main > 0) lamps.RemoveAt(main + 1);
        if (main >= 0) (frame.LampPosition, frame.LampColor) = (new(lamps[0].Position, 1 + lamps[0].Room), new(lamps[0].Color, 0));
        if (main >= 0) lamps.RemoveAt(0);
        int others = Math.Min(lamps.Count, MostLamps);
        for (int i = 0; i < others; i++) (frame.Others[i * 2], frame.Others[i * 2 + 1]) = (new(lamps[i].Position, lamps[i].Room), new(lamps[i].Color, 0));
        frame.Air.W = others;
        if (frame.LampPosition.W > 0)
            for (int i = 0; i < 6; i++) frame.LampMaps[i] = LampView(frame.LampPosition.AsVector3(), i);
        return frame;
    }

    /// <summary>What vertex shaders need to know. The eye is the player's in every view, so shadows sway along.</summary>
    public static ViewUniforms Uniforms(Scene scene, Vector3 eye, in Matrix4x4 view) => new()
    {
        ViewProjection = view,
        Eye = new(eye, scene.Time),
        Wind = new(Weather.WindDirection, scene.Weather.Wind, 0),
        Plants = scene.Nature.Plants, Cold = scene.Nature.Cold, Strewn = scene.Nature.Strewn, Ripe = scene.Nature.Ripe,
        Falling = new(scene.Weather.Rain, scene.Weather.Snowfall, scene.Weather.Snow, 0),
    };

    private static Matrix4x4 SunView(Vector3 direction, Vector3 center, float radius)
    {
        var turn = Matrix4x4.CreateLookAt(Vector3.Zero, -direction, MathF.Abs(direction.Y) > 0.98f ? Vector3.UnitZ : Vector3.UnitY);
        var c = Vector3.Transform(center, turn);
        // Move in whole texels, or shadow edges shimmer when the camera moves.
        float texel = 2 * radius / SunMapSize;
        float x = MathF.Floor(c.X / texel) * texel, y = MathF.Floor(c.Y / texel) * texel;
        return turn * Matrix4x4.CreateOrthographicOffCenter(
            x - radius, x + radius, y - radius, y + radius, -c.Z - radius - 80, -c.Z + radius + 40);
    }

    private static Matrix4x4 LampView(Vector3 position, int face)
    {
        var direction = face switch
        {
            0 => Vector3.UnitX, 1 => -Vector3.UnitX,
            2 => Vector3.UnitY, 3 => -Vector3.UnitY,
            4 => Vector3.UnitZ, _ => -Vector3.UnitZ,
        };
        // Slightly wider than a quarter turn, so soft edges have something to read across the seams.
        return Matrix4x4.CreateLookAt(position, position + direction, face is 2 or 3 ? Vector3.UnitZ : Vector3.UnitY)
            * Matrix4x4.CreatePerspectiveFieldOfView(91 * MathF.PI / 180, 1, 0.03f, LampRange * 1.8f);
    }

    /// <summary>The planes around a view, pointing inwards. Sun views leave out the side facing the sun.</summary>
    public static void Planes(in Matrix4x4 m, bool openNear, Span<Vector4> planes)
    {
        var w = new Vector4(m.M14, m.M24, m.M34, m.M44);
        Vector4 x = new(m.M11, m.M21, m.M31, m.M41), y = new(m.M12, m.M22, m.M32, m.M42), z = new(m.M13, m.M23, m.M33, m.M43);
        planes[0] = w + x; planes[1] = w - x; planes[2] = w + y; planes[3] = w - y; planes[4] = w - z;
        planes[5] = openNear ? new(0, 0, 0, 1) : z;
        for (int i = 0; i < 6; i++)
            if (planes[i].AsVector3().Length() is > 1e-9f and var length) planes[i] /= length;
    }

    public static bool Sees(ReadOnlySpan<Vector4> planes, Vector3 center, float radius)
    {
        foreach (var p in planes)
            if (Vector3.Dot(p.AsVector3(), center) + p.W < -radius) return false;
        return true;
    }
}

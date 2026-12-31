namespace Axiom.Core.People;

public enum Mood { Calm, Glad, Proud, Sad, Tired, Angry, Afraid }

/// <summary>
/// How a mood shows in the body. Every number changes one part of the ordinary walk, and moods can be mixed.
/// Stoop and Head bend forward, in radians. Shoulders go up when positive. Pace changes the speed, Step the length of a
/// stride at the same speed. The others are shares of what is normal, where 1 is normal; Fist goes from 0 to 1.
/// </summary>
public sealed record Manner(float Stoop = 0, float Head = 0, float Shoulders = 0, float Bounce = 1, float Sway = 1, float Twist = 1,
    float Arms = 1, float Elbow = 0, float Step = 1, float Width = 0, float Lift = 1, float Fist = 0, float Pace = 1)
{
    public static readonly Manner Calm = new();

    private static readonly Manner[] All =
    [
        Calm,
        // Glad: light on the feet, chest up, arms swinging wide.
        new(Stoop: -0.07f, Head: -0.09f, Shoulders: 0.02f, Bounce: 1.65f, Sway: 1.35f, Twist: 1.25f, Arms: 1.35f, Elbow: 0.16f, Step: 0.95f, Lift: 1.35f, Pace: 1.08f),
        // Proud: tall, slow and broad.
        new(Stoop: -0.11f, Head: -0.10f, Shoulders: -0.02f, Bounce: 0.95f, Sway: 1.25f, Twist: 1.15f, Arms: 1.10f, Step: 1.06f, Width: 0.015f, Lift: 1.1f, Pace: 0.95f),
        // Sad: hanging head and arms, small steps, feet hardly leave the ground.
        new(Stoop: 0.20f, Head: 0.42f, Shoulders: -0.09f, Bounce: 0.50f, Sway: 0.80f, Twist: 0.50f, Arms: 0.35f, Elbow: -0.06f, Step: 0.84f, Lift: 0.45f, Pace: 0.74f),
        // Tired: heavy, bent, swaying from side to side.
        new(Stoop: 0.25f, Head: 0.24f, Shoulders: -0.10f, Bounce: 0.85f, Sway: 2.1f, Twist: 0.75f, Arms: 0.55f, Elbow: -0.08f, Step: 0.86f, Width: 0.025f, Lift: 0.40f, Pace: 0.72f),
        // Angry: leaning in, fists, stiff arms with bent elbows, long hard steps.
        new(Stoop: 0.13f, Head: 0.12f, Shoulders: 0.09f, Bounce: 0.90f, Sway: 0.60f, Twist: 1.35f, Arms: 1.25f, Elbow: 0.50f, Step: 1.07f, Width: 0.02f, Lift: 1.1f, Fist: 1, Pace: 1.18f),
        // Afraid: small and tight, arms close to the body.
        new(Stoop: 0.17f, Head: 0.04f, Shoulders: 0.13f, Bounce: 0.60f, Sway: 0.55f, Twist: 0.55f, Arms: 0.40f, Elbow: 0.95f, Step: 0.78f, Width: -0.02f, Lift: 0.9f, Fist: 0.5f, Pace: 0.95f),
    ];

    public static Manner Of(Mood mood) => All[(int)mood];

    public static Manner Mix(Manner a, Manner b, float t) => t <= 0 || ReferenceEquals(a, b) ? a : t >= 1 ? b : new(
        float.Lerp(a.Stoop, b.Stoop, t), float.Lerp(a.Head, b.Head, t), float.Lerp(a.Shoulders, b.Shoulders, t), float.Lerp(a.Bounce, b.Bounce, t), float.Lerp(a.Sway, b.Sway, t),
        float.Lerp(a.Twist, b.Twist, t), float.Lerp(a.Arms, b.Arms, t), float.Lerp(a.Elbow, b.Elbow, t), float.Lerp(a.Step, b.Step, t), float.Lerp(a.Width, b.Width, t),
        float.Lerp(a.Lift, b.Lift, t), float.Lerp(a.Fist, b.Fist, t), float.Lerp(a.Pace, b.Pace, t));
}

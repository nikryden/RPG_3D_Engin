using System.Numerics;
using Axiom.Render;
using Axiom.Sim;

/// <summary>Draws the player: a body with legs and arms that swing with the steps.</summary>
internal sealed class Traveller(ModelLibrary models)
{
    private float raised; // how far the arms are up for carrying, 0 to 1
    private float lying;  // stretched out for swimming, 0 to 1
    private float effort; // how much the limbs swing, 0 to 1

    public void AddTo(Scene scene, Walker walker, bool carrying, float between, float seconds)
    {
        float ease = 1 - MathF.Exp(-seconds * 12);
        raised += ((carrying ? 1 : 0) - raised) * ease;
        float speed = (walker.Velocity with { Y = 0 }).Length();
        lying += ((walker.Swimming ? Math.Clamp(0.55f + speed * 0.4f, 0, 1) : 0) - lying) * (1 - MathF.Exp(-seconds * 5));
        effort += ((walker.Swimming ? 0.6f : walker.OnGround ? MathF.Min(speed / 4, 1) : 0.5f) - effort) * ease;

        float phase = walker.StrideAt(between) * MathF.Tau;
        float swing = MathF.Sin(phase) * effort * 0.75f;
        float bob = MathF.Abs(MathF.Cos(phase)) * effort * 0.035f;
        // Swimming turns the body forward around the chest, which stays at the surface.
        var chest = new Vector3(0, 1.22f, 0);
        var place = Matrix4x4.CreateTranslation(-chest) * Matrix4x4.CreateRotationX(effort * 0.07f + lying * 1.15f) * Matrix4x4.CreateTranslation(chest)
            * Matrix4x4.CreateRotationY(walker.FacingAt(between))
            * Matrix4x4.CreateTranslation(walker.PositionAt(between) + new Vector3(0, bob - effort * 0.03f, 0));

        scene.Add(models["traveller/body"], place);
        Limb("traveller/leg", new(0.095f, 0.80f, 0), swing, 0);
        Limb("traveller/leg", new(-0.095f, 0.80f, 0), -swing, 0);
        // Arms swing against the legs, or reach forward around the thing they hold.
        // In the water both arms push aside together.
        float stroke = lying * (0.5f + 0.5f * MathF.Sin(phase));
        float Arm(float walking) => float.Lerp(float.Lerp(walking, -2.7f + stroke * 0.9f, lying), -1.15f, raised);
        Limb("traveller/arm", new(0.205f, 1.25f, 0), Arm(-swing * 0.8f), 0.14f + stroke * 0.9f * (1 - raised));
        Limb("traveller/arm", new(-0.205f, 1.25f, 0), Arm(swing * 0.8f), -0.14f - stroke * 0.9f * (1 - raised));

        void Limb(string model, Vector3 joint, float turn, float out_) => scene.Add(models[model],
            Matrix4x4.CreateRotationZ(out_) * Matrix4x4.CreateRotationX(turn) * Matrix4x4.CreateTranslation(joint) * place);
    }
}

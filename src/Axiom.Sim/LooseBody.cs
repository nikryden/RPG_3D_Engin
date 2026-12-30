using System.Numerics;
using Axiom.Core.Meshing;
using JoltPhysicsSharp;

namespace Axiom.Sim;

/// <summary>A thing in the world that physics moves.</summary>
public sealed class LooseBody
{
    private readonly Physics physics;
    private Vector3 before, velocityBefore;
    private Quaternion turnedBefore;

    internal BodyID Id { get; }
    /// <summary>The name of its model file.</summary>
    public string Name { get; }
    public BakedModel Model { get; }
    public float Scale { get; }
    /// <summary>In kilograms. Twice as large means eight times as heavy.</summary>
    public float Mass => Model.Mass * Scale * Scale * Scale;
    public Vector3 Position { get; private set; }
    public Quaternion Rotation { get; private set; }
    /// <summary>How hard it hit something in the last step, as a change of speed in m/s.</summary>
    public float Impact { get; private set; }
    public float Radius => Model.Bounds.Size.Length() / 2 * Scale;

    internal LooseBody(Physics physics, BodyID id, string name, BakedModel model, Vector3 position, Quaternion rotation, float scale)
    {
        (this.physics, Id, Name, Model, Scale) = (physics, id, name, model, scale);
        (Position, before) = (position, position);
        (Rotation, turnedBefore) = (rotation, rotation);
    }

    private BodyInterface Bodies => physics.System.BodyInterface;
    public bool Awake => Bodies.IsActive(Id);
    public Vector3 Center => Vector3.Transform(Model.Bounds.Center * Scale, Rotation) + Position;

    public Vector3 Velocity
    {
        get => Bodies.GetLinearVelocity(Id);
        internal set { Bodies.ActivateBody(Id); Bodies.SetLinearVelocity(Id, value); }
    }

    public Vector3 Spin
    {
        get => Bodies.GetAngularVelocity(Id);
        internal set => Bodies.SetAngularVelocity(Id, value);
    }

    /// <summary>A carried thing does not bump into the one carrying it.</summary>
    internal bool Carried
    {
        set
        {
            Bodies.SetObjectLayer(Id, value ? Layers.Carried : Layers.Loose);
            Bodies.SetGravityFactor(Id, value ? 0 : 1);
            Bodies.ActivateBody(Id);
        }
    }

    /// <summary>The place to draw it at, between the last two steps (0 to 1).</summary>
    public Matrix4x4 Pose(float between) =>
        Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(turnedBefore, Rotation, between))
        * Matrix4x4.CreateTranslation(Vector3.Lerp(before, Position, between));

    internal void BeforeStep()
    {
        (before, turnedBefore) = (Position, Rotation);
        velocityBefore = Velocity;
    }

    internal void AfterStep()
    {
        Impact = 0;
        if (!Awake) return;
        (Position, Rotation) = (Bodies.GetPosition(Id), Bodies.GetRotation(Id));
        Impact = MathF.Max((Velocity - velocityBefore).Length() - Physics.Gravity * Physics.Step * 1.5f, 0);
    }
}

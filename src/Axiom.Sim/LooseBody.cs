using System.Numerics;
using Axiom.Core.Meshing;
using JoltPhysicsSharp;

namespace Axiom.Sim;

/// <summary>A thing in the world that physics moves.</summary>
public sealed class LooseBody
{
    private readonly Physics physics;
    private readonly BodyID id;
    private Vector3 before, velocityBefore;
    private Quaternion turnedBefore;

    public BakedModel Model { get; }
    public Vector3 Position { get; private set; }
    public Quaternion Rotation { get; private set; }
    /// <summary>How hard it hit something in the last step, as a change of speed in m/s.</summary>
    public float Impact { get; private set; }
    public float Radius => Model.Bounds.Size.Length() / 2;

    internal LooseBody(Physics physics, BodyID id, BakedModel model, Vector3 position, Quaternion rotation)
    {
        (this.physics, this.id, Model) = (physics, id, model);
        (Position, before) = (position, position);
        (Rotation, turnedBefore) = (rotation, rotation);
    }

    private BodyInterface Bodies => physics.System.BodyInterface;
    public bool Awake => Bodies.IsActive(id);
    public Vector3 Center => Vector3.Transform(Model.Bounds.Center, Rotation) + Position;

    public Vector3 Velocity
    {
        get => Bodies.GetLinearVelocity(id);
        internal set { Bodies.ActivateBody(id); Bodies.SetLinearVelocity(id, value); }
    }

    public Vector3 Spin
    {
        get => Bodies.GetAngularVelocity(id);
        internal set => Bodies.SetAngularVelocity(id, value);
    }

    /// <summary>A carried thing does not bump into the one carrying it.</summary>
    internal bool Carried
    {
        set
        {
            Bodies.SetObjectLayer(id, value ? Layers.Carried : Layers.Loose);
            Bodies.SetGravityFactor(id, value ? 0 : 1);
            Bodies.ActivateBody(id);
        }
    }

    /// <summary>The place to draw it at, between the last two steps (0 to 1).</summary>
    public Matrix4x4 Pose(float between) =>
        Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(turnedBefore, Rotation, between))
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
        (Position, Rotation) = (Bodies.GetPosition(id), Bodies.GetRotation(id));
        Impact = MathF.Max((Velocity - velocityBefore).Length() - Physics.Gravity * Physics.Step * 1.5f, 0);
    }
}

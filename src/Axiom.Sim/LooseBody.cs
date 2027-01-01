using System.Numerics;
using Axiom.Core.Meshing;
using Axiom.Core.World;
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
    /// <summary>At least partly under water.</summary>
    public bool InWater { get; internal set; }
    public float Radius => Model.Bounds.Size.Length() / 2 * Scale;

    internal LooseBody(Physics physics, BodyID id, string name, BakedModel model, Vector3 position, Quaternion rotation, float scale)
    {
        (this.physics, Id, Name, Model, Scale) = (physics, id, name, model, scale);
        (Position, before) = (position, position);
        (Rotation, turnedBefore) = (rotation, rotation);
    }

    private BodyInterface Bodies => physics.System.BodyInterface;
    public bool Awake => Bodies.IsActive(Id);
    internal void Wake() => Bodies.ActivateBody(Id);
    public Vector3 Center => Vector3.Transform(Model.Bounds.Center * Scale, Rotation) + Position;

    public Vector3 Velocity
    {
        get => Bodies.GetLinearVelocity(Id);
        internal set { Bodies.ActivateBody(Id); Bodies.SetLinearVelocity(Id, value); }
    }

    /// <summary>Puts it somewhere else at once.</summary>
    internal void MoveTo(Vector3 position)
    {
        Bodies.SetPosition(Id, position, Activation.Activate);
        (Position, before) = (position, position);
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

    /// <summary>Lets water act on it for one step. Returns false when it is completely above the surface.</summary>
    internal bool Push(WaterSpot water, Vector3 up)
    {
        // Eight parts of its box are lifted and slowed on their own, so it tips, rights itself and rides on waves.
        // (Jolt has a function for this, but it does nothing through the C# binding.)
        Vector3 center = Center, speed = Velocity, spin = Spin, quarter = Model.Bounds.Size * Scale / 4;
        var axis = Vector3.Transform(Vector3.UnitY, Quaternion.Conjugate(Rotation));
        float half = Vector3.Dot(Vector3.Abs(axis), quarter); // half the height of one part
        float part = Mass / 8;
        bool touched = false;
        Bodies.ActivateBody(Id);
        for (int i = 0; i < 8; i++)
        {
            var arm = Vector3.Transform(quarter * new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1), Rotation);
            float surface = water.Level - (arm.X * up.X + arm.Z * up.Z) / up.Y;
            float under = Math.Clamp((surface - center.Y - arm.Y) / (2 * half) + 0.5f, 0, 1);
            if (under == 0) continue;
            touched = true;
            var moving = speed + Vector3.Cross(spin, arm) - new Vector3(water.Flow.X, 0, water.Flow.Y);
            float slow = MathF.Min((1.1f + 1.4f * moving.Length()) * Physics.Step, 0.5f);
            Bodies.AddImpulse(Id, part * under * (up * (1000 / Model.Density * Physics.Gravity * Physics.Step) - moving * slow), center + arm);
        }
        return touched;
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

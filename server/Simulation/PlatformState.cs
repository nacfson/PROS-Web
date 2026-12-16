using Pros.Server.Maps;

namespace Pros.Server.Simulation;

public sealed class PlatformState
{
    public PlatformDef Def { get; }
    public Vec2 Position { get; private set; }
    public Vec2 DeltaPos { get; private set; }
    public float RotationRad { get; private set; }

    private float _phase;
    private readonly float _angularFrequency;
    private readonly float _halfDistance;

    public PlatformState(PlatformDef def)
    {
        Def = def;
        Position = new Vec2(def.X, def.Y);
        DeltaPos = Vec2.Zero;
        RotationRad = def.Rotation;
        _halfDistance = def.MoveDistance * 0.5f;

        if (def.Kind is PlatformKind.MovingBox or PlatformKind.MovingCircle && _halfDistance > 0.05f && def.MoveSpeed > 0.01f)
        {
            _angularFrequency = def.MoveSpeed / _halfDistance;
            _phase = def.MoveSign < 0 ? MathF.PI : 0f;
        }
    }

    public void Step(float dt)
    {
        var prev = Position;

        if (Def.Kind is PlatformKind.MovingBox or PlatformKind.MovingCircle && _angularFrequency > 0f)
        {
            _phase += _angularFrequency * dt;
            var offset = MathF.Sin(_phase) * _halfDistance;
            Position = Def.MoveAxis == MoveAxisKind.X
                ? new Vec2(Def.X + offset, Def.Y)
                : new Vec2(Def.X, Def.Y + offset);
        }

        if (Def.Kind == PlatformKind.Obstacle && MathF.Abs(Def.RotateSpeed) > 1e-4f)
        {
            RotationRad += Def.RotateSpeed * dt;
        }

        DeltaPos = Position - prev;
    }
}

using Pros.Server.Maps;

namespace Pros.Server.Simulation;

public sealed class ItemEntity
{
    public string Id { get; }
    public BuffType BuffType { get; }
    public Vec2 Position { get; set; }
    public Vec2 MoveDir { get; set; }
    public float Speed { get; set; }
    public int CurrentHits { get; set; }
    public int RequiredHits { get; }
    public float BuffDuration { get; }

    private float _spawnWarmup;
    private float _dartCooldown;
    private float _dartTargetTimer;
    private Vec2 _dartTarget;
    private bool _isDarting;
    private bool _landed;

    public ItemEntity(string id, BuffType buffType, Vec2 spawnPos, Vec2 moveDir, float speed)
    {
        Id = id;
        BuffType = buffType;
        Position = spawnPos;
        MoveDir = moveDir.LengthSquared() > 1e-5f ? moveDir.Normalized() : Vec2.Right;
        Speed = speed;

        (RequiredHits, BuffDuration) = buffType switch
        {
            BuffType.Invincible => (3, 6.0f),
            BuffType.Dashing => (3, 6.0f),
            BuffType.RangeUp => (2, 8.0f),
            BuffType.Heavy => (1, 8.0f),
            BuffType.DoubleDash => (1, 8.0f),
            _ => (1, 6.0f),
        };

        if (buffType is BuffType.Heavy or BuffType.DoubleDash)
        {
            MoveDir = Vec2.Down;
            Speed = MathF.Max(speed, 2.2f);
        }
    }

    public void Step(float dt, MapDefinition map, IReadOnlyList<PlatformState> platforms, IReadOnlyList<PlayerEntity> players, Random rng)
    {
        _spawnWarmup += dt;

        switch (BuffType)
        {
            case BuffType.Heavy:
            case BuffType.DoubleDash:
                StepFallingItem(dt, map, platforms);
                break;

            case BuffType.RangeUp:
                StepBouncingItem(dt, map, platforms);
                break;

            case BuffType.Invincible:
                StepCurvingRunawayItem(dt, map, players);
                break;

            case BuffType.Dashing:
                StepQuidditchItem(dt, map, players, rng);
                break;
        }
    }

    private void StepFallingItem(float dt, MapDefinition map, IReadOnlyList<PlatformState> platforms)
    {
        if (_landed) return;

        var next = Position + MoveDir * (Speed * dt);
        foreach (var plat in platforms)
        {
            if (!plat.Def.IsSolidForMovement) continue;
            if (plat.Def.Kind is PlatformKind.Circle or PlatformKind.MovingCircle)
            {
                if (Geometry2D.CircleVsCircle(next, SimConstants.ItemRadius, plat.Position, plat.Def.Radius, out _, out _))
                {
                    _landed = true;
                    return;
                }
            }
            else if (Geometry2D.CircleVsOrientedBox(next, SimConstants.ItemRadius, plat.Position, plat.Def.Width, plat.Def.Height, plat.RotationRad, out _, out _))
            {
                _landed = true;
                return;
            }
        }

        if (next.Y <= map.Bounds.MinY + 2f)
        {
            next = new Vec2(next.X, map.Bounds.MinY + 2f);
            _landed = true;
        }

        Position = next;
    }

    private void StepBouncingItem(float dt, MapDefinition map, IReadOnlyList<PlatformState> platforms)
    {
        var next = Position + MoveDir * (Speed * dt);

        var minX = map.Bounds.MinX + 2f;
        var maxX = map.Bounds.MaxX - 2f;
        var minY = map.Bounds.MinY + 2f;
        var maxY = map.Bounds.MaxY - 2f;

        if (next.X < minX || next.X > maxX)
        {
            MoveDir = new Vec2(-MoveDir.X, MoveDir.Y).Normalized();
            next = new Vec2(Math.Clamp(next.X, minX, maxX), next.Y);
        }
        if (next.Y < minY || next.Y > maxY)
        {
            MoveDir = new Vec2(MoveDir.X, -MoveDir.Y).Normalized();
            next = new Vec2(next.X, Math.Clamp(next.Y, minY, maxY));
        }

        foreach (var plat in platforms)
        {
            if (!plat.Def.BlocksDash) continue;

            Vec2 normal;
            float pen;
            bool hit = plat.Def.Kind is PlatformKind.Circle or PlatformKind.MovingCircle
                ? Geometry2D.CircleVsCircle(next, SimConstants.ItemRadius, plat.Position, plat.Def.Radius, out normal, out pen)
                : Geometry2D.CircleVsOrientedBox(next, SimConstants.ItemRadius, plat.Position, plat.Def.Width, plat.Def.Height, plat.RotationRad, out normal, out pen);

            if (hit)
            {
                next += normal * pen;
                var dot = Vec2.Dot(MoveDir, normal);
                if (dot < 0f)
                {
                    MoveDir = (MoveDir - 2f * dot * normal).Normalized();
                }
                break;
            }
        }

        Position = next;
    }

    private void StepCurvingRunawayItem(float dt, MapDefinition map, IReadOnlyList<PlayerEntity> players)
    {
        var nearest = FindNearestAlivePlayer(players, out var dist);
        if (nearest is not null && dist < 7.5f)
        {
            var away = (Position - nearest.Position).Normalized();
            if (away.LengthSquared() > 1e-5f)
            {
                var turnRate = 3.2f * dt;
                MoveDir = Vec2.Lerp(MoveDir, away, turnRate).Normalized();
            }
        }

        var next = Position + MoveDir * (Speed * 1.35f * dt);
        ClampAndReflectBounds(ref next, map);
        Position = next;
    }

    private void StepQuidditchItem(float dt, MapDefinition map, IReadOnlyList<PlayerEntity> players, Random rng)
    {
        if (_spawnWarmup < 0.8f) return;

        var nearest = FindNearestAlivePlayer(players, out var dist);
        if (_isDarting)
        {
            _dartTargetTimer -= dt;
            Position = Vec2.Lerp(Position, _dartTarget, Math.Clamp(dt * 6f, 0f, 1f));
            if (_dartTargetTimer <= 0f || Vec2.Distance(Position, _dartTarget) < 0.35f)
            {
                _isDarting = false;
                _dartCooldown = 1.0f + (float)rng.NextDouble() * 0.8f;
            }
            return;
        }

        _dartCooldown -= dt;
        if (nearest is not null && dist < 6.0f && _dartCooldown <= 0f)
        {
            var away = (Position - nearest.Position).Normalized();
            if (away.LengthSquared() < 1e-5f) away = Vec2.Up;
            var dartDist = 5.5f + (float)rng.NextDouble() * 2.5f;
            var target = Position + away * dartDist;
            target = new Vec2(
                Math.Clamp(target.X, map.Bounds.MinX + 3f, map.Bounds.MaxX - 3f),
                Math.Clamp(target.Y, map.Bounds.MinY + 3f, map.Bounds.MaxY - 3f));
            _dartTarget = target;
            _dartTargetTimer = 0.45f;
            _isDarting = true;
        }
    }

    private PlayerEntity? FindNearestAlivePlayer(IReadOnlyList<PlayerEntity> players, out float minDist)
    {
        PlayerEntity? best = null;
        minDist = float.MaxValue;
        foreach (var p in players)
        {
            if (p.LifeState != PlayerLifeState.Alive) continue;
            var d = Vec2.Distance(Position, p.Position);
            if (d < minDist)
            {
                minDist = d;
                best = p;
            }
        }
        return best;
    }

    private void ClampAndReflectBounds(ref Vec2 pos, MapDefinition map)
    {
        var minX = map.Bounds.MinX + 2.5f;
        var maxX = map.Bounds.MaxX - 2.5f;
        var minY = map.Bounds.MinY + 2.5f;
        var maxY = map.Bounds.MaxY - 2.5f;

        if (pos.X < minX || pos.X > maxX)
        {
            MoveDir = new Vec2(-MoveDir.X, MoveDir.Y).Normalized();
            pos = new Vec2(Math.Clamp(pos.X, minX, maxX), pos.Y);
        }
        if (pos.Y < minY || pos.Y > maxY)
        {
            MoveDir = new Vec2(MoveDir.X, -MoveDir.Y).Normalized();
            pos = new Vec2(pos.X, Math.Clamp(pos.Y, minY, maxY));
        }
    }
}

using Pros.Server.Maps;
using Pros.Server.Simulation.Modes;

namespace Pros.Server.Simulation;

/// <summary>
/// Deterministic arena bot AI for solo practice and filling open lobby slots.
/// </summary>
public sealed class BotController
{
    private readonly Dictionary<string, float> _decisionTimers = new();
    private readonly Dictionary<string, float> _dashCooldowns = new();

    public void UpdateBotInput(
        PlayerEntity bot,
        float dt,
        MapDefinition map,
        IReadOnlyList<PlatformState> platforms,
        IReadOnlyList<PlayerEntity> players,
        IGameModeRule modeRule,
        Random rng)
    {
        if (bot.LifeState != PlayerLifeState.Alive)
        {
            bot.Input = default;
            return;
        }

        _decisionTimers.TryGetValue(bot.Id, out var decisionTimer);
        _dashCooldowns.TryGetValue(bot.Id, out var dashCd);
        decisionTimer = MathF.Max(0f, decisionTimer - dt);
        dashCd = MathF.Max(0f, dashCd - dt);

        var input = new PlayerInputState
        {
            LastSeq = bot.Input.LastSeq + 1,
            MoveX = bot.Input.MoveX,
        };

        // 1. Reactive Parry: if a nearby enemy is dashing toward us, trigger defend!
        if (!bot.IsDefending && bot.DefendCooldownTimer <= 0f)
        {
            foreach (var other in players)
            {
                if (other.Id == bot.Id || other.LifeState != PlayerLifeState.Alive || !other.IsDashing)
                    continue;
                var toBot = bot.Position - other.Position;
                var dist = toBot.Length();
                if (dist < 5.5f && Vec2.Dot(toBot.Normalized(), other.DashDir) > 0.55f)
                {
                    input.DefendPressed = true;
                    break;
                }
            }
        }

        // 2. Pick strategic target (Occupation zone or nearest alive foe)
        Vec2 targetPos = Vec2.Zero;
        PlayerEntity? nearestEnemy = null;
        float nearestEnemyDist = float.MaxValue;
        foreach (var other in players)
        {
            if (other.Id == bot.Id || other.LifeState != PlayerLifeState.Alive) continue;
            var d = Vec2.Distance(bot.Position, other.Position);
            if (d < nearestEnemyDist)
            {
                nearestEnemyDist = d;
                nearestEnemy = other;
            }
        }

        if (modeRule is OccupationModeRule occ && (nearestEnemy is null || nearestEnemyDist > 7f))
        {
            targetPos = occ.ZonePosition;
        }
        else if (nearestEnemy is not null)
        {
            targetPos = nearestEnemy.Position;
        }

        // 3. Recovery if near arena edges or falling low
        var safePlat = FindNearestSafePlatform(bot.Position, platforms);
        var needRecovery = bot.Position.Y < map.Bounds.MinY + 5f
            || bot.Position.X < map.Bounds.MinX + 4f
            || bot.Position.X > map.Bounds.MaxX - 4f
            || (!HasGroundDirectlyBelow(bot.Position, platforms) && bot.Velocity.Y < -2f);

        if (needRecovery && safePlat is not null)
        {
            targetPos = new Vec2(safePlat.Position.X, safePlat.Position.Y + 2.5f);
            if (bot.IsGrounded && MathF.Abs(bot.Position.X - safePlat.Position.X) > safePlat.Def.Width * 0.35f)
            {
                input.JumpPressed = true;
            }
            else if (bot.CanDash && bot.Velocity.Y < -3f && dashCd <= 0f)
            {
                var dir = (targetPos - bot.Position).Normalized();
                input.AimX = dir.X;
                input.AimY = MathF.Max(0.45f, dir.Y);
                input.DashPressed = true;
                dashCd = 0.55f;
            }
        }
        else
        {
            // Horizontal pursuit
            var dx = targetPos.X - bot.Position.X;
            if (MathF.Abs(dx) > 1.0f)
            {
                input.MoveX = dx > 0f ? 1f : -1f;
            }
            else if (decisionTimer <= 0f)
            {
                input.MoveX = (float)(rng.NextDouble() * 2.0 - 1.0);
                decisionTimer = 0.35f;
            }

            // Edge safety while grounded: don't walk straight off a small ledge unless jumping
            if (bot.IsGrounded && !HasGroundDirectlyBelow(bot.Position + new Vec2(input.MoveX * 1.4f, 0f), platforms))
            {
                if (targetPos.Y > bot.Position.Y - 1f && rng.NextDouble() < 0.7)
                {
                    input.JumpPressed = true;
                }
                else
                {
                    input.MoveX = -input.MoveX;
                }
            }

            // Jump to gain air-dash capability or reach higher target
            if (bot.IsGrounded && (targetPos.Y > bot.Position.Y + 1.5f || (nearestEnemy is not null && nearestEnemyDist < 8.5f && dashCd <= 0f)))
            {
                if (rng.NextDouble() < 0.14)
                {
                    input.JumpPressed = true;
                }
            }

            // Air dash attack toward nearby enemy
            if (nearestEnemy is not null && bot.CanDash && dashCd <= 0f && nearestEnemyDist < 8.8f)
            {
                var aim = (nearestEnemy.Position - bot.Position).Normalized();
                input.AimX = aim.X;
                input.AimY = aim.Y;
                input.DashPressed = true;
                dashCd = 0.65f;
            }
            else
            {
                var aim = (targetPos - bot.Position).Normalized();
                if (aim.LengthSquared() < 1e-4f) aim = new Vec2(bot.FacingDir, 0f);
                input.AimX = aim.X;
                input.AimY = aim.Y;
            }
        }

        _decisionTimers[bot.Id] = decisionTimer;
        _dashCooldowns[bot.Id] = dashCd;
        bot.Input = input;
    }

    private static bool HasGroundDirectlyBelow(Vec2 pos, IReadOnlyList<PlatformState> platforms)
    {
        foreach (var p in platforms)
        {
            if (!p.Def.IsSolidForMovement || p.Def.Kind is PlatformKind.Wall or PlatformKind.PassableWall)
                continue;
            var halfW = p.Def.Radius > 0f ? p.Def.Radius : p.Def.Width * 0.5f;
            if (MathF.Abs(pos.X - p.Position.X) <= halfW + 0.3f && p.Position.Y <= pos.Y + 0.5f && p.Position.Y >= pos.Y - 12f)
            {
                return true;
            }
        }
        return false;
    }

    private static PlatformState? FindNearestSafePlatform(Vec2 pos, IReadOnlyList<PlatformState> platforms)
    {
        PlatformState? best = null;
        float bestDist = float.MaxValue;
        foreach (var p in platforms)
        {
            if (!p.Def.IsSolidForMovement || p.Def.Kind is PlatformKind.Wall or PlatformKind.PassableWall)
                continue;
            var d = Vec2.Distance(pos, p.Position);
            if (d < bestDist)
            {
                bestDist = d;
                best = p;
            }
        }
        return best;
    }
}

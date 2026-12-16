using System.Text.Json.Serialization;
using Pros.Server.Maps;
using Pros.Server.Simulation.Modes;

namespace Pros.Server.Simulation;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GameEventType
{
    [JsonStringEnumMemberName("spawn")]
    Spawn,
    [JsonStringEnumMemberName("jump")]
    Jump,
    [JsonStringEnumMemberName("land")]
    Land,
    [JsonStringEnumMemberName("dash")]
    Dash,
    [JsonStringEnumMemberName("defend")]
    Defend,
    [JsonStringEnumMemberName("parry")]
    Parry,
    [JsonStringEnumMemberName("clash")]
    Clash,
    [JsonStringEnumMemberName("otc")]
    Otc,
    [JsonStringEnumMemberName("death")]
    Death,
    [JsonStringEnumMemberName("item_hit")]
    ItemHit,
    [JsonStringEnumMemberName("item_take")]
    ItemTake,
    [JsonStringEnumMemberName("wind_start")]
    WindStart,
    [JsonStringEnumMemberName("wind_end")]
    WindEnd,
    [JsonStringEnumMemberName("train_warn")]
    TrainWarn,
    [JsonStringEnumMemberName("train_go")]
    TrainGo,
}

public sealed record GameEvent(
    GameEventType Type,
    float X,
    float Y,
    string? PlayerId = null,
    string? TargetId = null,
    BuffType? Buff = null,
    int? Direction = null
);

public sealed class MatchSimulation
{
    public MapDefinition Map { get; }
    public GameMode Mode { get; }
    public IGameModeRule ModeRule { get; }
    public IReadOnlyList<PlayerEntity> Players => _players;
    public IReadOnlyList<PlatformState> Platforms => _platforms;
    public IReadOnlyList<ItemEntity> Items => _items;
    public WindEventState WindEvent { get; } = new();
    public TrainEventState TrainEvent { get; } = new();
    public List<GameEvent> Events { get; } = new();
    public int Tick { get; private set; }
    public bool AutoSpawnItems { get; set; } = true;
    public bool AutoTriggerMapEvents { get; set; } = true;

    private readonly List<PlayerEntity> _players;
    private readonly List<PlatformState> _platforms;
    private readonly List<ItemEntity> _items = new();
    private readonly BotController _botController = new();
    private readonly Random _rng;

    private float _itemSpawnTimer;
    private int _nextItemSeq;
    private float _mapEventTimer;
    private RoundOutcome? _outcome;

    public MatchSimulation(MapDefinition map, GameMode mode, IEnumerable<PlayerEntity> players, Random? rng = null)
    {
        Map = map;
        Mode = mode;
        _rng = rng ?? new Random();
        _players = players.ToList();
        _platforms = map.Platforms.Select(p => new PlatformState(p)).ToList();

        ModeRule = mode switch
        {
            GameMode.Survive => new SurviveModeRule(),
            GameMode.Occupation => new OccupationModeRule(),
            GameMode.DeathMatch => new DeathMatchModeRule(),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };

        var spawns = map.SpawnPoints.ToList();
        for (int i = 0; i < _players.Count; i++)
        {
            var sp = spawns[i % spawns.Count];
            _players[i].ResetForNewRound(new Vec2(sp.X, sp.Y), 1.4f);
        }

        ModeRule.Initialize(map, _players, _rng);
        _itemSpawnTimer = NextItemDelay();
        _mapEventTimer = NextMapEventDelay();
    }

    public RoundOutcome? Step(float dt = SimConstants.FixedDt)
    {
        Events.Clear();
        if (_outcome.HasValue)
        {
            return _outcome;
        }

        Tick++;

        foreach (var p in _players)
        {
            if (p.IsBot)
            {
                _botController.UpdateBotInput(p, dt, Map, _platforms, _players, ModeRule, _rng);
            }
        }

        foreach (var plat in _platforms)
        {
            plat.Step(dt);
        }

        StepMapEvents(dt);
        StepItems(dt);

        foreach (var p in _players)
        {
            StepPlayer(p, dt);
        }

        ResolveDashAndContactCombat();
        ResolveHazards();
        CheckVoidDeaths();

        var outcome = ModeRule.Step(dt, Map, _players, _rng);
        if (outcome.HasValue)
        {
            _outcome = outcome;
        }
        return _outcome;
    }

    public void RemovePlayer(string playerId)
    {
        var player = _players.FirstOrDefault(p => p.Id == playerId);
        if (player is null) return;
        _players.Remove(player);
        ModeRule.OnPlayerRemoved(playerId);
    }

    public ItemEntity SpawnItem(BuffType buffType, Vec2 pos, Vec2 dir, float speed = 3.0f)
    {
        var item = new ItemEntity($"item-{++_nextItemSeq}", buffType, pos, dir, speed);
        _items.Add(item);
        return item;
    }

    public void TriggerWind(int direction, float duration)
    {
        WindEvent.Active = true;
        WindEvent.Direction = direction >= 0 ? 1 : -1;
        WindEvent.RemainingTime = duration;
        Events.Add(new GameEvent(GameEventType.WindStart, 0f, 0f, Direction: WindEvent.Direction));
    }

    public void TriggerTrain(float y, int direction)
    {
        TrainEvent.Reset();
        TrainEvent.Phase = TrainPhase.Warning;
        TrainEvent.Y = y;
        TrainEvent.Direction = direction >= 0 ? 1 : -1;
        TrainEvent.X = TrainEvent.Direction > 0 ? -SimConstants.TrainHalfSpan : SimConstants.TrainHalfSpan;
        TrainEvent.Timer = SimConstants.TrainWarnDuration;
        Events.Add(new GameEvent(GameEventType.TrainWarn, 0f, y, Direction: TrainEvent.Direction));
    }

    private void StepMapEvents(float dt)
    {
        if (WindEvent.Active)
        {
            WindEvent.RemainingTime -= dt;
            if (WindEvent.RemainingTime <= 0f)
            {
                WindEvent.Reset();
                Events.Add(new GameEvent(GameEventType.WindEnd, 0f, 0f));
            }
        }

        if (TrainEvent.Phase == TrainPhase.Warning)
        {
            TrainEvent.Timer -= dt;
            if (TrainEvent.Timer <= 0f)
            {
                TrainEvent.Phase = TrainPhase.Moving;
                Events.Add(new GameEvent(GameEventType.TrainGo, TrainEvent.X, TrainEvent.Y, Direction: TrainEvent.Direction));
            }
        }
        else if (TrainEvent.Phase == TrainPhase.Moving)
        {
            TrainEvent.X += TrainEvent.Direction * SimConstants.TrainSpeed * dt;
            if (MathF.Abs(TrainEvent.X) > SimConstants.TrainHalfSpan + SimConstants.TrainWidth)
            {
                TrainEvent.Reset();
            }
        }

        if (AutoTriggerMapEvents && !WindEvent.Active && TrainEvent.Phase == TrainPhase.None)
        {
            _mapEventTimer -= dt;
            if (_mapEventTimer <= 0f)
            {
                _mapEventTimer = NextMapEventDelay();
                if (_rng.Next(2) == 0)
                {
                    var dir = _rng.Next(2) == 0 ? -1 : 1;
                    var dur = SimConstants.WindMinDuration
                        + (float)_rng.NextDouble() * (SimConstants.WindMaxDuration - SimConstants.WindMinDuration);
                    TriggerWind(dir, dur);
                }
                else
                {
                    var dir = _rng.Next(2) == 0 ? -1 : 1;
                    var y = Map.Bounds.MinY + 4f + (float)_rng.NextDouble() * MathF.Max(4f, (Map.Bounds.MaxY - Map.Bounds.MinY) - 8f);
                    TriggerTrain(y, dir);
                }
            }
        }
    }

    private void StepItems(float dt)
    {
        if (AutoSpawnItems && _items.Count < SimConstants.MaxActiveItems)
        {
            _itemSpawnTimer -= dt;
            if (_itemSpawnTimer <= 0f)
            {
                _itemSpawnTimer = NextItemDelay();
                var buffValues = Enum.GetValues<BuffType>();
                var buff = buffValues[_rng.Next(buffValues.Length)];
                var sp = Map.SpawnPoints[_rng.Next(Map.SpawnPoints.Count)];
                var pos = new Vec2(
                    Math.Clamp(sp.X + (float)(_rng.NextDouble() * 4 - 2), Map.Bounds.MinX + 4f, Map.Bounds.MaxX - 4f),
                    Math.Clamp(sp.Y + 2f, Map.Bounds.MinY + 4f, Map.Bounds.MaxY - 3f));
                var angle = (float)(_rng.NextDouble() * Math.PI * 2.0);
                var dir = new Vec2(MathF.Cos(angle), MathF.Sin(angle));
                SpawnItem(buff, pos, dir, 3.2f);
            }
        }

        foreach (var item in _items)
        {
            item.Step(dt, Map, _platforms, _players, _rng);
        }
    }

    private void StepPlayer(PlayerEntity p, float dt)
    {
        p.PreviousPosition = p.Position;

        if (p.LifeState == PlayerLifeState.Spawning)
        {
            p.SpawnTimer -= dt;
            if (p.SpawnTimer <= 0f)
            {
                p.LifeState = PlayerLifeState.Alive;
                p.Position = p.SpawnPosition;
                p.Velocity = Vec2.Zero;
                p.HasCompletedInitialSpawn = true;
                Events.Add(new GameEvent(GameEventType.Spawn, p.Position.X, p.Position.Y, PlayerId: p.Id));
            }
            return;
        }

        if (p.LifeState == PlayerLifeState.Dead)
        {
            if (ModeRule.ShouldReviveOnDeath)
            {
                p.SpawnTimer -= dt;
                if (p.SpawnTimer <= 0f)
                {
                    var sp = Map.SpawnPoints[_rng.Next(Map.SpawnPoints.Count)];
                    p.BeginSpawn(new Vec2(sp.X, sp.Y), 0.75f);
                }
            }
            return;
        }

        if (p.LifeState == PlayerLifeState.KnockedOut)
        {
            p.Velocity = new Vec2(p.Velocity.X, MathF.Max(p.Velocity.Y + SimConstants.KnockedOutGravity * dt, SimConstants.MaxFallSpeed));
            p.Position += p.Velocity * dt;
            return;
        }

        // Tick active buffs independently (fixes PROS combined-flag switch bug)
        if (p.ActiveBuffs.Count > 0)
        {
            var expired = new List<BuffType>();
            foreach (var key in p.ActiveBuffs.Keys.ToList())
            {
                var remaining = p.ActiveBuffs[key] - dt;
                if (remaining <= 0f)
                {
                    expired.Add(key);
                }
                else
                {
                    p.ActiveBuffs[key] = remaining;
                }
            }
            foreach (var key in expired)
            {
                p.ActiveBuffs.Remove(key);
            }
        }

        if (p.LastAttackedTimer > 0f)
        {
            p.LastAttackedTimer -= dt;
            if (p.LastAttackedTimer <= 0f)
            {
                p.LastAttackerId = null;
            }
        }

        if (p.DefendCooldownTimer > 0f)
        {
            p.DefendCooldownTimer = MathF.Max(0f, p.DefendCooldownTimer - dt);
        }

        if (p.IsDefending)
        {
            p.DefendTimer -= dt;
            if (p.DefendTimer <= 0f)
            {
                p.IsDefending = false;
                p.DefendTimer = 0f;
            }
        }

        var aim = new Vec2(p.Input.AimX, p.Input.AimY);
        if (aim.LengthSquared() > 1e-4f)
        {
            p.AimDir = aim.Normalized();
        }

        var moveX = Math.Clamp(p.Input.MoveX, -1f, 1f);
        if (MathF.Abs(moveX) > 0.05f)
        {
            p.FacingDir = moveX > 0f ? 1 : -1;
        }

        if (p.Input.DefendPressed)
        {
            p.Input.DefendPressed = false;
            if (!p.IsDefending && !p.IsDashing && p.DefendCooldownTimer <= 0f)
            {
                p.IsDefending = true;
                p.DefendTimer = SimConstants.DefendDuration;
                p.DefendCooldownTimer = SimConstants.DefendCooldown;
                Events.Add(new GameEvent(GameEventType.Defend, p.Position.X, p.Position.Y, PlayerId: p.Id));
            }
        }

        if (p.Input.JumpPressed)
        {
            p.Input.JumpPressed = false;
            p.JumpBufferTimer = SimConstants.JumpBufferTime;
        }
        else if (p.JumpBufferTimer > 0f)
        {
            p.JumpBufferTimer = MathF.Max(0f, p.JumpBufferTimer - dt);
        }

        if (p.Input.DashPressed)
        {
            p.Input.DashPressed = false;
            if (p.CanDash)
            {
                BeginDash(p);
                return;
            }
        }

        if (p.IsDashing)
        {
            p.DashTimer += dt;
            var t = Math.Clamp(p.DashTimer / MathF.Max(0.01f, p.DashDuration), 0f, 1f);
            p.Position = Vec2.Lerp(p.DashStart, p.DashTarget, t);

            if (p.DashTimer >= p.DashDuration)
            {
                p.IsDashing = false;
                p.Velocity = p.DashDir * 2.5f;
            }
            return;
        }

        // Carry player with moving platform they stood on last tick
        if (p.IsGrounded && p.GroundedPlatformId.HasValue)
        {
            var carrier = _platforms.FirstOrDefault(pl => pl.Def.Id == p.GroundedPlatformId.Value);
            if (carrier is not null)
            {
                p.Position += carrier.DeltaPos;
            }
        }

        var targetVx = moveX * SimConstants.MoveSpeed;
        var accel = p.IsGrounded ? SimConstants.GroundAccel : SimConstants.AirAccel;
        var nextVx = MoveToward(p.Velocity.X, targetVx, accel * dt);

        if (WindEvent.Active)
        {
            nextVx += WindEvent.Direction * SimConstants.WindPower * dt;
        }

        var nextVy = p.Velocity.Y;

        if (p.IsGrounded)
        {
            p.CoyoteTimer = SimConstants.CoyoteTime;
            p.AirDashesUsed = 0;
        }
        else if (p.CoyoteTimer > 0f)
        {
            p.CoyoteTimer = MathF.Max(0f, p.CoyoteTimer - dt);
        }

        if (p.JumpBufferTimer > 0f)
        {
            if (p.CoyoteTimer > 0f || p.IsGrounded)
            {
                nextVy = SimConstants.JumpSpeed;
                p.IsGrounded = false;
                p.GroundedPlatformId = null;
                p.CoyoteTimer = 0f;
                p.JumpBufferTimer = 0f;
                Events.Add(new GameEvent(GameEventType.Jump, p.Position.X, p.Position.Y, PlayerId: p.Id));
            }
            else if (p.IsWallSliding)
            {
                nextVy = SimConstants.JumpSpeed * 0.92f;
                nextVx = p.WallSlideNormalX * SimConstants.MoveSpeed * 1.15f;
                p.IsWallSliding = false;
                p.JumpBufferTimer = 0f;
                Events.Add(new GameEvent(GameEventType.Jump, p.Position.X, p.Position.Y, PlayerId: p.Id));
            }
        }

        nextVy += SimConstants.Gravity * dt;
        var fallLimit = p.IsWallSliding ? SimConstants.WallSlideMaxFall : SimConstants.MaxFallSpeed;
        if (nextVy < fallLimit)
        {
            nextVy = fallLimit;
        }

        p.Velocity = new Vec2(nextVx, nextVy);
        p.Position += p.Velocity * dt;

        ResolveWorldCollisions(p, moveX);
    }

    private void BeginDash(PlayerEntity p)
    {
        var dir = p.AimDir.LengthSquared() > 1e-4f ? p.AimDir.Normalized() : new Vec2(p.FacingDir, 0f);
        var target = p.Position + dir * SimConstants.DashDistance;
        var bestT = 1f;

        foreach (var plat in _platforms)
        {
            if (!plat.Def.BlocksDash) continue;

            bool hit;
            float tHit;
            if (plat.Def.Kind is PlatformKind.Circle or PlatformKind.MovingCircle)
            {
                hit = Geometry2D.SegmentVsCircle(p.Position, target, plat.Position, plat.Def.Radius + SimConstants.PlayerRadius, out tHit);
            }
            else
            {
                hit = Geometry2D.SegmentVsOrientedBox(
                    p.Position,
                    target,
                    plat.Position,
                    plat.Def.Width,
                    plat.Def.Height,
                    plat.RotationRad,
                    SimConstants.PlayerRadius,
                    out tHit);
            }

            if (hit && tHit < bestT)
            {
                bestT = tHit;
            }
        }

        var clampedTarget = Vec2.Lerp(p.Position, target, Math.Clamp(bestT, 0.05f, 1f));
        var distRatio = Vec2.Distance(p.Position, clampedTarget) / SimConstants.DashDistance;

        p.IsDashing = true;
        p.DashStart = p.Position;
        p.DashTarget = clampedTarget;
        p.DashDir = dir;
        p.DashTimer = 0f;
        p.DashDuration = MathF.Max(0.05f, SimConstants.DashDuration * distRatio);
        p.AirDashesUsed++;
        p.IsGrounded = false;
        p.GroundedPlatformId = null;
        p.IsWallSliding = false;
        p.Velocity = Vec2.Zero;
        p.DashHitEntityIds.Clear();

        Events.Add(new GameEvent(GameEventType.Dash, p.Position.X, p.Position.Y, PlayerId: p.Id));
    }

    private void ResolveWorldCollisions(PlayerEntity p, float moveX)
    {
        var wasGrounded = p.IsGrounded;
        p.IsGrounded = false;
        p.GroundedPlatformId = null;
        p.IsWallSliding = false;
        p.WallSlideNormalX = 0f;

        for (int iter = 0; iter < 2; iter++)
        {
            foreach (var plat in _platforms)
            {
                if (!plat.Def.IsSolidForMovement) continue;

                Vec2 normal;
                float pen;
                bool hit = plat.Def.Kind is PlatformKind.Circle or PlatformKind.MovingCircle
                    ? Geometry2D.CircleVsCircle(p.Position, SimConstants.PlayerRadius, plat.Position, plat.Def.Radius, out normal, out pen)
                    : Geometry2D.CircleVsOrientedBox(p.Position, SimConstants.PlayerRadius, plat.Position, plat.Def.Width, plat.Def.Height, plat.RotationRad, out normal, out pen);

                if (!hit) continue;

                p.Position += normal * pen;

                var vn = Vec2.Dot(p.Velocity, normal);
                if (vn < 0f)
                {
                    p.Velocity -= normal * vn;
                }

                if (normal.Y > 0.55f)
                {
                    p.IsGrounded = true;
                    p.GroundedPlatformId = plat.Def.Id;
                    p.AirDashesUsed = 0;
                }
                else if (plat.Def.Kind is PlatformKind.Wall or PlatformKind.PassableWall
                    && MathF.Abs(normal.X) > 0.7f
                    && ((normal.X < 0f && moveX > 0.1f) || (normal.X > 0f && moveX < -0.1f)))
                {
                    p.IsWallSliding = true;
                    p.WallSlideNormalX = normal.X > 0f ? 1f : -1f;
                }
            }
        }

        if (p.IsGrounded && !wasGrounded)
        {
            Events.Add(new GameEvent(GameEventType.Land, p.Position.X, p.Position.Y, PlayerId: p.Id));
        }
    }

    private void ResolveDashAndContactCombat()
    {
        // 1. Dashing players vs items and opponents
        foreach (var attacker in _players)
        {
            if (attacker.LifeState != PlayerLifeState.Alive || !attacker.IsDashing)
                continue;

            var hitRadius = attacker.DashHitRadius;

            // Check items
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                var item = _items[i];
                if (attacker.DashHitEntityIds.Contains(item.Id)) continue;
                if (Geometry2D.CircleVsCircle(attacker.Position, hitRadius, item.Position, SimConstants.ItemRadius, out _, out _))
                {
                    attacker.DashHitEntityIds.Add(item.Id);
                    item.CurrentHits++;
                    Events.Add(new GameEvent(GameEventType.ItemHit, item.Position.X, item.Position.Y, PlayerId: attacker.Id, TargetId: item.Id, Buff: item.BuffType));
                    if (item.CurrentHits >= item.RequiredHits)
                    {
                        _items.RemoveAt(i);
                        attacker.ApplyBuff(item.BuffType, item.BuffDuration);
                        Events.Add(new GameEvent(GameEventType.ItemTake, item.Position.X, item.Position.Y, PlayerId: attacker.Id, TargetId: item.Id, Buff: item.BuffType));
                    }
                }
            }

            // Check opponents
            foreach (var target in _players)
            {
                if (target.Id == attacker.Id || target.LifeState != PlayerLifeState.Alive) continue;
                if (attacker.DashHitEntityIds.Contains(target.Id)) continue;

                if (!Geometry2D.CircleVsCircle(attacker.Position, hitRadius, target.Position, SimConstants.PlayerRadius, out _, out _))
                    continue;

                attacker.DashHitEntityIds.Add(target.Id);
                target.DashHitEntityIds.Add(attacker.Id);

                // Fixed PROS bug: always clear attacker's dashing state cleanly on collision!
                attacker.IsDashing = false;

                if (target.IsDashing)
                {
                    target.IsDashing = false;
                    var sep = (attacker.Position - target.Position).Normalized();
                    if (sep.LengthSquared() < 1e-4f) sep = -attacker.DashDir;
                    var bounceSpeed = SimConstants.OtcLaunchSpeed * SimConstants.BounceSpeedMultiplier;
                    attacker.Velocity = new Vec2(sep.X, MathF.Max(0.35f, MathF.Abs(sep.Y))).Normalized() * bounceSpeed;
                    target.Velocity = new Vec2(-sep.X, MathF.Max(0.35f, MathF.Abs(sep.Y))).Normalized() * bounceSpeed;
                    Events.Add(new GameEvent(GameEventType.Clash, (attacker.Position.X + target.Position.X) * 0.5f, (attacker.Position.Y + target.Position.Y) * 0.5f, PlayerId: attacker.Id, TargetId: target.Id));
                }
                else if (target.IsDefending)
                {
                    // Timed parry reflects attacker!
                    Events.Add(new GameEvent(GameEventType.Parry, target.Position.X, target.Position.Y, PlayerId: target.Id, TargetId: attacker.Id));
                    LaunchOTC(attacker, target.Id, -attacker.DashDir);
                }
                else if (target.ActiveBuffs.ContainsKey(BuffType.Invincible))
                {
                    attacker.Velocity = -attacker.DashDir * (SimConstants.OtcLaunchSpeed * 0.35f);
                }
                else
                {
                    LaunchOTC(target, attacker.Id, attacker.DashDir);
                }

                break;
            }
        }

        // 2. Dashing-buff contact aura (fixed commented-out OnCollisionEnter2D in PROS!)
        foreach (var auraHolder in _players)
        {
            if (auraHolder.LifeState != PlayerLifeState.Alive
                || auraHolder.IsDashing
                || !auraHolder.ActiveBuffs.ContainsKey(BuffType.Dashing))
                continue;

            foreach (var target in _players)
            {
                if (target.Id == auraHolder.Id || target.LifeState != PlayerLifeState.Alive) continue;
                if (!Geometry2D.CircleVsCircle(auraHolder.Position, SimConstants.PlayerRadius * 1.15f, target.Position, SimConstants.PlayerRadius, out _, out _))
                    continue;

                var dir = (target.Position - auraHolder.Position).Normalized();
                if (dir.LengthSquared() < 1e-4f) dir = new Vec2(auraHolder.FacingDir, 0.5f).Normalized();

                if (target.IsDefending)
                {
                    Events.Add(new GameEvent(GameEventType.Parry, target.Position.X, target.Position.Y, PlayerId: target.Id, TargetId: auraHolder.Id));
                    LaunchOTC(auraHolder, target.Id, -dir);
                }
                else if (!target.ActiveBuffs.ContainsKey(BuffType.Invincible))
                {
                    LaunchOTC(target, auraHolder.Id, dir);
                }
            }
        }
    }

    private void ResolveHazards()
    {
        foreach (var p in _players)
        {
            if (p.LifeState != PlayerLifeState.Alive || p.IsInvulnerable) continue;

            // Obstacle sawblades
            foreach (var plat in _platforms)
            {
                if (plat.Def.Kind != PlatformKind.Obstacle) continue;
                if (Geometry2D.CircleVsCircle(p.Position, SimConstants.PlayerRadius, plat.Position, plat.Def.Radius, out var normal, out _))
                {
                    LaunchOTC(p, null, normal);
                    break;
                }
            }

            if (p.LifeState != PlayerLifeState.Alive) continue;

            // Moving train
            if (TrainEvent.Phase == TrainPhase.Moving && !TrainEvent.HitPlayerIds.Contains(p.Id))
            {
                if (Geometry2D.CircleVsOrientedBox(
                    p.Position,
                    SimConstants.PlayerRadius,
                    new Vec2(TrainEvent.X, TrainEvent.Y),
                    SimConstants.TrainWidth,
                    SimConstants.TrainHeight,
                    0f,
                    out _,
                    out _))
                {
                    TrainEvent.HitPlayerIds.Add(p.Id);
                    var dir = new Vec2(TrainEvent.Direction, 0.75f).Normalized();
                    LaunchOTC(p, null, dir);
                }
            }
        }
    }

    private void CheckVoidDeaths()
    {
        foreach (var p in _players)
        {
            if (p.LifeState is not (PlayerLifeState.Alive or PlayerLifeState.KnockedOut))
                continue;

            if (p.Position.Length() >= Map.DeathDistance || p.Position.Y < Map.Bounds.MinY - 14f)
            {
                p.LifeState = PlayerLifeState.Dead;
                p.IsDashing = false;
                p.IsDefending = false;
                p.Velocity = Vec2.Zero;
                Events.Add(new GameEvent(GameEventType.Death, p.Position.X, p.Position.Y, PlayerId: p.Id, TargetId: p.LastAttackerId));
                ModeRule.OnPlayerDied(p, _players);
                if (ModeRule.ShouldReviveOnDeath)
                {
                    p.SpawnTimer = SimConstants.ReviveDelay;
                }
            }
        }
    }

    private void LaunchOTC(PlayerEntity victim, string? attackerId, Vec2 rawDir)
    {
        var dir = rawDir.LengthSquared() > 1e-5f ? rawDir.Normalized() : Vec2.Up;
        // Match PROS PlayerOTC upward-protection so knockouts fly dramatically instead of pinning into floor
        if (dir.Y < 0f)
        {
            dir = new Vec2(dir.X, -dir.Y);
        }
        if (MathF.Abs(dir.X) < 0.08f)
        {
            dir = new Vec2(_rng.Next(2) == 0 ? -0.4f : 0.4f, dir.Y);
        }
        if (dir.Y < 0.2f)
        {
            dir = new Vec2(dir.X, 0.35f);
        }
        dir = dir.Normalized();

        var mult = victim.ActiveBuffs.ContainsKey(BuffType.Heavy) ? SimConstants.HeavyKnockbackMultiplier : 1f;
        victim.IsDashing = false;
        victim.IsDefending = false;
        victim.IsGrounded = false;
        victim.GroundedPlatformId = null;

        if (attackerId is not null)
        {
            victim.LastAttackerId = attackerId;
            victim.LastAttackedTimer = SimConstants.KillAttributionWindow;
        }

        if (victim.ActiveBuffs.ContainsKey(BuffType.Heavy))
        {
            // Heavy buff resists full OTC knockout and absorbs impact as heavy impulse
            victim.Velocity = dir * (SimConstants.OtcLaunchSpeed * mult);
        }
        else
        {
            victim.LifeState = PlayerLifeState.KnockedOut;
            victim.Velocity = dir * SimConstants.OtcLaunchSpeed;
        }

        Events.Add(new GameEvent(GameEventType.Otc, victim.Position.X, victim.Position.Y, PlayerId: victim.Id, TargetId: attackerId));
    }

    private float NextItemDelay() =>
        SimConstants.ItemSpawnMinDelay + (float)_rng.NextDouble() * (SimConstants.ItemSpawnMaxDelay - SimConstants.ItemSpawnMinDelay);

    private float NextMapEventDelay() =>
        SimConstants.MapEventMinDelay + (float)_rng.NextDouble() * (SimConstants.MapEventMaxDelay - SimConstants.MapEventMinDelay);

    private static float MoveToward(float current, float target, float maxDelta)
    {
        if (MathF.Abs(target - current) <= maxDelta) return target;
        return current + MathF.Sign(target - current) * maxDelta;
    }
}

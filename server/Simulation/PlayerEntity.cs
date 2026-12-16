using System.Text.Json.Serialization;

namespace Pros.Server.Simulation;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PlayerLifeState
{
    [JsonStringEnumMemberName("spawning")]
    Spawning,
    [JsonStringEnumMemberName("alive")]
    Alive,
    [JsonStringEnumMemberName("knocked_out")]
    KnockedOut,
    [JsonStringEnumMemberName("dead")]
    Dead,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BuffType
{
    [JsonStringEnumMemberName("invincible")]
    Invincible,
    [JsonStringEnumMemberName("dashing")]
    Dashing,
    [JsonStringEnumMemberName("range_up")]
    RangeUp,
    [JsonStringEnumMemberName("heavy")]
    Heavy,
    [JsonStringEnumMemberName("double_dash")]
    DoubleDash,
}

public struct PlayerInputState
{
    public float MoveX;
    public bool JumpPressed;
    public bool DashPressed;
    public bool DefendPressed;
    public float AimX;
    public float AimY;
    public int LastSeq;
}

public sealed class PlayerEntity
{
    public string Id { get; }
    public string NickName { get; set; }
    public string Color { get; set; }
    public bool IsBot { get; }

    public int Score { get; set; }
    public PlayerLifeState LifeState { get; set; } = PlayerLifeState.Spawning;

    public Vec2 Position { get; set; }
    public Vec2 Velocity { get; set; }
    public Vec2 PreviousPosition { get; set; }
    public int FacingDir { get; set; } = 1;
    public Vec2 AimDir { get; set; } = Vec2.Right;

    public bool IsGrounded { get; set; }
    public bool IsWallSliding { get; set; }
    public float WallSlideNormalX { get; set; }
    public int? GroundedPlatformId { get; set; }

    public float CoyoteTimer { get; set; }
    public float JumpBufferTimer { get; set; }

    public bool IsDashing { get; set; }
    public float DashTimer { get; set; }
    public float DashDuration { get; set; } = SimConstants.DashDuration;
    public Vec2 DashStart { get; set; }
    public Vec2 DashTarget { get; set; }
    public Vec2 DashDir { get; set; } = Vec2.Right;
    public int AirDashesUsed { get; set; }
    public HashSet<string> DashHitEntityIds { get; } = new();

    public bool IsDefending { get; set; }
    public float DefendTimer { get; set; }
    public float DefendCooldownTimer { get; set; }

    public float SpawnTimer { get; set; }
    public Vec2 SpawnPosition { get; set; }
    public bool HasCompletedInitialSpawn { get; set; }

    public string? LastAttackerId { get; set; }
    public float LastAttackedTimer { get; set; }

    public Dictionary<BuffType, float> ActiveBuffs { get; } = new();
    public PlayerInputState Input;

    public PlayerEntity(string id, string nickName, string color, bool isBot = false)
    {
        Id = id;
        NickName = nickName;
        Color = color;
        IsBot = isBot;
    }

    public int MaxAirDashes => ActiveBuffs.ContainsKey(BuffType.DoubleDash) ? 2 : 1;

    public bool CanDash =>
        LifeState == PlayerLifeState.Alive
        && !IsGrounded
        && !IsDashing
        && !IsDefending
        && AirDashesUsed < MaxAirDashes;

    public bool IsInvulnerable =>
        IsDefending || ActiveBuffs.ContainsKey(BuffType.Invincible);

    public float DashHitRadius =>
        SimConstants.PlayerRadius * (ActiveBuffs.ContainsKey(BuffType.RangeUp)
            ? SimConstants.RangeUpDashHitMultiplier
            : SimConstants.BaseDashHitMultiplier);

    public void BeginSpawn(Vec2 spawnPos, float delay)
    {
        LifeState = PlayerLifeState.Spawning;
        SpawnPosition = spawnPos;
        Position = spawnPos;
        PreviousPosition = spawnPos;
        Velocity = Vec2.Zero;
        SpawnTimer = delay;
        IsGrounded = false;
        IsWallSliding = false;
        GroundedPlatformId = null;
        CoyoteTimer = 0f;
        JumpBufferTimer = 0f;
        IsDashing = false;
        DashTimer = 0f;
        AirDashesUsed = 0;
        DashHitEntityIds.Clear();
        IsDefending = false;
        DefendTimer = 0f;
        DefendCooldownTimer = 0f;
        LastAttackerId = null;
        LastAttackedTimer = 0f;
        ActiveBuffs.Clear();
    }

    public void ResetForNewRound(Vec2 spawnPos, float delay)
    {
        HasCompletedInitialSpawn = false;
        Input = default;
        BeginSpawn(spawnPos, delay);
    }

    public void ApplyBuff(BuffType buff, float duration)
    {
        ActiveBuffs[buff] = duration;
    }
}

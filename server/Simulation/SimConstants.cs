namespace Pros.Server.Simulation;

public static class SimConstants
{
    public const int TickRate = 60;
    public const float FixedDt = 1f / TickRate;
    public const int SnapshotEveryTicks = 2; // 30 Hz state snapshots

    public const float MoveSpeed = 10.5f;
    public const float GroundAccel = 95f;
    public const float AirAccel = 60f;
    public const float Gravity = -30f;
    public const float MaxFallSpeed = -28f;
    public const float WallSlideMaxFall = -1.2f;

    public const float JumpSpeed = 17.5f;
    public const float CoyoteTime = 0.09f;
    public const float JumpBufferTime = 0.10f;

    public const float PlayerRadius = 0.85f;

    public const float DashDistance = 8.5f;
    public const float DashDuration = 0.26f;
    public const float BaseDashHitMultiplier = 1.55f;
    public const float RangeUpDashHitMultiplier = 3.0f;

    // Fixed PROS bug: defendTime (0.7s) is strictly shorter than defendCooldown (2.0s)
    public const float DefendDuration = 0.70f;
    public const float DefendCooldown = 2.0f;

    public const float OtcLaunchSpeed = 36f;
    public const float BounceSpeedMultiplier = 0.48f;
    public const float HeavyKnockbackMultiplier = 0.28f;
    public const float KnockedOutGravity = -10f;

    public const float ReviveDelay = 2.5f;
    public const float RoundWinnerDuration = 3.5f;
    public const int TargetWinScore = 4;

    public const float ItemSpawnMinDelay = 6f;
    public const float ItemSpawnMaxDelay = 10f;
    public const int MaxActiveItems = 3;
    public const float ItemRadius = 0.85f;

    public const float MapEventMinDelay = 14f;
    public const float MapEventMaxDelay = 24f;
    public const float WindPower = 18f;
    public const float WindMinDuration = 6f;
    public const float WindMaxDuration = 9f;

    public const float TrainWarnDuration = 3.0f;
    public const float TrainSpeed = 62f;
    public const float TrainWidth = 10f;
    public const float TrainHeight = 3.2f;
    public const float TrainHalfSpan = 42f;

    public const float OccupationRadius = 4.5f;
    public const float OccupationTargetSeconds = 8.0f;
    public const float OccupationMinRelocate = 35f;
    public const float OccupationMaxRelocate = 45f;

    public const float DeathMatchRoundDuration = 45.0f;
    public const float KillAttributionWindow = 5.0f;
}

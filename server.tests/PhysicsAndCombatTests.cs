using Pros.Server.Maps;
using Pros.Server.Simulation;
using Pros.Server.Simulation.Modes;
using Xunit;

namespace Pros.Server.Tests;

public sealed class PhysicsAndCombatTests
{
    [Fact]
    public void GroundedPlayerCannotDash_AndNonDoubleDashAirPlayerOnlyDashesOnce()
    {
        var p1 = new PlayerEntity("p1", "Alice", "#ff595e");
        var p2 = new PlayerEntity("p2", "Bob", "#1982c4");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(), GameMode.Survive, p1, p2);

        // Settle p1 onto floor
        for (int i = 0; i < 40; i++) sim.Step();
        Assert.True(p1.IsGrounded);

        // Attempt dash while grounded -> must NOT dash (fixes PROS free ground-dash bug)
        p1.Input.DashPressed = true;
        p1.Input.AimX = 1f;
        p1.Input.AimY = 0f;
        sim.Step();
        Assert.False(p1.IsDashing);
        Assert.Equal(0, p1.AirDashesUsed);

        // Jump into air, then dash once
        p1.Input.JumpPressed = true;
        sim.Step();
        Assert.False(p1.IsGrounded);

        p1.Input.DashPressed = true;
        sim.Step();
        Assert.True(p1.IsDashing);
        Assert.Equal(1, p1.AirDashesUsed);

        // Wait for dash to finish while still airborne
        for (int i = 0; i < 20; i++) sim.Step();
        Assert.False(p1.IsDashing);
        Assert.False(p1.IsGrounded);

        // Attempt second air dash without DoubleDash buff -> must NOT dash!
        p1.Input.DashPressed = true;
        sim.Step();
        Assert.False(p1.IsDashing);
    }

    [Fact]
    public void DashBlockedBySolidWall_ButPassesThroughPassableWall()
    {
        var solidWall = new PlatformDef(1, PlatformKind.Wall, 0f, 0f, 1f, 10f, 0f, 0f, "#ffffff", 1f, MoveAxisKind.None, 0f, 0f, 1, 0f);
        var p1 = new PlayerEntity("p1", "A", "#ff0000");
        var p2 = new PlayerEntity("p2", "B", "#00ff00");
        var simSolid = TestMaps.CreateReadySim(TestMaps.FlatArena(solidWall), GameMode.Survive, p1, p2);

        p1.Position = new Vec2(-3f, 2f);
        p1.Velocity = Vec2.Zero;
        p1.IsGrounded = false;
        p1.AirDashesUsed = 0;
        p1.Input.AimX = 1f;
        p1.Input.AimY = 0f;
        p1.Input.DashPressed = true;
        for (int i = 0; i < 20; i++) simSolid.Step();
        Assert.True(p1.Position.X < 0f, $"Expected solid wall to block dash, got X={p1.Position.X}");

        var passableWall = new PlatformDef(1, PlatformKind.PassableWall, 0f, 0f, 1f, 10f, 0f, 0f, "#717171", 0.5f, MoveAxisKind.None, 0f, 0f, 1, 0f);
        var q1 = new PlayerEntity("q1", "A", "#ff0000");
        var q2 = new PlayerEntity("q2", "B", "#00ff00");
        var simPass = TestMaps.CreateReadySim(TestMaps.FlatArena(passableWall), GameMode.Survive, q1, q2);

        q1.Position = new Vec2(-3f, 2f);
        q1.Velocity = Vec2.Zero;
        q1.IsGrounded = false;
        q1.AirDashesUsed = 0;
        q1.Input.AimX = 1f;
        q1.Input.AimY = 0f;
        q1.Input.DashPressed = true;
        for (int i = 0; i < 20; i++) simPass.Step();
        Assert.True(q1.Position.X > 1f, $"Expected dash to pass through PassableWall, got X={q1.Position.X}");
    }

    [Fact]
    public void DashHitClearsAttackerIsDashingAndLaunchesTarget()
    {
        var p1 = new PlayerEntity("p1", "Attacker", "#ff0000");
        var p2 = new PlayerEntity("p2", "Target", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(), GameMode.Survive, p1, p2);

        p1.Position = new Vec2(-2f, 2f);
        p2.Position = new Vec2(2f, 2f);
        p1.IsGrounded = false;
        p2.IsGrounded = false;
        p1.AirDashesUsed = 0;
        p1.Input.AimX = 1f;
        p1.Input.AimY = 0f;
        p1.Input.DashPressed = true;

        bool otcSeen = false;
        for (int i = 0; i < 20; i++)
        {
            sim.Step();
            if (sim.Events.Any(e => e.Type == GameEventType.Otc)) otcSeen = true;
        }

        Assert.True(otcSeen);
        Assert.False(p1.IsDashing); // Fixed PROS yield break bug
        Assert.Equal(PlayerLifeState.KnockedOut, p2.LifeState);
        Assert.Equal("p1", p2.LastAttackerId);
    }

    [Fact]
    public void DefendParriesIncomingDash_AndCannotBeHeldContinuously()
    {
        var p1 = new PlayerEntity("p1", "Attacker", "#ff0000");
        var p2 = new PlayerEntity("p2", "Defender", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(), GameMode.Survive, p1, p2);

        p1.Position = new Vec2(-2f, 2f);
        p2.Position = new Vec2(2f, 2f);
        p1.IsGrounded = false;
        p2.IsGrounded = false;
        p1.AirDashesUsed = 0;

        p2.Input.DefendPressed = true;
        p1.Input.AimX = 1f;
        p1.Input.AimY = 0f;
        p1.Input.DashPressed = true;

        bool parrySeen = false;
        for (int i = 0; i < 20; i++)
        {
            sim.Step();
            if (sim.Events.Any(e => e.Type == GameEventType.Parry)) parrySeen = true;
        }

        Assert.True(parrySeen);
        Assert.Equal(PlayerLifeState.KnockedOut, p1.LifeState);
        Assert.Equal(PlayerLifeState.Alive, p2.LifeState);
        Assert.Equal("p2", p1.LastAttackerId);

        // Verify defend expires after DefendDuration and cannot re-trigger until DefendCooldown elapses
        for (int i = 0; i < 35; i++) sim.Step(); // > 0.70s total
        Assert.False(p2.IsDefending);
        Assert.True(p2.DefendCooldownTimer > 0f);

        p2.Input.DefendPressed = true;
        sim.Step();
        Assert.False(p2.IsDefending);
    }

    [Fact]
    public void SimultaneousDashVsDashTriggersClashBounce()
    {
        var p1 = new PlayerEntity("p1", "A", "#ff0000");
        var p2 = new PlayerEntity("p2", "B", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(), GameMode.Survive, p1, p2);

        p1.Position = new Vec2(-2f, 2f);
        p2.Position = new Vec2(2f, 2f);
        p1.IsGrounded = false;
        p2.IsGrounded = false;
        p1.AirDashesUsed = 0;
        p2.AirDashesUsed = 0;

        p1.Input.AimX = 1f;
        p1.Input.AimY = 0f;
        p1.Input.DashPressed = true;
        p2.Input.AimX = -1f;
        p2.Input.AimY = 0f;
        p2.Input.DashPressed = true;

        bool clashSeen = false;
        for (int i = 0; i < 20; i++)
        {
            sim.Step();
            if (sim.Events.Any(e => e.Type == GameEventType.Clash)) clashSeen = true;
        }

        Assert.True(clashSeen);
        Assert.Equal(PlayerLifeState.Alive, p1.LifeState);
        Assert.Equal(PlayerLifeState.Alive, p2.LifeState);
        Assert.False(p1.IsDashing);
        Assert.False(p2.IsDashing);
    }
}

using Pros.Server.Simulation;
using Pros.Server.Simulation.Modes;
using Xunit;

namespace Pros.Server.Tests;

public sealed class BuffAndItemTests
{
    [Fact]
    public void ItemRequiresHitCountAndGrantsStackingIndependentBuffs()
    {
        var p1 = new PlayerEntity("p1", "Collector", "#ff0000");
        var p2 = new PlayerEntity("p2", "Dummy", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(), GameMode.Occupation, p1, p2);

        // RangeUp requires 2 hits, DoubleDash requires 1 hit
        var rangeItem = sim.SpawnItem(BuffType.RangeUp, new Vec2(1f, 2f), Vec2.Zero, 0f);
        var doubleItem = sim.SpawnItem(BuffType.DoubleDash, new Vec2(10f, 2f), Vec2.Zero, 0f);

        // Hit 1 on RangeUp -> still alive with 1/2 hits
        p1.Position = new Vec2(-2f, 2f);
        p1.IsGrounded = false;
        p1.AirDashesUsed = 0;
        p1.Input.AimX = 1f;
        p1.Input.AimY = 0f;
        p1.Input.DashPressed = true;
        for (int i = 0; i < 20; i++) sim.Step();

        Assert.Equal(1, rangeItem.CurrentHits);
        Assert.Contains(rangeItem, sim.Items);
        Assert.False(p1.ActiveBuffs.ContainsKey(BuffType.RangeUp));

        // Hit 2 on RangeUp -> taken!
        p1.Position = new Vec2(-2f, 2f);
        p1.IsGrounded = false;
        p1.AirDashesUsed = 0;
        p1.Input.AimX = 1f;
        p1.Input.AimY = 0f;
        p1.Input.DashPressed = true;
        for (int i = 0; i < 20; i++) sim.Step();

        Assert.DoesNotContain(rangeItem, sim.Items);
        Assert.True(p1.ActiveBuffs.ContainsKey(BuffType.RangeUp));

        // Now pick up DoubleDash while RangeUp is still active (fixes PROS combined-flag switch bug!)
        p1.Position = new Vec2(7f, 2f);
        p1.IsGrounded = false;
        p1.AirDashesUsed = 0;
        p1.Input.AimX = 1f;
        p1.Input.AimY = 0f;
        p1.Input.DashPressed = true;
        for (int i = 0; i < 20; i++) sim.Step();

        Assert.DoesNotContain(doubleItem, sim.Items);
        Assert.True(p1.ActiveBuffs.ContainsKey(BuffType.RangeUp));
        Assert.True(p1.ActiveBuffs.ContainsKey(BuffType.DoubleDash));
        Assert.Equal(2, p1.MaxAirDashes);
    }

    [Fact]
    public void DoubleDashBuffAllowsTwoAirDashes_AndHeavyResistsOtcAndReverts()
    {
        var p1 = new PlayerEntity("p1", "Heavy", "#ff0000");
        var p2 = new PlayerEntity("p2", "Dasher", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(), GameMode.Occupation, p1, p2);

        p1.ApplyBuff(BuffType.DoubleDash, 5f);
        p1.Position = new Vec2(-5f, 4f);
        p1.IsGrounded = false;
        p1.AirDashesUsed = 0;

        // First air dash
        p1.Input.AimX = 1f;
        p1.Input.DashPressed = true;
        for (int i = 0; i < 18; i++) sim.Step();
        Assert.Equal(1, p1.AirDashesUsed);

        // Second air dash in midair succeeds!
        p1.Input.DashPressed = true;
        sim.Step();
        Assert.True(p1.IsDashing);
        Assert.Equal(2, p1.AirDashesUsed);

        // Apply Heavy buff -> resists full KnockedOut launch
        p1.ApplyBuff(BuffType.Heavy, 0.5f);
        p1.Position = new Vec2(0f, 2f);
        p1.IsDashing = false;
        p2.Position = new Vec2(-3f, 2f);
        p2.IsGrounded = false;
        p2.AirDashesUsed = 0;
        p2.Input.AimX = 1f;
        p2.Input.AimY = 0f;
        p2.Input.DashPressed = true;

        for (int i = 0; i < 18; i++) sim.Step();
        Assert.Equal(PlayerLifeState.Alive, p1.LifeState);

        // Wait for Heavy buff to expire (0.5s total -> 35 more ticks), then hit again -> normal KnockedOut!
        for (int i = 0; i < 35; i++) sim.Step();
        Assert.False(p1.ActiveBuffs.ContainsKey(BuffType.Heavy));

        p1.Position = new Vec2(0f, 2f);
        p2.Position = new Vec2(-3f, 2f);
        p2.IsGrounded = false;
        p2.AirDashesUsed = 0;
        p2.Input.AimX = 1f;
        p2.Input.AimY = 0f;
        p2.Input.DashPressed = true;

        for (int i = 0; i < 18; i++) sim.Step();
        Assert.Equal(PlayerLifeState.KnockedOut, p1.LifeState);
    }

    [Fact]
    public void DashingBuffKnocksOutOpponentsOnContact()
    {
        var p1 = new PlayerEntity("p1", "Aura", "#ff0000");
        var p2 = new PlayerEntity("p2", "Victim", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(), GameMode.Survive, p1, p2);

        p1.ApplyBuff(BuffType.Dashing, 5f);
        p1.Position = new Vec2(0f, 0f);
        p2.Position = new Vec2(1.2f, 0f);
        sim.Step();

        Assert.Equal(PlayerLifeState.KnockedOut, p2.LifeState);
        Assert.Equal("p1", p2.LastAttackerId);
    }
}

using Pros.Server.Simulation;
using Pros.Server.Simulation.Modes;
using Xunit;

namespace Pros.Server.Tests;

public sealed class GameModeTests
{
    [Fact]
    public void SurviveDoesNotEndBeforeInitialSpawnsComplete_AndEndsWhenOneRemains()
    {
        var p1 = new PlayerEntity("p1", "A", "#ff0000");
        var p2 = new PlayerEntity("p2", "B", "#00ff00");
        var sim = new MatchSimulation(TestMaps.FlatArena(), GameMode.Survive, [p1, p2], new Random(1))
        {
            AutoSpawnItems = false,
            AutoTriggerMapEvents = false,
        };

        // Premature death before HasCompletedInitialSpawn must not win prematurely
        p2.LifeState = PlayerLifeState.Dead;
        var premature = sim.Step();
        Assert.Null(premature);

        // Complete initial spawns properly
        p2.BeginSpawn(new Vec2(6f, -2f), 0.1f);
        for (int i = 0; i < 95; i++) sim.Step();
        Assert.True(p1.HasCompletedInitialSpawn && p2.HasCompletedInitialSpawn);

        // Move p2 out of bounds
        p2.Position = new Vec2(0f, -60f);
        var outcome = sim.Step();
        Assert.NotNull(outcome);
        Assert.False(outcome.Value.IsDraw);
        Assert.Equal("p1", outcome.Value.WinnerId);
    }

    [Fact]
    public void OccupationCapturesTo100_FreezesWhenContested_AndResetsOnOwnerChange()
    {
        var p1 = new PlayerEntity("p1", "A", "#ff0000");
        var p2 = new PlayerEntity("p2", "B", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(), GameMode.Occupation, p1, p2);
        var occ = Assert.IsType<OccupationModeRule>(sim.ModeRule);

        // Put p1 inside zone and p2 outside
        p1.Position = occ.ZonePosition;
        p2.Position = occ.ZonePosition + new Vec2(12f, 0f);
        for (int i = 0; i < 120; i++) // ~2s
        {
            p1.Position = occ.ZonePosition;
            p1.Velocity = Vec2.Zero;
            p2.Position = occ.ZonePosition + new Vec2(12f, 0f);
            p2.Velocity = Vec2.Zero;
            sim.Step();
        }
        Assert.Equal("p1", occ.OwnerId);
        Assert.True(occ.Progress > 0.2f);

        // Contest with p2 entering zone -> progress freezes!
        var frozenProgress = occ.Progress;
        p2.Position = occ.ZonePosition;
        p2.Velocity = Vec2.Zero;
        sim.Step();
        Assert.True(occ.Contested);
        Assert.Equal(frozenProgress, occ.Progress);

        // p1 leaves, p2 stays -> owner switches and resets before advancing!
        p1.Position = occ.ZonePosition + new Vec2(-12f, 0f);
        p1.Velocity = Vec2.Zero;
        p2.Position = occ.ZonePosition;
        p2.Velocity = Vec2.Zero;
        sim.Step();
        Assert.False(occ.Contested);
        Assert.Equal("p2", occ.OwnerId);
        Assert.True(occ.Progress < 0.05f);

        // Hold until win
        RoundOutcome? outcome = null;
        for (int i = 0; i < 600 && outcome is null; i++)
        {
            p1.Position = occ.ZonePosition + new Vec2(-12f, 0f);
            p1.Velocity = Vec2.Zero;
            p2.Position = occ.ZonePosition;
            p2.Velocity = Vec2.Zero;
            outcome = sim.Step();
        }
        Assert.NotNull(outcome);
        Assert.Equal("p2", outcome.Value.WinnerId);
    }

    [Fact]
    public void DeathMatchHandlesNullHazardAttackerSafely_AndResolvesTieViaSuddenDeath()
    {
        var p1 = new PlayerEntity("p1", "A", "#ff0000");
        var p2 = new PlayerEntity("p2", "B", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(), GameMode.DeathMatch, p1, p2);
        var dm = Assert.IsType<DeathMatchModeRule>(sim.ModeRule);

        // Hazard death (LastAttackerId == null) must NOT throw (fixes PROS ContainsKey(null) bug!)
        p1.LastAttackerId = null;
        p1.Position = new Vec2(0f, -60f);
        sim.Step();
        Assert.Equal(0, dm.Kills["p1"]);
        Assert.Equal(0, dm.Kills["p2"]);

        // Fast-forward timer to 0 with tied kills -> enters SuddenDeath
        for (int i = 0; i < 2800; i++)
        {
            p1.Position = new Vec2(-4f, -2f);
            p2.Position = new Vec2(4f, -2f);
            sim.Step();
        }
        Assert.True(dm.SuddenDeath);

        // Next kill wins immediately
        p2.LastAttackerId = "p1";
        p2.Position = new Vec2(0f, -60f);
        var outcome = sim.Step();
        Assert.NotNull(outcome);
        Assert.Equal("p1", outcome.Value.WinnerId);
    }
}

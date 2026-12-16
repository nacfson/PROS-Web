using Pros.Server.Maps;
using Pros.Server.Simulation;
using Pros.Server.Simulation.Modes;
using Xunit;

namespace Pros.Server.Tests;

public sealed class MapEventAndPlatformTests
{
    [Fact]
    public void MovingPlatformOscillatesWithinBoundsAndCarriesGroundedPlayer()
    {
        var moving = new PlatformDef(1, PlatformKind.MovingBox, 0f, 2f, 8f, 0.5f, 0f, 0f, "#ffffff", 1f, MoveAxisKind.X, 10f, 4f, 1, 0f);
        var p1 = new PlayerEntity("p1", "Rider", "#ff0000");
        var p2 = new PlayerEntity("p2", "Other", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(moving), GameMode.Survive, p1, p2);

        p1.Position = new Vec2(sim.Platforms[1].Position.X, 2f + 0.25f + SimConstants.PlayerRadius);
        p1.Velocity = Vec2.Zero;
        p1.IsGrounded = true;
        p1.GroundedPlatformId = 1;

        var startX = p1.Position.X;
        float minPlatX = float.MaxValue;
        float maxPlatX = float.MinValue;

        for (int i = 0; i < 600; i++)
        {
            sim.Step();
            var px = sim.Platforms[1].Position.X;
            minPlatX = MathF.Min(minPlatX, px);
            maxPlatX = MathF.Max(maxPlatX, px);
        }

        Assert.InRange(minPlatX, -5.05f, -4.8f);
        Assert.InRange(maxPlatX, 4.8f, 5.05f);
        Assert.NotEqual(startX, p1.Position.X);
        Assert.True(MathF.Abs(p1.Position.X - sim.Platforms[1].Position.X) < 0.2f);
    }

    [Fact]
    public void ObstacleRotatesInRadiansAndHitsMultipleOverlappingPlayers()
    {
        var obstacle = new PlatformDef(1, PlatformKind.Obstacle, 0f, 2f, 6f, 6f, 3f, 0f, "#ba0000", 1f, MoveAxisKind.None, 0f, 0f, 1, MathF.PI);
        var p1 = new PlayerEntity("p1", "A", "#ff0000");
        var p2 = new PlayerEntity("p2", "B", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(obstacle), GameMode.Occupation, p1, p2);

        p1.Position = new Vec2(-1.5f, 2f);
        p2.Position = new Vec2(1.5f, 2f);
        var rotBefore = sim.Platforms[1].RotationRad;
        sim.Step();
        var rotDelta = sim.Platforms[1].RotationRad - rotBefore;

        Assert.InRange(rotDelta, 0.04f, 0.07f);
        Assert.Equal(PlayerLifeState.KnockedOut, p1.LifeState);
        Assert.Equal(PlayerLifeState.KnockedOut, p2.LifeState);
    }

    [Fact]
    public void TrainWarnsThenSweepsAndHitsOnce()
    {
        var p1 = new PlayerEntity("p1", "A", "#ff0000");
        var p2 = new PlayerEntity("p2", "B", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(), GameMode.Occupation, p1, p2);

        // Floor top is at -4.5; player standing center is -3.65
        var standY = -4.5f + SimConstants.PlayerRadius;
        p1.Position = new Vec2(0f, standY);
        p1.Velocity = Vec2.Zero;
        sim.TriggerTrain(standY, 1);

        // During warning phase (3s = 180 ticks) player is unharmed
        for (int i = 0; i < 150; i++)
        {
            p1.Position = new Vec2(0f, standY);
            p1.Velocity = Vec2.Zero;
            sim.Step();
            Assert.Equal(PlayerLifeState.Alive, p1.LifeState);
        }

        // Advance through moving phase
        for (int i = 0; i < 140; i++)
        {
            sim.Step();
        }

        Assert.Equal(PlayerLifeState.KnockedOut, p1.LifeState);
        Assert.Equal(TrainPhase.None, sim.TrainEvent.Phase);
    }

    [Fact]
    public void WindPushesPlayerHorizontallyWhileRespectingSolidWalls()
    {
        var wall = new PlatformDef(1, PlatformKind.Wall, 3f, 0f, 1f, 10f, 0f, 0f, "#ffffff", 1f, MoveAxisKind.None, 0f, 0f, 1, 0f);
        var p1 = new PlayerEntity("p1", "A", "#ff0000");
        var p2 = new PlayerEntity("p2", "B", "#00ff00");
        var sim = TestMaps.CreateReadySim(TestMaps.FlatArena(wall), GameMode.Survive, p1, p2);

        p1.Position = new Vec2(-2f, -3.5f);
        sim.TriggerWind(1, 2.0f);

        for (int i = 0; i < 90; i++)
        {
            sim.Step();
        }

        Assert.True(p1.Position.X > -2f);
        Assert.True(p1.Position.X <= 3f - 0.5f - SimConstants.PlayerRadius + 0.05f);
    }
}

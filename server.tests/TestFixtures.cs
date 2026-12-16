using Pros.Server.Maps;
using Pros.Server.Simulation;

namespace Pros.Server.Tests;

internal static class TestMaps
{
    public static MapDefinition FlatArena(params PlatformDef[] extraPlatforms)
    {
        var plats = new List<PlatformDef>
        {
            new(0, PlatformKind.Normal, 0f, -5f, 30f, 1f, 0f, 0f, "#ffffff", 1f, MoveAxisKind.None, 0f, 0f, 1, 0f)
        };
        plats.AddRange(extraPlatforms);

        return new MapDefinition(
            1,
            "TestArena",
            new MapBounds(-26f, 26f, -15f, 15f),
            44f,
            [new Vec2Dto(-6f, -2f), new Vec2Dto(6f, -2f), new Vec2Dto(-2f, -2f), new Vec2Dto(2f, -2f)],
            plats);
    }

    public static MatchSimulation CreateReadySim(MapDefinition map, Pros.Server.Simulation.Modes.GameMode mode, params PlayerEntity[] players)
    {
        var sim = new MatchSimulation(map, mode, players, new Random(42))
        {
            AutoSpawnItems = false,
            AutoTriggerMapEvents = false,
        };
        // Advance past initial spawn timer (1.4s -> 90 ticks)
        for (int i = 0; i < 95; i++)
        {
            sim.Step();
        }
        return sim;
    }
}

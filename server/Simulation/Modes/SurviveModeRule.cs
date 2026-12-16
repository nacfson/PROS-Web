using Pros.Server.Maps;

namespace Pros.Server.Simulation.Modes;

public sealed class SurviveModeRule : IGameModeRule
{
    public GameMode Mode => GameMode.Survive;
    public bool ShouldReviveOnDeath => false;

    public void Initialize(MapDefinition map, IReadOnlyList<PlayerEntity> players, Random rng)
    {
    }

    public void OnPlayerDied(PlayerEntity victim, IReadOnlyList<PlayerEntity> players)
    {
    }

    public void OnPlayerRemoved(string playerId)
    {
    }

    public RoundOutcome? Step(float dt, MapDefinition map, IReadOnlyList<PlayerEntity> players, Random rng)
    {
        if (players.Count == 0)
        {
            return RoundOutcome.Draw();
        }

        // Fixed PROS bug (IsAllOfPlayerLoad): wait until every participant has completed initial spawn
        if (!players.All(p => p.HasCompletedInitialSpawn))
        {
            return null;
        }

        var remaining = players.Where(p => p.LifeState != PlayerLifeState.Dead).ToList();
        if (remaining.Count == 1)
        {
            return RoundOutcome.Win(remaining[0].Id);
        }
        if (remaining.Count == 0)
        {
            return RoundOutcome.Draw();
        }

        return null;
    }
}

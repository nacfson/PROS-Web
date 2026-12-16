using Pros.Server.Maps;

namespace Pros.Server.Simulation.Modes;

public sealed class DeathMatchModeRule : IGameModeRule
{
    public GameMode Mode => GameMode.DeathMatch;
    public bool ShouldReviveOnDeath => true;

    private readonly Dictionary<string, int> _kills = new();
    public IReadOnlyDictionary<string, int> Kills => _kills;
    public float TimeRemaining { get; private set; }
    public bool SuddenDeath { get; private set; }

    public void Initialize(MapDefinition map, IReadOnlyList<PlayerEntity> players, Random rng)
    {
        _kills.Clear();
        foreach (var p in players)
        {
            _kills[p.Id] = 0;
        }
        TimeRemaining = SimConstants.DeathMatchRoundDuration;
        SuddenDeath = false;
    }

    public void OnPlayerDied(PlayerEntity victim, IReadOnlyList<PlayerEntity> players)
    {
        // Fixed PROS bug: guard null attacker (e.g. obstacle or train hazard kills)
        if (victim.LastAttackerId is not null
            && victim.LastAttackerId != victim.Id
            && _kills.ContainsKey(victim.LastAttackerId))
        {
            _kills[victim.LastAttackerId]++;
        }
    }

    public void OnPlayerRemoved(string playerId)
    {
        _kills.Remove(playerId);
    }

    public RoundOutcome? Step(float dt, MapDefinition map, IReadOnlyList<PlayerEntity> players, Random rng)
    {
        if (players.Count == 0)
        {
            return RoundOutcome.Draw();
        }

        if (!SuddenDeath)
        {
            TimeRemaining -= dt;
            if (TimeRemaining > 0f)
            {
                return null;
            }
            TimeRemaining = 0f;
        }

        var leader = FindUniqueLeader();
        if (leader is not null)
        {
            return RoundOutcome.Win(leader);
        }

        SuddenDeath = true;
        return null;
    }

    private string? FindUniqueLeader()
    {
        if (_kills.Count == 0) return null;

        var maxKills = _kills.Values.Max();
        var leaders = _kills.Where(kv => kv.Value == maxKills).Select(kv => kv.Key).ToList();
        return leaders.Count == 1 ? leaders[0] : null;
    }
}

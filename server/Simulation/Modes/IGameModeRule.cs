using System.Text.Json.Serialization;
using Pros.Server.Maps;

namespace Pros.Server.Simulation.Modes;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GameMode
{
    [JsonStringEnumMemberName("survive")]
    Survive = 0,
    [JsonStringEnumMemberName("occupation")]
    Occupation = 1,
    [JsonStringEnumMemberName("deathmatch")]
    DeathMatch = 2,
}

public readonly record struct RoundOutcome(string? WinnerId, bool IsDraw)
{
    public static RoundOutcome Win(string winnerId) => new(winnerId, false);
    public static RoundOutcome Draw() => new(null, true);
}

public interface IGameModeRule
{
    GameMode Mode { get; }
    bool ShouldReviveOnDeath { get; }
    void Initialize(MapDefinition map, IReadOnlyList<PlayerEntity> players, Random rng);
    void OnPlayerDied(PlayerEntity victim, IReadOnlyList<PlayerEntity> players);
    void OnPlayerRemoved(string playerId);
    RoundOutcome? Step(float dt, MapDefinition map, IReadOnlyList<PlayerEntity> players, Random rng);
}

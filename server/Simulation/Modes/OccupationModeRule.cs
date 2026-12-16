using Pros.Server.Maps;

namespace Pros.Server.Simulation.Modes;

public sealed class OccupationModeRule : IGameModeRule
{
    public GameMode Mode => GameMode.Occupation;
    public bool ShouldReviveOnDeath => true;

    public Vec2 ZonePosition { get; private set; }
    public float ZoneRadius => SimConstants.OccupationRadius;
    public string? OwnerId { get; private set; }
    public float Progress { get; private set; }
    public bool Contested { get; private set; }
    public float RelocateTimer { get; private set; }

    public void Initialize(MapDefinition map, IReadOnlyList<PlayerEntity> players, Random rng)
    {
        OwnerId = null;
        Progress = 0f;
        Contested = false;
        PickNextZone(map, rng);
    }

    public void OnPlayerDied(PlayerEntity victim, IReadOnlyList<PlayerEntity> players)
    {
        if (OwnerId == victim.Id)
        {
            OwnerId = null;
            Progress = 0f;
        }
    }

    public void OnPlayerRemoved(string playerId)
    {
        if (OwnerId == playerId)
        {
            OwnerId = null;
            Progress = 0f;
        }
    }

    public RoundOutcome? Step(float dt, MapDefinition map, IReadOnlyList<PlayerEntity> players, Random rng)
    {
        RelocateTimer -= dt;
        if (RelocateTimer <= 0f)
        {
            PickNextZone(map, rng);
            OwnerId = null;
            Progress = 0f;
            Contested = false;
        }

        var inside = new List<PlayerEntity>();
        var rSq = ZoneRadius * ZoneRadius;
        foreach (var p in players)
        {
            if (p.LifeState != PlayerLifeState.Alive) continue;
            if (Vec2.DistanceSquared(p.Position, ZonePosition) <= rSq)
            {
                inside.Add(p);
            }
        }

        if (inside.Count == 0)
        {
            OwnerId = null;
            Progress = 0f;
            Contested = false;
            return null;
        }

        if (inside.Count >= 2)
        {
            Contested = true;
            return null;
        }

        Contested = false;
        var occupier = inside[0];

        // Fixed PROS bug: reset progress before advancing when a different player takes over
        if (OwnerId != occupier.Id)
        {
            OwnerId = occupier.Id;
            Progress = 0f;
        }

        Progress += dt / SimConstants.OccupationTargetSeconds;
        if (Progress >= 1f)
        {
            Progress = 1f;
            return RoundOutcome.Win(occupier.Id);
        }

        return null;
    }

    private void PickNextZone(MapDefinition map, Random rng)
    {
        var spawns = map.SpawnPoints;
        var chosen = spawns[rng.Next(spawns.Count)];
        if (spawns.Count > 1 && MathF.Abs(chosen.X - ZonePosition.X) < 0.5f && MathF.Abs(chosen.Y - ZonePosition.Y) < 0.5f)
        {
            chosen = spawns[(spawns.ToList().IndexOf(chosen) + 1) % spawns.Count];
        }
        ZonePosition = new Vec2(chosen.X, chosen.Y);
        RelocateTimer = SimConstants.OccupationMinRelocate
            + (float)rng.NextDouble() * (SimConstants.OccupationMaxRelocate - SimConstants.OccupationMinRelocate);
    }
}

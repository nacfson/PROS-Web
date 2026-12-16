using System.Text.Json;

namespace Pros.Server.Maps;

public sealed class MapRepository
{
    private readonly IReadOnlyList<MapDefinition> _maps;
    private readonly Dictionary<int, MapDefinition> _byId;

    public IReadOnlyList<MapDefinition> AllMaps => _maps;

    public MapRepository(IReadOnlyList<MapDefinition> maps)
    {
        if (maps.Count == 0)
        {
            throw new InvalidOperationException("Map catalog cannot be empty.");
        }

        foreach (var map in maps)
        {
            if (map.Platforms.Count == 0)
            {
                throw new InvalidOperationException($"Map {map.Name} must contain at least one platform.");
            }
            if (map.SpawnPoints.Count == 0)
            {
                throw new InvalidOperationException($"Map {map.Name} must contain at least one spawn point.");
            }
        }

        _maps = maps;
        _byId = maps.ToDictionary(m => m.Id);
    }

    public static MapRepository LoadFromDefaultLocations()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "data", "maps", "maps.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "data", "maps", "maps.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "..", "data", "maps", "maps.json"),
        };

        var path = candidates.FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("Could not locate data/maps/maps.json.");

        var json = File.ReadAllText(path);
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        };
        var catalog = JsonSerializer.Deserialize<MapCatalog>(json, options)
            ?? throw new InvalidOperationException("Failed to deserialize maps.json.");

        return new MapRepository(catalog.Maps);
    }

    public MapDefinition GetMap(int id)
    {
        if (_byId.TryGetValue(id, out var map))
        {
            return map;
        }
        throw new KeyNotFoundException($"Map id {id} not found.");
    }

    public MapDefinition GetRandomMap(Random rng, int? excludeMapId = null)
    {
        if (_maps.Count == 1)
        {
            return _maps[0];
        }

        var candidates = excludeMapId.HasValue
            ? _maps.Where(m => m.Id != excludeMapId.Value).ToList()
            : _maps.ToList();

        if (candidates.Count == 0)
        {
            candidates = _maps.ToList();
        }

        return candidates[rng.Next(candidates.Count)];
    }
}

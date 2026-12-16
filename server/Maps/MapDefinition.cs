using System.Text.Json.Serialization;

namespace Pros.Server.Maps;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PlatformKind
{
    [JsonStringEnumMemberName("normal")]
    Normal,
    [JsonStringEnumMemberName("circle")]
    Circle,
    [JsonStringEnumMemberName("moving_box")]
    MovingBox,
    [JsonStringEnumMemberName("moving_circle")]
    MovingCircle,
    [JsonStringEnumMemberName("obstacle")]
    Obstacle,
    [JsonStringEnumMemberName("wall")]
    Wall,
    [JsonStringEnumMemberName("passable_wall")]
    PassableWall,
    [JsonStringEnumMemberName("bridge")]
    Bridge,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MoveAxisKind
{
    [JsonStringEnumMemberName("none")]
    None,
    [JsonStringEnumMemberName("x")]
    X,
    [JsonStringEnumMemberName("y")]
    Y,
}

public sealed record Vec2Dto(float X, float Y);

public sealed record MapBounds(float MinX, float MaxX, float MinY, float MaxY);

public sealed record PlatformDef(
    int Id,
    PlatformKind Kind,
    float X,
    float Y,
    float Width,
    float Height,
    float Radius,
    float Rotation,
    string Color,
    float Alpha,
    MoveAxisKind MoveAxis,
    float MoveDistance,
    float MoveSpeed,
    int MoveSign,
    float RotateSpeed
)
{
    public bool IsSolidForMovement =>
        Kind is PlatformKind.Normal
            or PlatformKind.Circle
            or PlatformKind.MovingBox
            or PlatformKind.MovingCircle
            or PlatformKind.Wall
            or PlatformKind.PassableWall
            or PlatformKind.Bridge;

    public bool BlocksDash =>
        Kind is PlatformKind.Normal
            or PlatformKind.Circle
            or PlatformKind.MovingBox
            or PlatformKind.MovingCircle
            or PlatformKind.Wall
            or PlatformKind.Bridge;
}

public sealed record MapDefinition(
    int Id,
    string Name,
    MapBounds Bounds,
    float DeathDistance,
    IReadOnlyList<Vec2Dto> SpawnPoints,
    IReadOnlyList<PlatformDef> Platforms
);

public sealed record MapCatalog(IReadOnlyList<MapDefinition> Maps);

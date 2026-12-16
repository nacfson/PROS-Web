using System.Text.Json;
using System.Text.Json.Serialization;
using Pros.Server.Maps;
using Pros.Server.Simulation;
using Pros.Server.Simulation.Modes;

namespace Pros.Server.Protocol;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RoomPhase
{
    [JsonStringEnumMemberName("waiting")]
    Waiting,
    [JsonStringEnumMemberName("playing")]
    Playing,
    [JsonStringEnumMemberName("round_winner")]
    RoundWinner,
    [JsonStringEnumMemberName("match_winner")]
    MatchWinner,
}

public sealed record RoomSummaryDto(
    string RoomId,
    string Name,
    GameMode Mode,
    int PlayerCount,
    int MaxPlayers,
    RoomPhase Phase
);

public sealed record RoomMemberDto(
    string Id,
    string NickName,
    string Color,
    bool Ready,
    bool IsHost,
    bool IsBot,
    int Score
);

public sealed record RoomDetailDto(
    string RoomId,
    string Name,
    GameMode Mode,
    RoomPhase Phase,
    string HostId,
    int MaxPlayers,
    IReadOnlyList<RoomMemberDto> Players
);

public sealed record BuffDto(BuffType Type, float Remaining);

public sealed record SnapshotPlayerDto(
    string Id,
    float X,
    float Y,
    float Vx,
    float Vy,
    int Facing,
    float AimX,
    float AimY,
    PlayerLifeState LifeState,
    bool IsGrounded,
    bool IsWallSliding,
    bool IsDashing,
    bool IsDefending,
    float DefendCooldown,
    int AirDashesLeft,
    int Score,
    int Kills,
    IReadOnlyList<BuffDto> Buffs
);

public sealed record SnapshotPlatformDto(int Id, float X, float Y, float Rotation);

public sealed record SnapshotItemDto(
    string Id,
    BuffType BuffType,
    float X,
    float Y,
    int Hits,
    int RequiredHits
);

public sealed record SnapshotWindDto(bool Active, int Direction, float Remaining);

public sealed record SnapshotTrainDto(TrainPhase Phase, float X, float Y, int Direction, float Timer);

public sealed record SnapshotOccupationDto(
    float X,
    float Y,
    float Radius,
    string? OwnerId,
    float Progress,
    bool Contested
);

public sealed record SnapshotDeathMatchDto(float TimeRemaining, bool SuddenDeath);

public sealed record SnapshotDto(
    int Tick,
    long ServerTimeMs,
    IReadOnlyList<SnapshotPlayerDto> Players,
    IReadOnlyList<SnapshotPlatformDto> Platforms,
    IReadOnlyList<SnapshotItemDto> Items,
    SnapshotWindDto Wind,
    SnapshotTrainDto Train,
    SnapshotOccupationDto? Occupation,
    SnapshotDeathMatchDto? DeathMatch,
    IReadOnlyList<GameEvent> Events
);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(WelcomeMsg), "welcome")]
[JsonDerivedType(typeof(ProfileAckMsg), "profile_ack")]
[JsonDerivedType(typeof(RoomListMsg), "room_list")]
[JsonDerivedType(typeof(RoomStateMsg), "room_state")]
[JsonDerivedType(typeof(LeftRoomMsg), "left_room")]
[JsonDerivedType(typeof(RoundStartMsg), "round_start")]
[JsonDerivedType(typeof(SnapshotMsg), "snapshot")]
[JsonDerivedType(typeof(RoundWinnerMsg), "round_winner")]
[JsonDerivedType(typeof(MatchWinnerMsg), "match_winner")]
[JsonDerivedType(typeof(PongMsg), "pong")]
[JsonDerivedType(typeof(ErrorMsg), "error")]
public abstract record ServerMessage;

public sealed record WelcomeMsg(string PlayerId, string NickName, string Color, long ServerTimeMs) : ServerMessage;
public sealed record ProfileAckMsg(string PlayerId, string NickName, string Color) : ServerMessage;
public sealed record RoomListMsg(IReadOnlyList<RoomSummaryDto> Rooms) : ServerMessage;
public sealed record RoomStateMsg(RoomDetailDto Room) : ServerMessage;
public sealed record LeftRoomMsg(string Reason) : ServerMessage;
public sealed record RoundStartMsg(int Round, GameMode Mode, MapDefinition Map, IReadOnlyList<RoomMemberDto> Players) : ServerMessage;
public sealed record SnapshotMsg(SnapshotDto Data) : ServerMessage;
public sealed record RoundWinnerMsg(string? WinnerId, string? WinnerName, string? WinnerColor, bool IsDraw, int Round, IReadOnlyList<RoomMemberDto> Standings) : ServerMessage;
public sealed record MatchWinnerMsg(string? WinnerId, string? WinnerName, string? WinnerColor, IReadOnlyList<RoomMemberDto> Standings) : ServerMessage;
public sealed record PongMsg(long ClientTimeMs, long ServerTimeMs) : ServerMessage;
public sealed record ErrorMsg(string Code, string Message) : ServerMessage;

public static class ClientMessageParser
{
    public static ClientCommand? Parse(string json, out string? error)
    {
        error = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var typeEl) || typeEl.ValueKind != JsonValueKind.String)
            {
                error = "Missing string 'type' field.";
                return null;
            }

            var type = typeEl.GetString();
            return type switch
            {
                "set_profile" => new SetProfileCmd(
                    GetString(root, "nickName") ?? "",
                    GetString(root, "color") ?? ""),
                "list_rooms" => new ListRoomsCmd(),
                "create_room" => new CreateRoomCmd(
                    ParseGameMode(root, "mode"),
                    GetString(root, "name")),
                "join_room" => new JoinRoomCmd(GetString(root, "roomId") ?? ""),
                "leave_room" => new LeaveRoomCmd(),
                "toggle_ready" => new ToggleReadyCmd(GetBoolNullable(root, "ready")),
                "add_bot" => new AddBotCmd(),
                "remove_bot" => new RemoveBotCmd(GetString(root, "botId")),
                "play_again" => new PlayAgainCmd(),
                "input" => new InputCmd(
                    GetInt(root, "seq", 0),
                    GetFloat(root, "moveX", 0f),
                    GetBool(root, "jump", false),
                    GetBool(root, "dash", false),
                    GetBool(root, "defend", false),
                    GetFloat(root, "aimX", 1f),
                    GetFloat(root, "aimY", 0f)),
                "ping" => new PingCmd(GetLong(root, "clientTimeMs", 0)),
                _ => SetError($"Unknown message type '{type}'.", out error),
            };
        }
        catch (JsonException ex)
        {
            error = $"Invalid JSON: {ex.Message}";
            return null;
        }
    }

    private static ClientCommand? SetError(string msg, out string error)
    {
        error = msg;
        return null;
    }

    private static string? GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static bool GetBool(JsonElement root, string name, bool def) =>
        root.TryGetProperty(name, out var el) && (el.ValueKind is JsonValueKind.True or JsonValueKind.False) ? el.GetBoolean() : def;

    private static bool? GetBoolNullable(JsonElement root, string name) =>
        root.TryGetProperty(name, out var el) && (el.ValueKind is JsonValueKind.True or JsonValueKind.False) ? el.GetBoolean() : null;

    private static int GetInt(JsonElement root, string name, int def) =>
        root.TryGetProperty(name, out var el) && el.TryGetInt32(out var v) ? v : def;

    private static long GetLong(JsonElement root, string name, long def) =>
        root.TryGetProperty(name, out var el) && el.TryGetInt64(out var v) ? v : def;

    private static float GetFloat(JsonElement root, string name, float def) =>
        root.TryGetProperty(name, out var el) && el.TryGetSingle(out var v) && float.IsFinite(v) ? v : def;

    private static GameMode ParseGameMode(JsonElement root, string name)
    {
        if (root.TryGetProperty(name, out var el))
        {
            if (el.ValueKind == JsonValueKind.String)
            {
                return el.GetString()?.ToLowerInvariant() switch
                {
                    "occupation" => GameMode.Occupation,
                    "deathmatch" => GameMode.DeathMatch,
                    _ => GameMode.Survive,
                };
            }
            if (el.TryGetInt32(out var idx) && Enum.IsDefined(typeof(GameMode), idx))
            {
                return (GameMode)idx;
            }
        }
        return GameMode.Survive;
    }
}

public abstract record ClientCommand;
public sealed record SetProfileCmd(string NickName, string Color) : ClientCommand;
public sealed record ListRoomsCmd() : ClientCommand;
public sealed record CreateRoomCmd(GameMode Mode, string? Name) : ClientCommand;
public sealed record JoinRoomCmd(string RoomId) : ClientCommand;
public sealed record LeaveRoomCmd() : ClientCommand;
public sealed record ToggleReadyCmd(bool? Ready) : ClientCommand;
public sealed record AddBotCmd() : ClientCommand;
public sealed record RemoveBotCmd(string? BotId) : ClientCommand;
public sealed record PlayAgainCmd() : ClientCommand;
public sealed record InputCmd(int Seq, float MoveX, bool Jump, bool Dash, bool Defend, float AimX, float AimY) : ClientCommand;
public sealed record PingCmd(long ClientTimeMs) : ClientCommand;

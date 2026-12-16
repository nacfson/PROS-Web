using System.Collections.Concurrent;
using System.Text.Json;
using Pros.Server.Maps;
using Pros.Server.Protocol;
using Pros.Server.Simulation.Modes;

namespace Pros.Server.Rooms;

public sealed class RoomManager
{
    private const string RoomCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly MapRepository _maps;
    private readonly ConcurrentDictionary<string, ClientSession> _sessions = new();
    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new();
    private readonly Random _rng = new();
    private readonly object _codeLock = new();

    public RoomManager(MapRepository maps)
    {
        _maps = maps;
    }

    public int ActiveRoomCount => _rooms.Count;
    public int ConnectedPlayerCount => _sessions.Count;

    public void RegisterSession(ClientSession session)
    {
        _sessions[session.PlayerId] = session;
        session.Send(new WelcomeMsg(
            session.PlayerId,
            session.NickName,
            session.Color,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        session.Send(new RoomListMsg(GetRoomSummaries()));
    }

    public async Task UnregisterSessionAsync(ClientSession session)
    {
        _sessions.TryRemove(session.PlayerId, out _);

        var roomId = session.CurrentRoomId;
        if (roomId is not null && _rooms.TryGetValue(roomId, out var room))
        {
            await room.LeaveAsync(session, "disconnected");
        }

        session.CompleteOutbound();
    }

    public async Task HandleCommandAsync(ClientSession session, ClientCommand cmd)
    {
        switch (cmd)
        {
            case SetProfileCmd p:
            {
                var (ok, err) = session.UpdateProfile(p.NickName, p.Color);
                if (!ok)
                {
                    session.Send(new ErrorMsg("invalid_profile", err!));
                    return;
                }
                session.Send(new ProfileAckMsg(session.PlayerId, session.NickName, session.Color));
                if (session.CurrentRoomId is not null && _rooms.TryGetValue(session.CurrentRoomId, out var room))
                {
                    room.EnqueueUpdateProfile(session);
                }
                break;
            }

            case ListRoomsCmd:
            {
                session.Send(new RoomListMsg(GetRoomSummaries()));
                break;
            }

            case CreateRoomCmd c:
            {
                if (session.CurrentRoomId is not null)
                {
                    session.Send(new ErrorMsg("already_in_room", "Leave your current room before creating a new one."));
                    return;
                }

                var roomId = GenerateUniqueRoomCode();
                var roomName = string.IsNullOrWhiteSpace(c.Name)
                    ? $"{session.NickName}'S ROOM"
                    : c.Name.Trim()[..Math.Min(24, c.Name.Trim().Length)];

                var room = new GameRoom(
                    roomId,
                    roomName,
                    c.Mode,
                    session,
                    _maps,
                    onRoomChanged: _ => BroadcastRoomListToLobby(),
                    onRoomEmpty: emptyRoom => _ = RemoveRoomAsync(emptyRoom));

                _rooms[roomId] = room;
                BroadcastRoomListToLobby();
                break;
            }

            case JoinRoomCmd j:
            {
                if (session.CurrentRoomId is not null)
                {
                    session.Send(new ErrorMsg("already_in_room", "Leave your current room first."));
                    return;
                }

                var normalizedId = j.RoomId.Trim().ToUpperInvariant();
                if (!_rooms.TryGetValue(normalizedId, out var room))
                {
                    session.Send(new ErrorMsg("room_not_found", $"Room '{normalizedId}' does not exist."));
                    return;
                }

                await room.TryJoinAsync(session);
                break;
            }

            case LeaveRoomCmd:
            {
                var roomId = session.CurrentRoomId;
                if (roomId is not null && _rooms.TryGetValue(roomId, out var room))
                {
                    await room.LeaveAsync(session, "left");
                    session.Send(new RoomListMsg(GetRoomSummaries()));
                }
                break;
            }

            case ToggleReadyCmd r:
            {
                if (GetSessionRoom(session) is { } room)
                {
                    room.EnqueueToggleReady(session.PlayerId, r.Ready);
                }
                break;
            }

            case AddBotCmd:
            {
                if (GetSessionRoom(session) is { } room)
                {
                    room.EnqueueAddBot(session.PlayerId);
                }
                break;
            }

            case RemoveBotCmd rb:
            {
                if (GetSessionRoom(session) is { } room)
                {
                    room.EnqueueRemoveBot(session.PlayerId, rb.BotId);
                }
                break;
            }

            case PlayAgainCmd:
            {
                if (GetSessionRoom(session) is { } room)
                {
                    room.EnqueuePlayAgain(session.PlayerId);
                }
                break;
            }

            case InputCmd inp:
            {
                if (GetSessionRoom(session) is { } room)
                {
                    room.EnqueueInput(session.PlayerId, inp);
                }
                break;
            }

            case PingCmd ping:
            {
                session.Send(new PongMsg(ping.ClientTimeMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
                break;
            }
        }
    }

    public IReadOnlyList<RoomSummaryDto> GetRoomSummaries()
    {
        return _rooms.Values
            .Select(r => r.GetSummarySnapshot())
            .OrderBy(r => r.Phase != RoomPhase.Waiting)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private GameRoom? GetSessionRoom(ClientSession session)
    {
        var roomId = session.CurrentRoomId;
        if (roomId is null) return null;
        return _rooms.TryGetValue(roomId, out var room) ? room : null;
    }

    private void BroadcastRoomListToLobby()
    {
        var msg = new RoomListMsg(GetRoomSummaries());
        var json = JsonSerializer.Serialize<ServerMessage>(msg, ProtocolJson.Options);
        foreach (var session in _sessions.Values)
        {
            if (session.CurrentRoomId is null)
            {
                session.SendSerialized(json);
            }
        }
    }

    private async Task RemoveRoomAsync(GameRoom room)
    {
        if (_rooms.TryRemove(room.RoomId, out _))
        {
            BroadcastRoomListToLobby();
            await room.DisposeAsync();
        }
    }

    private string GenerateUniqueRoomCode()
    {
        lock (_codeLock)
        {
            Span<char> chars = stackalloc char[6];
            for (int attempt = 0; attempt < 100; attempt++)
            {
                for (int i = 0; i < chars.Length; i++)
                {
                    chars[i] = RoomCodeAlphabet[_rng.Next(RoomCodeAlphabet.Length)];
                }
                var code = new string(chars);
                if (!_rooms.ContainsKey(code))
                {
                    return code;
                }
            }
            return Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        }
    }
}

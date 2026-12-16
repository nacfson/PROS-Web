using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Pros.Server.Protocol;

namespace Pros.Server.Rooms;

public sealed partial class ClientSession
{
    private static readonly string[] Palette =
    [
        "#ff595e", "#ffca3a", "#8ac926", "#1982c4",
        "#6a4c93", "#ff924c", "#00bbf9", "#f15bb5",
    ];

    private readonly WebSocket _socket;
    private readonly Channel<string> _outbound;
    private readonly object _stateLock = new();

    public string PlayerId { get; }
    public string NickName { get; private set; }
    public string Color { get; private set; }
    public string? CurrentRoomId { get; private set; }

    public ClientSession(string playerId, WebSocket socket, Random rng)
    {
        PlayerId = playerId;
        _socket = socket;
        NickName = $"Player{rng.Next(100, 999)}";
        Color = Palette[rng.Next(Palette.Length)];

        _outbound = Channel.CreateBounded<string>(new BoundedChannelOptions(128)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });
    }

    public (bool ok, string? error) UpdateProfile(string nickName, string color)
    {
        var trimmed = nickName.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return (false, "Nickname cannot be empty.");
        }
        if (trimmed.Length > 12)
        {
            trimmed = trimmed[..12];
        }

        var normalizedColor = Color;
        if (!string.IsNullOrWhiteSpace(color))
        {
            var c = color.Trim();
            if (HexColorRegex().IsMatch(c))
            {
                normalizedColor = c.ToLowerInvariant();
            }
        }

        lock (_stateLock)
        {
            NickName = trimmed;
            Color = normalizedColor;
        }
        return (true, null);
    }

    public void SetRoom(string? roomId)
    {
        lock (_stateLock)
        {
            CurrentRoomId = roomId;
        }
    }

    public void Send(ServerMessage message)
    {
        var json = JsonSerializer.Serialize<ServerMessage>(message, ProtocolJson.Options);
        _outbound.Writer.TryWrite(json);
    }

    public void SendSerialized(string json)
    {
        _outbound.Writer.TryWrite(json);
    }

    public void CompleteOutbound()
    {
        _outbound.Writer.TryComplete();
    }

    public async Task RunWriteLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var json in _outbound.Reader.ReadAllAsync(ct))
            {
                if (_socket.State != WebSocketState.Open)
                {
                    break;
                }
                var bytes = Encoding.UTF8.GetBytes(json);
                await _socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException or ObjectDisposedException)
        {
        }
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColorRegex();
}

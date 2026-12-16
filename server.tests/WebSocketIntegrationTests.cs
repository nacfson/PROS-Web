using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Pros.Server.Tests;

public sealed class WebSocketIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public WebSocketIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task HealthAndMapsEndpointsReturnAll15ExtractedMaps()
    {
        using var client = _factory.CreateClient();
        var health = await client.GetStringAsync("/api/health");
        using var hDoc = JsonDocument.Parse(health);
        Assert.Equal("ok", hDoc.RootElement.GetProperty("status").GetString());
        Assert.Equal(15, hDoc.RootElement.GetProperty("mapCount").GetInt32());

        var mapsJson = await client.GetStringAsync("/api/maps");
        using var mDoc = JsonDocument.Parse(mapsJson);
        Assert.Equal(15, mDoc.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task TwoClientsCreateJoinReadyPlayAndTransferHostOnDisconnect()
    {
        var wsClient = _factory.Server.CreateWebSocketClient();
        using var ws1 = await wsClient.ConnectAsync(new Uri("ws://localhost/ws"), CancellationToken.None);
        using var ws2 = await wsClient.ConnectAsync(new Uri("ws://localhost/ws"), CancellationToken.None);

        var welcome1 = await ReceiveTypeAsync(ws1, "welcome");
        var p1Id = welcome1.GetProperty("playerId").GetString()!;
        var welcome2 = await ReceiveTypeAsync(ws2, "welcome");
        var p2Id = welcome2.GetProperty("playerId").GetString()!;

        await SendAsync(ws1, new { type = "set_profile", nickName = "Alpha", color = "#ff595e" });
        await SendAsync(ws2, new { type = "set_profile", nickName = "Beta", color = "#1982c4" });
        await ReceiveTypeAsync(ws1, "profile_ack");
        await ReceiveTypeAsync(ws2, "profile_ack");

        // Client 1 creates a room -> Client 2 in lobby must receive automatic room_list push
        await SendAsync(ws1, new { type = "create_room", mode = "survive", name = "TEST_ROOM" });
        var roomState1 = await ReceiveTypeAsync(ws1, "room_state");
        var roomId = roomState1.GetProperty("room").GetProperty("roomId").GetString()!;

        var roomList2 = await ReceiveUntilAsync(ws2, msg =>
            msg.GetProperty("type").GetString() == "room_list"
            && msg.GetProperty("rooms").EnumerateArray().Any(r => r.GetProperty("roomId").GetString() == roomId));
        Assert.Equal("room_list", roomList2.GetProperty("type").GetString());

        // Client 2 joins
        await SendAsync(ws2, new { type = "join_room", roomId });
        var joined2 = await ReceiveTypeAsync(ws2, "room_state");
        Assert.Equal(2, joined2.GetProperty("room").GetProperty("players").GetArrayLength());

        // Both toggle ready -> round_start + live snapshots arrive
        await SendAsync(ws1, new { type = "toggle_ready", ready = true });
        await SendAsync(ws2, new { type = "toggle_ready", ready = true });

        var roundStart = await ReceiveTypeAsync(ws1, "round_start");
        Assert.Equal(1, roundStart.GetProperty("round").GetInt32());
        Assert.Equal("survive", roundStart.GetProperty("mode").GetString());

        // Send movement input and verify live snapshot advances
        await SendAsync(ws1, new { type = "input", seq = 1, moveX = 1.0, jump = false, dash = false, defend = false, aimX = 1.0, aimY = 0.0 });
        var snap = await ReceiveUntilAsync(ws1, msg =>
            msg.GetProperty("type").GetString() == "snapshot"
            && msg.GetProperty("data").GetProperty("tick").GetInt32() >= 2);
        Assert.True(snap.GetProperty("data").GetProperty("tick").GetInt32() >= 2);

        // Host (ws1) disconnects -> ws2 becomes host and returns cleanly to waiting room (since <2 players left)
        await ws1.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
        var transferred = await ReceiveUntilAsync(ws2, msg =>
            msg.GetProperty("type").GetString() == "room_state"
            && msg.GetProperty("room").GetProperty("hostId").GetString() == p2Id);
        Assert.Equal(p2Id, transferred.GetProperty("room").GetProperty("hostId").GetString());
        Assert.Equal("waiting", transferred.GetProperty("room").GetProperty("phase").GetString());
    }

    private static async Task SendAsync(WebSocket ws, object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        var bytes = Encoding.UTF8.GetBytes(json);
        await ws.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
    }

    private static async Task<JsonElement> ReceiveTypeAsync(WebSocket ws, string expectedType)
    {
        return await ReceiveUntilAsync(ws, el => el.GetProperty("type").GetString() == expectedType);
    }

    private static async Task<JsonElement> ReceiveUntilAsync(WebSocket ws, Func<JsonElement, bool> predicate)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var buf = new byte[65536];
        using var ms = new MemoryStream();

        while (!cts.IsCancellationRequested)
        {
            ms.SetLength(0);
            WebSocketReceiveResult res;
            do
            {
                res = await ws.ReceiveAsync(buf, cts.Token);
                if (res.MessageType == WebSocketMessageType.Close)
                    throw new InvalidOperationException("WebSocket closed unexpectedly.");
                ms.Write(buf, 0, res.Count);
            } while (!res.EndOfMessage);

            var text = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
            using var doc = JsonDocument.Parse(text);
            var clone = doc.RootElement.Clone();
            if (predicate(clone))
            {
                return clone;
            }
        }

        throw new TimeoutException("Timed out waiting for expected WebSocket message.");
    }
}

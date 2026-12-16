using System.Net.WebSockets;
using System.Text;
using Pros.Server.Protocol;
using Pros.Server.Rooms;

namespace Pros.Server.Network;

public static class WebSocketHandler
{
    private const int MaxMessageBytes = 32 * 1024;

    public static async Task HandleConnectionAsync(HttpContext context, RoomManager roomManager)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var playerId = $"p-{Guid.NewGuid():N}"[..10];
        var session = new ClientSession(playerId, socket, Random.Shared);
        roomManager.RegisterSession(session);

        using var loopCts = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        var writeTask = session.RunWriteLoopAsync(loopCts.Token);

        try
        {
            await ReceiveLoopAsync(socket, session, roomManager, loopCts.Token);
        }
        catch (Exception ex) when (ex is WebSocketException or IOException or ObjectDisposedException or OperationCanceledException)
        {
        }
        finally
        {
            await roomManager.UnregisterSessionAsync(session);
            await loopCts.CancelAsync();
            try
            {
                await writeTask;
            }
            catch (OperationCanceledException)
            {
            }

            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
                }
                catch (Exception ex) when (ex is WebSocketException or IOException or ObjectDisposedException or OperationCanceledException)
                {
                }
            }
        }
    }

    private static async Task ReceiveLoopAsync(
        WebSocket socket,
        ClientSession session,
        RoomManager roomManager,
        CancellationToken ct)
    {
        var buffer = new byte[8192];
        using var ms = new MemoryStream();

        while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            ms.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }
                if (ms.Length + result.Count > MaxMessageBytes)
                {
                    session.Send(new ErrorMsg("payload_too_large", "Message exceeded maximum size."));
                    return;
                }
                ms.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            if (result.MessageType != WebSocketMessageType.Text)
            {
                continue;
            }

            var json = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
            var cmd = ClientMessageParser.Parse(json, out var parseError);
            if (cmd is null)
            {
                session.Send(new ErrorMsg("bad_request", parseError ?? "Malformed message."));
                continue;
            }

            await roomManager.HandleCommandAsync(session, cmd);
        }
    }
}

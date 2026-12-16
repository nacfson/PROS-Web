using Microsoft.AspNetCore.HttpOverrides;
using Pros.Server.Maps;
using Pros.Server.Network;
using Pros.Server.Protocol;
using Pros.Server.Rooms;

var builder = WebApplication.CreateBuilder(args);

var portEnv = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(portEnv) && int.TryParse(portEnv, out var port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}
else if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")) && !args.Any(a => a.StartsWith("--urls", StringComparison.OrdinalIgnoreCase)))
{
    builder.WebHost.UseUrls("http://0.0.0.0:5000");
}

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = ProtocolJson.Options.PropertyNamingPolicy;
    o.SerializerOptions.DefaultIgnoreCondition = ProtocolJson.Options.DefaultIgnoreCondition;
    foreach (var conv in ProtocolJson.Options.Converters)
    {
        o.SerializerOptions.Converters.Add(conv);
    }
});

var allowedOriginsEnv = Environment.GetEnvironmentVariable("ALLOWED_ORIGINS");
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (string.IsNullOrWhiteSpace(allowedOriginsEnv) || allowedOriginsEnv.Trim() == "*")
        {
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
        }
        else
        {
            var origins = allowedOriginsEnv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
        }
    });
});

var mapRepo = MapRepository.LoadFromDefaultLocations();
builder.Services.AddSingleton(mapRepo);
builder.Services.AddSingleton<RoomManager>();

var app = builder.Build();

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
});

app.UseCors();
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(20),
});

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", (MapRepository maps, RoomManager rooms) => Results.Ok(new
{
    status = "ok",
    mapCount = maps.AllMaps.Count,
    activeRooms = rooms.ActiveRoomCount,
    connectedPlayers = rooms.ConnectedPlayerCount,
}));

app.MapGet("/api/maps", (MapRepository maps) => Results.Ok(maps.AllMaps));
app.MapGet("/api/rooms", (RoomManager rooms) => Results.Ok(rooms.GetRoomSummaries()));

app.Map("/ws", async (HttpContext ctx, RoomManager rooms) =>
{
    await WebSocketHandler.HandleConnectionAsync(ctx, rooms);
});

app.Run();

public partial class Program;

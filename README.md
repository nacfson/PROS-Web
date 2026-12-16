# PROS-Web

PROS-Web ports [Profuri/PROS](https://github.com/Profuri/PROS) from Unity and Photon PUN into a browser multiplayer brawler backed by a native C# .NET 10 authoritative server. Up to four players fight across 15 extracted arenas using air-dash knockouts, timed parry shields, five item buffs, and dynamic train and wind hazards.

For design trade-offs, bug fixes, and the WebSocket wire schema, see [the porting guide](docs/PORTING.md).

## Architecture comparison

| Aspect | Original (`Profuri/PROS`) | `PROS-Web` |
|---|---|---|
| Client runtime | Unity Engine desktop build | TypeScript and HTML5 Canvas 2D |
| Server runtime | Photon PUN (`MasterClient` RPCs) | Native C# .NET 10 ASP.NET Core WebSockets |
| Simulation authority | Client-side physics with host RPCs | 60 Hz single-writer `GameRoom` actor loop |
| State sync | Per-frame PhotonViews and RPCs | 30 Hz interpolated snapshots and discrete events |
| Runtime dependencies | Photon SDK, DOTween, Text Animator | Zero NuGet server packages, zero runtime npm packages |
| Arena data | Unity `.prefab` YAML scenes | Extracted `data/maps/maps.json` (`Map1` to `Map15`) |
| Solo testing | Requires two Unity builds | Host-controlled `BotController` AI slots |

## Repository layout

```text
PROS-Web/
├── client/                  TypeScript + Vite + HTML5 Canvas 2D client
├── data/maps/maps.json      15 arena layouts extracted from Unity prefabs
├── docs/PORTING.md          Architecture notes, bug fixes, and wire protocol
├── scripts/
│   ├── deploy_vps.sh        Self-contained Linux x64 publish and systemd deploy
│   └── verify_e2e.mjs       Headless Chrome + WebSocket end-to-end verifier
├── server/                  Native C# .NET 10 authoritative WebSocket server
├── server.tests/            17 xUnit physics, mode, and WebSocket tests
├── tools/extract_unity_assets.py  Unity prefab and audio extractor
└── Dockerfile               Multi-stage production container build
```

## Controls and game modes

| Action | Input |
|---|---|
| Move and wall slide | `A` or `D`, or Left and Right arrows |
| Jump and wall jump | `Space`, `W`, or Up arrow |
| Air dash toward cursor | `Shift` or Left mouse button |
| Timed parry shield | `F` or Right mouse button |

- **Survive.** Each player has one life per round, and the last fighter inside the arena bounds scores a point.
- **Occupation.** Players hold a capture ring solo until it reaches 100%, with respawns enabled and progress paused when two or more players contest the ring.
- **DeathMatch.** Fighters battle for 45 seconds with respawns enabled; the highest knockout count wins, and ties enter Sudden Death.
- **Win target.** The first player to reach 4 round wins takes the match and can start a new round sequence from the waiting room via `Play Again`.

## Run locally

Prerequisites: .NET 10 SDK and Node.js 22+.

```bash
# 1. Build the static client into server/wwwroot/
cd client
npm install
npm run build

# 2. Start the authoritative .NET 10 server on port 5000
cd ..
dotnet run --project server/Pros.Server.csproj
```

Open `http://127.0.0.1:5000/` in your browser. Click **Create Room** and **+ Add Bot** to play solo immediately, or open a second tab to join by room code.

## Deploy to a web server or game portal

Vite builds the client with `base: './'` and relative `./assets/` paths. You can host the `server/wwwroot/` static bundle and the C# server together or separately, at `/` or under a subpath like `/games/pros/`.

### Combined or reverse-proxied server

Set `PORT` (default `5000`) and `ALLOWED_ORIGINS` (comma-separated origins, or `*`) on `Pros.Server`. An Nginx location block for WebSocket upgrades at `/ws`:

```nginx
location /ws {
    proxy_pass http://127.0.0.1:5000/ws;
    proxy_http_version 1.1;
    proxy_set_header Upgrade $http_upgrade;
    proxy_set_header Connection "upgrade";
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto $scheme;
    proxy_read_timeout 3600s;
}
```

### Split static and WebSocket hosting

Upload `server/wwwroot/` to any static host or iframe portal and point clients to your WebSocket server using either:

1. Query parameter: `https://portal.example.com/games/pros/?server=wss://game.example.com/ws`
2. Runtime config in `config.js` without rebuilding:
   ```js
   window.PROS_CONFIG = { wsUrl: "wss://game.example.com/ws" };
   ```

### Container and VPS deployment

```bash
# Container build and run
docker build -t pros-web .
docker run --rm -p 5000:5000 -e PORT=5000 pros-web

# Self-contained Linux x64 deploy to a systemd + Nginx host
./scripts/deploy_vps.sh pros-web
```

## Regenerate maps and verify

```bash
# Re-extract maps and assets from a local clone of Profuri/PROS
python3 tools/extract_unity_assets.py ../PROS

# Run C# unit and WebSocket integration tests (17 tests)
dotnet test --verbosity normal

# Typecheck and build the web client
cd client && npm run build && cd ..

# Run live server + headless Chrome + WebSocket E2E verification
node scripts/verify_e2e.mjs
```

## Credits

Game concept, 15 arena layouts, item sprites, and sound effects come from [Profuri/PROS](https://github.com/Profuri/PROS).

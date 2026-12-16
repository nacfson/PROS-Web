# Porting PROS from Unity and Photon PUN to the web

This document explains how `PROS-Web` replaces Unity Engine and Photon PUN, lists every original defect fixed during the port, and specifies the WebSocket JSON protocol.

## Architectural changes

### Single-writer authoritative server

The original Unity project used Photon PUN where each client owned its `PlayerBrain` rigidbody, ran hit detection locally, and broadcast state over `PhotonView.RPC` calls. Because `MasterClient` ran mode timers and map events in local Unity scenes, host migration or network jitter could freeze rounds or double-credit wins.

`PROS-Web` moves all game state into `GameRoom` (`server/Rooms/GameRoom.cs`):

- Each room owns a dedicated `PeriodicTimer` loop running at 60 Hz (`SimConstants.FixedDt`) and an unbounded inbound `Channel` queue for joins, leaves, ready toggles, and player inputs.
- All simulation state changes happen on that single room loop thread, eliminating lock contention between physics ticks and socket readers.
- Outbound WebSocket writes per client go through a bounded `Channel<string>` with `DropOldest` backpressure in `ClientSession`, preventing one slow browser from stalling the room.
- Every two simulation ticks (30 Hz), and on every tick that emits a discrete `GameEvent`, the server broadcasts a `SnapshotMsg` to room members.

### Physics and client interpolation

The server runs pure 2D kinematics and collision math in `Vec2` and `Geometry2D` (`server/Simulation/Vec2.cs`):

- Box platforms use oriented bounding-box checks (`CircleVsOrientedBox` and `SegmentVsOrientedBox`) so rotated ramps and angled walls in `Map1` through `Map15` resolve collisions without clipping.
- Solid platforms and `Wall` blocks stop air dashes via swept segment raycasts, while `PassableWall` blocks movement only and lets dashes pass through.
- Grounded players inherit `DeltaPos` from moving platforms each tick so riders move with platforms without slipping off.
- The browser client buffers recent snapshots in `InterpolationBuffer` (`client/src/state/InterpolationBuffer.ts`) with a 45 ms render delay and interpolates positions at display refresh rates, snapping cleanly on spawn or teleport.

### Platform-independent browser delivery

The client uses zero runtime npm libraries and makes zero external CDN calls. `vite.config.ts` sets `base: './'` so generated asset URLs work from root domains, subpaths, or embedded iframes. `InputController` calls `preventDefault()` on `Space` and arrow keys so an embedded frame does not scroll a parent web page.

## Defects fixed from `Profuri/PROS`

| Area | Original behavior in `Profuri/PROS` | Fix in `PROS-Web` | Test coverage |
|---|---|---|---|
| Item spawning | `ItemManager.StartGenerateItem` returned on line 1, disabling all items | Enabled server item spawner and AI movement in `ItemEntity` | `BuffAndItemTests` |
| Multi-buff stacking | `PlayerBuff.AddBuff` switched on combined `_currentBuff` flags, failing when 2+ buffs overlapped | Replaced bitmask switch with independent `Dictionary<BuffType, float>` timers in `PlayerEntity` | `BuffAndItemTests` |
| Buff expiration | `StopCoroutine(Method())` started a new enumerator instead of stopping the active one, and `Heavy` reverted to `500` | Per-buff timers tick down cleanly in `MatchSimulation.StepPlayer` and revert automatically on expiry | `BuffAndItemTests` |
| `Dashing` item aura | `OnCollisionEnter2D` in `PlayerDash` had its knockout call commented out | Added active `BuffType.Dashing` contact knockout checks in `ResolveDashAndContactCombat` | `BuffAndItemTests` |
| Free ground and double dash | `_isDoubleDash` initialized to `false`, allowing two midair dashes and ground dashes | Restricted `PlayerEntity.CanDash` to airborne players below `MaxAirDashes` | `PhysicsAndCombatTests` |
| Stuck `IsDashing` state | `DashCoroutine` exited via `yield break` on hit before clearing `IsDashing = false` | Cleared `attacker.IsDashing = false` immediately on player, parry, or clash contact | `PhysicsAndCombatTests` |
| Infinite defend window | `SamplePlayer` had `_coolTime: 1` shorter than `_defendTime: 1.5` | Set `DefendDuration = 0.70f` and `DefendCooldown = 2.0f` | `PhysicsAndCombatTests` |
| Moving platforms | `MovementPlatform` baked `Time.deltaTime` once in `Init` and reversed every frame past bounds | Replaced with phase-driven oscillation in `PlatformState` | `MapEventAndPlatformTests` |
| Rotating obstacles | `ObstaclePlatform` passed degrees to `quaternion.Euler` (radians) and hit only one `OverlapCircle` result | Converted speeds to radians in `extract_unity_assets.py` and checked every alive player in `ResolveHazards` | `MapEventAndPlatformTests` |
| Wind and train events | `WindMapEvent` sent RPCs every frame; `TrainMapEvent.EndEvent` threw when `_curTrain` was null | Server applies wind inside physics ticks and manages `TrainEventState` phases safely | `MapEventAndPlatformTests` |
| Survive mode premature win | Rounds could end before all players finished spawning | `SurviveModeRule` waits until `HasCompletedInitialSpawn` holds for all players and handles simultaneous KOs as a draw | `GameModeTests` |
| Occupation mode bugs | `OccupationArea` called `GetComponent<TMP_Text>()` instead of `GetComponentInChildren`, and owner change updated progress before resetting | Fixed owner-reset ordering and single-win guard in `OccupationModeRule` | `GameModeTests` |
| DeathMatch null crash | `DeathMatchStageSystem.OnPlayerAttacked` passed `null` attackers into `ContainsKey` | Guarded `LastAttackerId` against null and added Sudden Death tiebreakers in `DeathMatchModeRule` | `GameModeTests` |
| Lobby and end screen | Duplicate `"{Nick}'S ROOM"` names collided, `RoomListScreen` listened to the wrong event, and `StageWinnerScreen` called `Application.Quit()` | Added unique 6-character room codes, automatic `room_list` broadcasts, host transfer, and `Play Again` | `WebSocketIntegrationTests` |

## Map extraction pipeline

`tools/extract_unity_assets.py` reads the Unity `.prefab` YAML files in `Profuri/PROS` without requiring Unity Editor:

1. Scans `Assets/02.Prefabs/Environment/**/*.prefab.meta` to map asset GUIDs to platform, wall, and obstacle templates.
2. Reads `Map1.prefab` through `Map15.prefab`, resolves parent `Transform` offsets, applies `PrefabInstance` property overrides (`m_LocalPosition`, `m_LocalRotation`, `m_LocalScale`, `m_Color`, `_distance`, `_speed`, `_moveAxis`, `_rotateSpeed`), and skips disabled objects (`m_IsActive: 0`).
3. Extracts spawn points from each `Points` transform and computes arena bounds from rotated platform AABBs.
4. Copies item icons, `ObstacleEdge.png`, 13 sound effects, and 2 music tracks into `client/public/assets/`.

## WebSocket protocol

Clients connect to `/ws` using text JSON frames with a `"type"` discriminator field (`camelCase` properties).

### Client to server messages

- `set_profile`: `{ "type": "set_profile", "nickName": "Alice", "color": "#ff595e" }`
- `list_rooms`: `{ "type": "list_rooms" }`
- `create_room`: `{ "type": "create_room", "mode": "survive" | "occupation" | "deathmatch", "name": "Optional" }`
- `join_room`: `{ "type": "join_room", "roomId": "ABCDEF" }`
- `leave_room`: `{ "type": "leave_room" }`
- `toggle_ready`: `{ "type": "toggle_ready", "ready": true }` (`ready` optional)
- `add_bot`: `{ "type": "add_bot" }` (host only)
- `remove_bot`: `{ "type": "remove_bot", "botId": "bot-1" }` (host only; `botId` optional)
- `play_again`: `{ "type": "play_again" }` (valid in `match_winner` phase)
- `input`: `{ "type": "input", "seq": 1, "moveX": 1, "jump": false, "dash": false, "defend": false, "aimX": 1, "aimY": 0 }`
- `ping`: `{ "type": "ping", "clientTimeMs": 123456 }`

### Server to client messages

- `welcome`: assigns `playerId`, default `nickName`, `color`, and `serverTimeMs`.
- `profile_ack`: confirms updated `nickName` and `color`.
- `room_list`: pushed to lobby clients whenever rooms are created, modified, or closed.
- `room_state`: full `RoomDetailDto` (`roomId`, `mode`, `phase`, `hostId`, and member list).
- `left_room`: sent when leaving a room.
- `round_start`: delivers `round`, `mode`, full `MapDefinition`, and starting `players`.
- `snapshot`: 30 Hz `SnapshotDto` containing player states, moving platform transforms, active items, wind/train hazards, mode state, and discrete `events`.
- `round_winner`: announces round winner or draw plus updated standings.
- `match_winner`: announces champion at 4 round wins and unlocks `play_again`.
- `pong`: echoes `clientTimeMs` with `serverTimeMs` for RTT measurement.
- `error`: returns `code` and human-readable `message`.

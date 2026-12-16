export type GameMode = 'survive' | 'occupation' | 'deathmatch';
export type RoomPhase = 'waiting' | 'playing' | 'round_winner' | 'match_winner';
export type PlayerLifeState = 'spawning' | 'alive' | 'knocked_out' | 'dead';
export type BuffType = 'invincible' | 'dashing' | 'range_up' | 'heavy' | 'double_dash';
export type TrainPhase = 'none' | 'warning' | 'moving';

export type PlatformKind =
  | 'normal'
  | 'circle'
  | 'moving_box'
  | 'moving_circle'
  | 'obstacle'
  | 'wall'
  | 'passable_wall'
  | 'bridge';

export interface Vec2 {
  x: number;
  y: number;
}

export interface MapBounds {
  minX: number;
  maxX: number;
  minY: number;
  maxY: number;
}

export interface PlatformDef {
  id: number;
  kind: PlatformKind;
  x: number;
  y: number;
  width: number;
  height: number;
  radius: number;
  rotation: number;
  color: string;
  alpha: number;
  moveAxis: 'none' | 'x' | 'y';
  moveDistance: number;
  moveSpeed: number;
  moveSign: number;
  rotateSpeed: number;
}

export interface MapDefinition {
  id: number;
  name: string;
  bounds: MapBounds;
  deathDistance: number;
  spawnPoints: Vec2[];
  platforms: PlatformDef[];
}

export interface RoomSummary {
  roomId: string;
  name: string;
  mode: GameMode;
  playerCount: number;
  maxPlayers: number;
  phase: RoomPhase;
}

export interface RoomMember {
  id: string;
  nickName: string;
  color: string;
  ready: boolean;
  isHost: boolean;
  isBot: boolean;
  score: number;
}

export interface RoomDetail {
  roomId: string;
  name: string;
  mode: GameMode;
  phase: RoomPhase;
  hostId: string;
  maxPlayers: number;
  players: RoomMember[];
}

export interface BuffState {
  type: BuffType;
  remaining: number;
}

export interface SnapshotPlayer {
  id: string;
  x: number;
  y: number;
  vx: number;
  vy: number;
  facing: number;
  aimX: number;
  aimY: number;
  lifeState: PlayerLifeState;
  isGrounded: boolean;
  isWallSliding: boolean;
  isDashing: boolean;
  isDefending: boolean;
  defendCooldown: number;
  airDashesLeft: number;
  score: number;
  kills: number;
  buffs: BuffState[];
}

export interface SnapshotPlatform {
  id: number;
  x: number;
  y: number;
  rotation: number;
}

export interface SnapshotItem {
  id: string;
  buffType: BuffType;
  x: number;
  y: number;
  hits: number;
  requiredHits: number;
}

export interface SnapshotWind {
  active: boolean;
  direction: number;
  remaining: number;
}

export interface SnapshotTrain {
  phase: TrainPhase;
  x: number;
  y: number;
  direction: number;
  timer: number;
}

export interface SnapshotOccupation {
  x: number;
  y: number;
  radius: number;
  ownerId?: string | null;
  progress: number;
  contested: boolean;
}

export interface SnapshotDeathMatch {
  timeRemaining: number;
  suddenDeath: boolean;
}

export type GameEventType =
  | 'spawn'
  | 'jump'
  | 'land'
  | 'dash'
  | 'defend'
  | 'parry'
  | 'clash'
  | 'otc'
  | 'death'
  | 'item_hit'
  | 'item_take'
  | 'wind_start'
  | 'wind_end'
  | 'train_warn'
  | 'train_go';

export interface GameEvent {
  type: GameEventType;
  x: number;
  y: number;
  playerId?: string;
  targetId?: string;
  buff?: BuffType;
  direction?: number;
}

export interface SnapshotData {
  tick: number;
  serverTimeMs: number;
  players: SnapshotPlayer[];
  platforms: SnapshotPlatform[];
  items: SnapshotItem[];
  wind: SnapshotWind;
  train: SnapshotTrain;
  occupation?: SnapshotOccupation | null;
  deathMatch?: SnapshotDeathMatch | null;
  events: GameEvent[];
}

export type ServerMessage =
  | { type: 'welcome'; playerId: string; nickName: string; color: string; serverTimeMs: number }
  | { type: 'profile_ack'; playerId: string; nickName: string; color: string }
  | { type: 'room_list'; rooms: RoomSummary[] }
  | { type: 'room_state'; room: RoomDetail }
  | { type: 'left_room'; reason: string }
  | { type: 'round_start'; round: number; mode: GameMode; map: MapDefinition; players: RoomMember[] }
  | { type: 'snapshot'; data: SnapshotData }
  | {
      type: 'round_winner';
      winnerId: string | null;
      winnerName: string | null;
      winnerColor: string | null;
      isDraw: boolean;
      round: number;
      standings: RoomMember[];
    }
  | {
      type: 'match_winner';
      winnerId: string | null;
      winnerName: string | null;
      winnerColor: string | null;
      standings: RoomMember[];
    }
  | { type: 'pong'; clientTimeMs: number; serverTimeMs: number }
  | { type: 'error'; code: string; message: string };

export type ClientMessage =
  | { type: 'set_profile'; nickName: string; color: string }
  | { type: 'list_rooms' }
  | { type: 'create_room'; mode: GameMode; name?: string }
  | { type: 'join_room'; roomId: string }
  | { type: 'leave_room' }
  | { type: 'toggle_ready'; ready?: boolean }
  | { type: 'add_bot' }
  | { type: 'remove_bot'; botId?: string }
  | { type: 'play_again' }
  | { type: 'input'; seq: number; moveX: number; jump: boolean; dash: boolean; defend: boolean; aimX: number; aimY: number }
  | { type: 'ping'; clientTimeMs: number };

function isRecord(v: unknown): v is Record<string, unknown> {
  return typeof v === 'object' && v !== null && !Array.isArray(v);
}

function isStr(v: unknown): v is string {
  return typeof v === 'string';
}

function isNum(v: unknown): v is number {
  return typeof v === 'number' && Number.isFinite(v);
}

function isBool(v: unknown): v is boolean {
  return typeof v === 'boolean';
}

export function parseServerMessage(raw: unknown): ServerMessage | null {
  if (!isRecord(raw) || !isStr(raw['type'])) {
    return null;
  }
  const type = raw['type'];

  switch (type) {
    case 'welcome':
      if (isStr(raw['playerId']) && isStr(raw['nickName']) && isStr(raw['color']) && isNum(raw['serverTimeMs'])) {
        return {
          type: 'welcome',
          playerId: raw['playerId'],
          nickName: raw['nickName'],
          color: raw['color'],
          serverTimeMs: raw['serverTimeMs'],
        };
      }
      return null;

    case 'profile_ack':
      if (isStr(raw['playerId']) && isStr(raw['nickName']) && isStr(raw['color'])) {
        return { type: 'profile_ack', playerId: raw['playerId'], nickName: raw['nickName'], color: raw['color'] };
      }
      return null;

    case 'room_list':
      if (Array.isArray(raw['rooms'])) {
        return { type: 'room_list', rooms: raw['rooms'] as RoomSummary[] };
      }
      return null;

    case 'room_state':
      if (isRecord(raw['room']) && isStr(raw['room']['roomId']) && Array.isArray(raw['room']['players'])) {
        return { type: 'room_state', room: raw['room'] as unknown as RoomDetail };
      }
      return null;

    case 'left_room':
      if (isStr(raw['reason'])) {
        return { type: 'left_room', reason: raw['reason'] };
      }
      return null;

    case 'round_start':
      if (isNum(raw['round']) && isStr(raw['mode']) && isRecord(raw['map']) && Array.isArray(raw['players'])) {
        return {
          type: 'round_start',
          round: raw['round'],
          mode: raw['mode'] as GameMode,
          map: raw['map'] as unknown as MapDefinition,
          players: raw['players'] as RoomMember[],
        };
      }
      return null;

    case 'snapshot':
      if (isRecord(raw['data']) && isNum(raw['data']['tick']) && Array.isArray(raw['data']['players'])) {
        return { type: 'snapshot', data: raw['data'] as unknown as SnapshotData };
      }
      return null;

    case 'round_winner':
      if (isBool(raw['isDraw']) && isNum(raw['round']) && Array.isArray(raw['standings'])) {
        return {
          type: 'round_winner',
          winnerId: isStr(raw['winnerId']) ? raw['winnerId'] : null,
          winnerName: isStr(raw['winnerName']) ? raw['winnerName'] : null,
          winnerColor: isStr(raw['winnerColor']) ? raw['winnerColor'] : null,
          isDraw: raw['isDraw'],
          round: raw['round'],
          standings: raw['standings'] as RoomMember[],
        };
      }
      return null;

    case 'match_winner':
      if (Array.isArray(raw['standings'])) {
        return {
          type: 'match_winner',
          winnerId: isStr(raw['winnerId']) ? raw['winnerId'] : null,
          winnerName: isStr(raw['winnerName']) ? raw['winnerName'] : null,
          winnerColor: isStr(raw['winnerColor']) ? raw['winnerColor'] : null,
          standings: raw['standings'] as RoomMember[],
        };
      }
      return null;

    case 'pong':
      if (isNum(raw['clientTimeMs']) && isNum(raw['serverTimeMs'])) {
        return { type: 'pong', clientTimeMs: raw['clientTimeMs'], serverTimeMs: raw['serverTimeMs'] };
      }
      return null;

    case 'error':
      if (isStr(raw['code']) && isStr(raw['message'])) {
        return { type: 'error', code: raw['code'], message: raw['message'] };
      }
      return null;

    default:
      return null;
  }
}

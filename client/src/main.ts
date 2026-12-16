import './ui/styles.css';
import { AudioEngine } from './audio/AudioEngine';
import { InputController } from './input/InputController';
import { GameSocket } from './net/GameSocket';
import { RoomMember, ServerMessage } from './protocol/types';
import { ArenaRenderer } from './render/ArenaRenderer';
import { Camera } from './render/Camera';
import { CharacterRenderer } from './render/CharacterRenderer';
import { ParticleSystem } from './render/ParticleSystem';
import { InterpolationBuffer } from './state/InterpolationBuffer';
import { AppState, ScreenManager } from './ui/ScreenManager';

const canvasEl = document.getElementById('game-canvas');
const uiRootEl = document.getElementById('ui-root');
if (!(canvasEl instanceof HTMLCanvasElement) || !(uiRootEl instanceof HTMLElement)) {
  throw new Error('Missing required DOM mount elements.');
}

const rawCtx = canvasEl.getContext('2d');
if (!rawCtx) {
  throw new Error('2D canvas context unavailable.');
}

const canvas: HTMLCanvasElement = canvasEl;
const uiRoot: HTMLElement = uiRootEl;
const ctx: CanvasRenderingContext2D = rawCtx;

const socket = new GameSocket();
const audio = new AudioEngine();
const camera = new Camera();
const particles = new ParticleSystem();
const charRenderer = new CharacterRenderer();
const arenaRenderer = new ArenaRenderer();
const interp = new InterpolationBuffer();
const input = new InputController(canvas, camera, socket);

const state: AppState = {
  screen: 'nickname',
  connected: false,
  playerId: null,
  nickName: 'Fighter',
  color: '#ff595e',
  rooms: [],
  currentRoom: null,
  currentMap: null,
  currentMode: 'survive',
  currentRound: 1,
  roundWinner: null,
  matchWinner: null,
};

let membersById = new Map<string, RoomMember>();
let lastProcessedEventTick = -1;

const screens = new ScreenManager(uiRoot, socket, audio, state, () => {
  const isPlaying = state.screen === 'playing';
  input.setEnabled(isPlaying);
  if (isPlaying || state.screen === 'round_winner') {
    audio.setBgm('game');
  } else if (state.screen !== 'nickname') {
    audio.setBgm('lobby');
  }
});

// Enter key convenience in Waiting Room
window.addEventListener('keydown', (e) => {
  if (e.key === 'Enter' && state.screen === 'waiting') {
    const active = document.activeElement?.tagName;
    if (active !== 'INPUT' && active !== 'BUTTON') {
      socket.send({ type: 'toggle_ready' });
    }
  }
});

socket.onStatus((connected) => {
  state.connected = connected;
  screens.updateConnectionStatus(connected, socket.rttMs);
  if (!connected && state.screen !== 'nickname') {
    screens.showToast('Disconnected from server. Reconnecting...');
  }
});

socket.onMessage((msg: ServerMessage) => {
  switch (msg.type) {
    case 'welcome':
      state.playerId = msg.playerId;
      if (state.screen === 'nickname') {
        state.nickName = msg.nickName;
        state.color = msg.color;
        screens.render();
      } else {
        socket.send({ type: 'set_profile', nickName: state.nickName, color: state.color });
      }
      break;

    case 'profile_ack':
      state.nickName = msg.nickName;
      state.color = msg.color;
      break;

    case 'room_list':
      state.rooms = msg.rooms;
      if (state.screen === 'menu' || state.screen === 'rooms') {
        screens.render();
      }
      break;

    case 'room_state':
      state.currentRoom = msg.room;
      state.currentMode = msg.room.mode;
      membersById = new Map(msg.room.players.map((p) => [p.id, p]));
      if (msg.room.phase === 'waiting') {
        state.roundWinner = null;
        state.matchWinner = null;
        state.screen = 'waiting';
        screens.render();
      }
      break;

    case 'left_room':
      state.currentRoom = null;
      state.currentMap = null;
      state.roundWinner = null;
      state.matchWinner = null;
      interp.clear();
      particles.clear();
      charRenderer.clear();
      state.screen = 'menu';
      screens.render();
      break;

    case 'round_start':
      state.currentRound = msg.round;
      state.currentMode = msg.mode;
      state.currentMap = msg.map;
      state.roundWinner = null;
      state.matchWinner = null;
      if (state.currentRoom) {
        state.currentRoom = { ...state.currentRoom, players: msg.players, phase: 'playing' };
      }
      membersById = new Map(msg.players.map((p) => [p.id, p]));
      interp.clear();
      particles.clear();
      charRenderer.clear();
      lastProcessedEventTick = -1;
      camera.fitBounds(msg.map.bounds);
      state.screen = 'playing';
      screens.render();
      canvas.focus();
      audio.playSfx('match', 0.45);
      break;

    case 'snapshot': {
      const now = performance.now();
      interp.push(msg.data, now);
      if (msg.data.tick > lastProcessedEventTick) {
        lastProcessedEventTick = msg.data.tick;
        for (const ev of msg.data.events) {
          const pColor = ev.playerId ? membersById.get(ev.playerId)?.color : undefined;
          particles.emitFromEvent(ev, pColor);
          audio.playGameEvent(ev.type);
          if (ev.type === 'parry' || ev.type === 'clash' || ev.type === 'train_go') {
            camera.addShake(0.6);
          } else if (ev.type === 'otc' || ev.type === 'death') {
            camera.addShake(0.95);
          }
        }
      }
      screens.updateHudFromSnapshot(msg.data);
      break;
    }

    case 'round_winner':
      state.roundWinner = {
        winnerId: msg.winnerId,
        winnerName: msg.winnerName,
        winnerColor: msg.winnerColor,
        isDraw: msg.isDraw,
        round: msg.round,
        standings: msg.standings,
      };
      if (state.currentRoom) {
        state.currentRoom = { ...state.currentRoom, players: msg.standings, phase: 'round_winner' };
      }
      membersById = new Map(msg.standings.map((p) => [p.id, p]));
      state.screen = 'round_winner';
      screens.render();
      audio.playSfx(msg.winnerId === state.playerId ? 'victory' : 'lose', 0.55);
      break;

    case 'match_winner':
      state.matchWinner = {
        winnerId: msg.winnerId,
        winnerName: msg.winnerName,
        winnerColor: msg.winnerColor,
        standings: msg.standings,
      };
      if (state.currentRoom) {
        state.currentRoom = { ...state.currentRoom, players: msg.standings, phase: 'match_winner' };
      }
      membersById = new Map(msg.standings.map((p) => [p.id, p]));
      state.screen = 'match_winner';
      screens.render();
      audio.playSfx(msg.winnerId === state.playerId ? 'victory' : 'lose', 0.65);
      break;

    case 'pong':
      screens.updateConnectionStatus(state.connected, socket.rttMs);
      break;

    case 'error':
      audio.playSfx('error', 0.4);
      screens.showToast(msg.message, 'error');
      break;
  }
});

let viewW = window.innerWidth;
let viewH = window.innerHeight;

function resizeCanvas(): void {
  const dpr = Math.min(2, window.devicePixelRatio || 1);
  viewW = canvas.clientWidth || window.innerWidth;
  viewH = canvas.clientHeight || window.innerHeight;
  canvas.width = Math.max(1, Math.floor(viewW * dpr));
  canvas.height = Math.max(1, Math.floor(viewH * dpr));
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  camera.resize(viewW, viewH);
  if (state.currentMap) {
    camera.fitBounds(state.currentMap.bounds);
  }
}

window.addEventListener('resize', resizeCanvas);
resizeCanvas();

let lastFrameMs = performance.now();

function frame(nowMs: number): void {
  const dt = Math.min(0.05, Math.max(0.001, (nowMs - lastFrameMs) / 1000));
  lastFrameMs = nowMs;
  const timeSec = nowMs / 1000;

  camera.stepShake(dt);
  particles.step(dt);

  const snapshot = interp.sample(nowMs);
  if (snapshot && state.playerId) {
    const me = snapshot.players.find((p) => p.id === state.playerId);
    if (me) {
      input.localWorldPos = { x: me.x, y: me.y };
    }
  }

  input.tickSend(nowMs);

  const map = state.currentMap;
  if (map) {
    arenaRenderer.renderBackground(ctx, map, viewW, viewH);
    ctx.save();
    camera.applyTransform(ctx);
    arenaRenderer.renderWorldBackdrop(ctx, map);
    arenaRenderer.renderPlatforms(ctx, map, snapshot, timeSec);
    if (snapshot) {
      arenaRenderer.renderOccupationZone(ctx, snapshot.occupation ?? null, membersById);
      arenaRenderer.renderItems(ctx, snapshot.items, timeSec);
      charRenderer.renderPlayers(
        ctx,
        snapshot.players,
        membersById,
        state.playerId,
        input.getAimWorld(),
        timeSec,
        particles,
      );
      particles.render(ctx);
      arenaRenderer.renderEventsOverlay(ctx, map, snapshot.wind, snapshot.train, timeSec);
    }
    ctx.restore();
  } else {
    // Clean animated lobby backdrop
    const grad = ctx.createLinearGradient(0, 0, 0, viewH);
    grad.addColorStop(0, '#0b1021');
    grad.addColorStop(1, '#18102d');
    ctx.fillStyle = grad;
    ctx.fillRect(0, 0, viewW, viewH);
  }

  requestAnimationFrame(frame);
}

socket.connect();
requestAnimationFrame(frame);

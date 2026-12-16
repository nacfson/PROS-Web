import { AudioEngine } from '../audio/AudioEngine';
import { GameSocket } from '../net/GameSocket';
import {
  BuffType,
  GameMode,
  MapDefinition,
  RoomDetail,
  RoomMember,
  RoomSummary,
  SnapshotData,
} from '../protocol/types';

export type ScreenName =
  | 'nickname'
  | 'menu'
  | 'mode'
  | 'rooms'
  | 'waiting'
  | 'playing'
  | 'round_winner'
  | 'match_winner';

const SWATCH_COLORS = [
  '#ff595e',
  '#ffca3a',
  '#8ac926',
  '#1982c4',
  '#6a4c93',
  '#ff924c',
  '#00bbf9',
  '#f15bb5',
];

const BUFF_INFO: Record<BuffType, { label: string; icon: string }> = {
  invincible: { label: 'Invincible', icon: './assets/icons/InvincibleItem.png' },
  dashing: { label: 'Dashing Aura', icon: './assets/icons/Dashing.png' },
  range_up: { label: 'Range Up', icon: './assets/icons/RangeUpItem.png' },
  heavy: { label: 'Heavy', icon: './assets/icons/HeavyItem.png' },
  double_dash: { label: 'Double Dash', icon: './assets/icons/DoubleItem.png' },
};

export interface AppState {
  screen: ScreenName;
  connected: boolean;
  playerId: string | null;
  nickName: string;
  color: string;
  rooms: RoomSummary[];
  currentRoom: RoomDetail | null;
  currentMap: MapDefinition | null;
  currentMode: GameMode;
  currentRound: number;
  roundWinner: {
    winnerId: string | null;
    winnerName: string | null;
    winnerColor: string | null;
    isDraw: boolean;
    round: number;
    standings: RoomMember[];
  } | null;
  matchWinner: {
    winnerId: string | null;
    winnerName: string | null;
    winnerColor: string | null;
    standings: RoomMember[];
  } | null;
}

export class ScreenManager {
  private toastMsg: { text: string; kind: 'error' | 'info' } | null = null;
  private toastTimer: number | null = null;

  private readonly hudTimerEl: HTMLElement | null = null;
  private hudScoreContainer: HTMLElement | null = null;
  private hudRoundMetaEl: HTMLElement | null = null;
  private hudModeBadgeEl: HTMLElement | null = null;
  private hudBuffsEl: HTMLElement | null = null;
  private statusTextEl: HTMLElement | null = null;
  private statusDotEl: HTMLElement | null = null;
  private muteBtnEl: HTMLButtonElement | null = null;

  public constructor(
    private readonly root: HTMLElement,
    private readonly socket: GameSocket,
    private readonly audio: AudioEngine,
    private readonly state: AppState,
    private readonly onStateScreenChange: () => void,
  ) {
    this.render();
  }

  public showToast(text: string, kind: 'error' | 'info' = 'error'): void {
    this.toastMsg = { text, kind };
    if (this.toastTimer !== null) window.clearTimeout(this.toastTimer);
    this.toastTimer = window.setTimeout(() => {
      this.toastMsg = null;
      this.renderToast();
    }, 3000);
    this.renderToast();
  }

  public updateConnectionStatus(connected: boolean, rttMs: number): void {
    if (this.statusDotEl) {
      this.statusDotEl.classList.toggle('online', connected);
    }
    if (this.statusTextEl) {
      this.statusTextEl.textContent = connected ? `Online · ${rttMs} ms` : 'Connecting...';
    }
  }

  public updateHudFromSnapshot(snapshot: SnapshotData): void {
    if (this.state.screen !== 'playing') return;

    if (this.hudModeBadgeEl) {
      if (snapshot.deathMatch) {
        const dm = snapshot.deathMatch;
        this.hudModeBadgeEl.textContent = dm.suddenDeath
          ? 'SUDDEN DEATH'
          : `TIME ${Math.ceil(dm.timeRemaining)}s`;
      } else if (snapshot.occupation) {
        const occ = snapshot.occupation;
        const owner = occ.ownerId
          ? (this.state.currentRoom?.players.find((p) => p.id === occ.ownerId)?.nickName ?? 'Player')
          : 'Neutral';
        this.hudModeBadgeEl.textContent = occ.contested
          ? 'ZONE CONTESTED'
          : `${owner}: ${Math.round(occ.progress * 100)}%`;
      } else if (snapshot.wind.active) {
        this.hudModeBadgeEl.textContent = `WIND ${snapshot.wind.direction > 0 ? '→' : '←'}`;
      } else if (snapshot.train.phase !== 'none') {
        this.hudModeBadgeEl.textContent = snapshot.train.phase === 'warning' ? 'TRAIN WARNING!' : 'EXPRESS TRAIN!';
      } else {
        this.hudModeBadgeEl.textContent = this.state.currentMode.toUpperCase();
      }
    }

    if (this.hudScoreContainer && this.state.currentRoom) {
      const members = this.state.currentRoom.players;
      for (const snapP of snapshot.players) {
        const member = members.find((m) => m.id === snapP.id);
        const entryEl = this.hudScoreContainer.querySelector(`[data-score-id="${snapP.id}"]`);
        if (!entryEl) continue;
        const pips = entryEl.querySelectorAll('.score-pip');
        pips.forEach((pip, idx) => {
          (pip as HTMLElement).style.background =
            snapP.score >= idx + 1 ? (member?.color ?? '#38bdf8') : 'rgba(148, 163, 184, 0.22)';
        });
        const killEl = entryEl.querySelector('.score-kills');
        if (killEl && this.state.currentMode === 'deathmatch') {
          killEl.textContent = `${snapP.kills}K`;
        }
      }
    }

    if (this.hudBuffsEl && this.state.playerId) {
      const me = snapshot.players.find((p) => p.id === this.state.playerId);
      if (!me || me.buffs.length === 0) {
        this.hudBuffsEl.innerHTML = '';
      } else {
        this.hudBuffsEl.innerHTML = me.buffs
          .map((b) => {
            const info = BUFF_INFO[b.type];
            return `<div class="buff-pill"><img src="${info.icon}" alt="${info.label}"/><span>${info.label} ${b.remaining.toFixed(1)}s</span></div>`;
          })
          .join('');
      }
    }
    void this.hudTimerEl;
    void this.hudRoundMetaEl;
  }

  public render(): void {
    this.root.innerHTML = '';

    // Persistent top-right status + mute bar
    const statusBar = document.createElement('div');
    statusBar.className = 'top-bar-status interactive';
    statusBar.innerHTML = `
      <span class="pill"><span class="dot ${this.state.connected ? 'online' : ''}"></span><span class="status-label">${this.state.connected ? `Online · ${this.socket.rttMs} ms` : 'Connecting...'}</span></span>
      <button type="button" class="icon-btn" data-testid="btn-mute">${this.audio.muted ? 'Audio: Off' : 'Audio: On'}</button>
    `;
    this.statusDotEl = statusBar.querySelector('.dot');
    this.statusTextEl = statusBar.querySelector('.status-label');
    this.muteBtnEl = statusBar.querySelector('[data-testid="btn-mute"]');
    this.muteBtnEl?.addEventListener('click', () => {
      const muted = this.audio.toggleMute();
      if (this.muteBtnEl) this.muteBtnEl.textContent = muted ? 'Audio: Off' : 'Audio: On';
    });
    this.root.appendChild(statusBar);

    switch (this.state.screen) {
      case 'nickname':
        this.renderNicknameScreen();
        break;
      case 'menu':
        this.renderMenuScreen();
        break;
      case 'mode':
        this.renderModeScreen();
        break;
      case 'rooms':
        this.renderRoomsScreen();
        break;
      case 'waiting':
        this.renderWaitingScreen();
        break;
      case 'playing':
        this.renderPlayingHud();
        break;
      case 'round_winner':
        this.renderPlayingHud();
        this.renderRoundWinnerOverlay();
        break;
      case 'match_winner':
        this.renderMatchWinnerScreen();
        break;
    }

    this.renderToast();
    this.onStateScreenChange();
  }

  private renderNicknameScreen(): void {
    const wrap = this.createBackdrop();
    const panel = document.createElement('div');
    panel.className = 'panel panel-narrow interactive';
    panel.innerHTML = `
      <h1 class="title-logo">PROS</h1>
      <p class="subtitle">2D Dash &amp; Parry Arena Brawler</p>
      <label class="field-label" for="nick-input">Nickname (max 12 chars)</label>
      <input id="nick-input" data-testid="input-nickname" class="text-input" maxlength="12" value="${this.escapeHtml(this.state.nickName)}" placeholder="Enter your name" />
      <label class="field-label" style="margin-top: 16px;">Fighter Color</label>
      <div class="swatch-row">
        ${SWATCH_COLORS.map(
          (c) => `<button type="button" class="swatch ${c === this.state.color ? 'selected' : ''}" data-color="${c}" style="background:${c};" aria-label="Color ${c}"></button>`,
        ).join('')}
        <button type="button" class="btn btn-secondary" data-testid="btn-random-color" style="padding: 6px 12px; font-size: 12px;">Random</button>
      </div>
      <button type="button" class="btn btn-accent" style="width:100%;" data-testid="btn-enter-lobby">Enter Arena</button>
    `;

    const input = panel.querySelector('#nick-input') as HTMLInputElement;
    panel.querySelectorAll<HTMLButtonElement>('.swatch').forEach((btn) => {
      btn.addEventListener('click', () => {
        this.audio.playSfx('click');
        const c = btn.dataset['color'];
        if (c) {
          this.state.color = c;
          panel.querySelectorAll('.swatch').forEach((s) => s.classList.remove('selected'));
          btn.classList.add('selected');
        }
      });
    });

    panel.querySelector('[data-testid="btn-random-color"]')?.addEventListener('click', () => {
      this.audio.playSfx('click');
      const next = SWATCH_COLORS[Math.floor(Math.random() * SWATCH_COLORS.length)] ?? '#ff595e';
      this.state.color = next;
      panel.querySelectorAll<HTMLElement>('.swatch').forEach((s) => {
        s.classList.toggle('selected', s.dataset['color'] === next);
      });
    });

    const submit = () => {
      const nick = input.value.trim();
      if (!nick) {
        this.showToast('Please enter a nickname.');
        return;
      }
      this.audio.playSfx('select');
      this.state.nickName = nick;
      this.socket.send({ type: 'set_profile', nickName: nick, color: this.state.color });
      this.state.screen = 'menu';
      this.render();
    };

    panel.querySelector('[data-testid="btn-enter-lobby"]')?.addEventListener('click', submit);
    input.addEventListener('keydown', (e) => {
      if (e.key === 'Enter') submit();
    });

    wrap.appendChild(panel);
    this.root.appendChild(wrap);
    input.focus();
  }

  private renderMenuScreen(): void {
    const wrap = this.createBackdrop();
    const panel = document.createElement('div');
    panel.className = 'panel panel-narrow interactive';
    panel.innerHTML = `
      <h1 class="title-logo">PROS</h1>
      <p class="subtitle">Playing as <strong style="color:${this.escapeHtml(this.state.color)}">${this.escapeHtml(this.state.nickName)}</strong></p>
      <div class="stack-v">
        <button type="button" class="btn btn-accent" data-testid="btn-create-room">Create Room</button>
        <button type="button" class="btn btn-primary" data-testid="btn-room-list">Room List (${this.state.rooms.length})</button>
        <button type="button" class="btn btn-secondary" data-testid="btn-edit-profile">Change Nickname / Color</button>
      </div>
      <div class="controls-grid">
        <div class="control-chip"><kbd>A / D</kbd><div>Move &amp; Wall Slide</div></div>
        <div class="control-chip"><kbd>SPACE / W</kbd><div>Jump / Wall Jump</div></div>
        <div class="control-chip"><kbd>SHIFT / LMB</kbd><div>Air Dash to Cursor</div></div>
        <div class="control-chip"><kbd>F / RMB</kbd><div>Timed Parry Shield</div></div>
      </div>
    `;

    panel.querySelector('[data-testid="btn-create-room"]')?.addEventListener('click', () => {
      this.audio.playSfx('select');
      this.state.screen = 'mode';
      this.render();
    });

    panel.querySelector('[data-testid="btn-room-list"]')?.addEventListener('click', () => {
      this.audio.playSfx('select');
      this.socket.send({ type: 'list_rooms' });
      this.state.screen = 'rooms';
      this.render();
    });

    panel.querySelector('[data-testid="btn-edit-profile"]')?.addEventListener('click', () => {
      this.audio.playSfx('click');
      this.state.screen = 'nickname';
      this.render();
    });

    wrap.appendChild(panel);
    this.root.appendChild(wrap);
  }

  private renderModeScreen(): void {
    const wrap = this.createBackdrop();
    const panel = document.createElement('div');
    panel.className = 'panel interactive';
    panel.innerHTML = `
      <div class="row-between" style="margin-bottom: 16px;">
        <h2 class="section-heading" style="margin:0;">Select Game Mode</h2>
        <button type="button" class="btn btn-secondary" data-testid="btn-mode-back">Back</button>
      </div>
      <label class="field-label" for="room-name-input">Room Name (optional)</label>
      <input id="room-name-input" data-testid="input-room-name" class="text-input" maxlength="24" placeholder="${this.escapeHtml(this.state.nickName)}'S ROOM" style="margin-bottom: 18px;" />
      <div class="mode-grid">
        <button type="button" class="mode-card" data-testid="btn-mode-survive" data-mode="survive">
          <h3>SURVIVE</h3>
          <p>Last fighter standing wins the round. One life per round across 15 shifting arenas.</p>
        </button>
        <button type="button" class="mode-card" data-testid="btn-mode-occupation" data-mode="occupation">
          <h3>OCCUPATION</h3>
          <p>Hold the capture zone solo to 100%. Respawns enabled. Contested zones pause progress.</p>
        </button>
        <button type="button" class="mode-card" data-testid="btn-mode-deathmatch" data-mode="deathmatch">
          <h3>DEATHMATCH</h3>
          <p>45s brawl with respawns. Most knockouts wins; ties trigger Sudden Death.</p>
        </button>
      </div>
    `;

    const nameInput = panel.querySelector('#room-name-input') as HTMLInputElement;
    panel.querySelectorAll<HTMLButtonElement>('.mode-card').forEach((card) => {
      card.addEventListener('click', () => {
        const mode = card.dataset['mode'] as GameMode | undefined;
        if (!mode) return;
        this.audio.playSfx('select');
        const customName = nameInput.value.trim();
        this.socket.send({
          type: 'create_room',
          mode,
          ...(customName ? { name: customName } : {}),
        });
      });
    });

    panel.querySelector('[data-testid="btn-mode-back"]')?.addEventListener('click', () => {
      this.audio.playSfx('cancel');
      this.state.screen = 'menu';
      this.render();
    });

    wrap.appendChild(panel);
    this.root.appendChild(wrap);
  }

  private renderRoomsScreen(): void {
    const wrap = this.createBackdrop();
    const panel = document.createElement('div');
    panel.className = 'panel interactive';

    const roomRows =
      this.state.rooms.length === 0
        ? `<div class="room-card" style="justify-content:center; color:#94a3b8;">No active rooms yet. Create one or join by code!</div>`
        : this.state.rooms
            .map(
              (r) => `
          <div class="room-card">
            <div>
              <div style="font-weight:800; font-size:15px;">${this.escapeHtml(r.name)} <span class="badge">${r.roomId}</span></div>
              <div style="margin-top:4px; display:flex; gap:6px; align-items:center;">
                <span class="badge badge-warn">${r.mode}</span>
                <span style="font-size:12px; color:#cbd5e1;">${r.playerCount} / ${r.maxPlayers} players · ${r.phase}</span>
              </div>
            </div>
            <button type="button" class="btn btn-primary" data-join-id="${r.roomId}" ${r.phase !== 'waiting' || r.playerCount >= r.maxPlayers ? 'disabled' : ''}>Join</button>
          </div>
        `,
            )
            .join('');

    panel.innerHTML = `
      <div class="row-between" style="margin-bottom: 14px;">
        <h2 class="section-heading" style="margin:0;">Room List</h2>
        <div style="display:flex; gap:8px;">
          <button type="button" class="btn btn-secondary" data-testid="btn-rooms-refresh">Refresh</button>
          <button type="button" class="btn btn-secondary" data-testid="btn-rooms-back">Back</button>
        </div>
      </div>
      <div style="display:flex; gap:8px; margin-bottom:10px;">
        <input id="join-code-input" class="text-input" maxlength="6" placeholder="Enter 6-char room code" style="text-transform:uppercase;" />
        <button type="button" class="btn btn-accent" data-testid="btn-join-code">Join Code</button>
      </div>
      <div class="room-list">${roomRows}</div>
    `;

    panel.querySelector('[data-testid="btn-rooms-refresh"]')?.addEventListener('click', () => {
      this.audio.playSfx('click');
      this.socket.send({ type: 'list_rooms' });
    });

    panel.querySelector('[data-testid="btn-rooms-back"]')?.addEventListener('click', () => {
      this.audio.playSfx('cancel');
      this.state.screen = 'menu';
      this.render();
    });

    const codeInput = panel.querySelector('#join-code-input') as HTMLInputElement;
    panel.querySelector('[data-testid="btn-join-code"]')?.addEventListener('click', () => {
      const code = codeInput.value.trim().toUpperCase();
      if (!code) return;
      this.audio.playSfx('select');
      this.socket.send({ type: 'join_room', roomId: code });
    });

    panel.querySelectorAll<HTMLButtonElement>('[data-join-id]').forEach((btn) => {
      btn.addEventListener('click', () => {
        const roomId = btn.dataset['joinId'];
        if (!roomId) return;
        this.audio.playSfx('select');
        this.socket.send({ type: 'join_room', roomId });
      });
    });

    wrap.appendChild(panel);
    this.root.appendChild(wrap);
  }

  private renderWaitingScreen(): void {
    const room = this.state.currentRoom;
    if (!room) return;

    const me = room.players.find((p) => p.id === this.state.playerId);
    const isHost = room.hostId === this.state.playerId;
    const hasBots = room.players.some((p) => p.isBot);

    const slotsHtml: string[] = [];
    for (let i = 0; i < room.maxPlayers; i++) {
      const m = room.players[i];
      if (!m) {
        slotsHtml.push(`<div class="player-slot empty">Empty Slot</div>`);
      } else {
        slotsHtml.push(`
          <div class="player-slot">
            <div style="display:flex; align-items:center; gap:10px; min-width:0;">
              <span class="avatar-dot" style="background:${this.escapeHtml(m.color)}"></span>
              <div style="min-width:0;">
                <div style="font-weight:800; font-size:14px; overflow:hidden; text-overflow:ellipsis; white-space:nowrap;">${this.escapeHtml(m.nickName)}</div>
                <div style="display:flex; gap:5px; margin-top:3px;">
                  ${m.isHost ? '<span class="badge badge-warn">HOST</span>' : ''}
                  ${m.isBot ? '<span class="badge">BOT</span>' : ''}
                </div>
              </div>
            </div>
            <span class="badge ${m.ready ? 'badge-ready' : ''}">${m.ready ? 'READY' : 'WAIT'}</span>
          </div>
        `);
      }
    }

    const wrap = this.createBackdrop();
    const panel = document.createElement('div');
    panel.className = 'panel interactive';
    panel.innerHTML = `
      <div class="row-between">
        <div>
          <h2 class="section-heading" style="margin:0;">${this.escapeHtml(room.name)}</h2>
          <div style="margin-top:6px; display:flex; gap:8px; align-items:center; flex-wrap:wrap;">
            <span class="badge badge-warn">${room.mode}</span>
            <button type="button" class="icon-btn" data-testid="btn-copy-code">Code: ${room.roomId} (Copy)</button>
            <span style="font-size:12px; color:#94a3b8;">Need 2+ players &amp; all ready to start</span>
          </div>
        </div>
        <button type="button" class="btn btn-danger" data-testid="btn-leave-room">Leave</button>
      </div>
      <div class="player-grid">${slotsHtml.join('')}</div>
      <div class="row-between">
        <div style="display:flex; gap:8px; flex-wrap:wrap;">
          ${
            isHost
              ? `<button type="button" class="btn btn-secondary" data-testid="btn-add-bot" ${room.players.length >= room.maxPlayers ? 'disabled' : ''}>+ Add Bot</button>
                 <button type="button" class="btn btn-secondary" data-testid="btn-remove-bot" ${!hasBots ? 'disabled' : ''}>- Remove Bot</button>`
              : ''
          }
        </div>
        <button type="button" class="btn ${me?.ready ? 'btn-secondary' : 'btn-success'}" data-testid="btn-toggle-ready">
          ${me?.ready ? 'Cancel Ready' : 'Ready (Enter)'}
        </button>
      </div>
    `;

    panel.querySelector('[data-testid="btn-copy-code"]')?.addEventListener('click', () => {
      void navigator.clipboard?.writeText(room.roomId);
      this.showToast(`Copied room code ${room.roomId}`, 'info');
    });

    panel.querySelector('[data-testid="btn-leave-room"]')?.addEventListener('click', () => {
      this.audio.playSfx('cancel');
      this.socket.send({ type: 'leave_room' });
    });

    panel.querySelector('[data-testid="btn-add-bot"]')?.addEventListener('click', () => {
      this.audio.playSfx('click');
      this.socket.send({ type: 'add_bot' });
    });

    panel.querySelector('[data-testid="btn-remove-bot"]')?.addEventListener('click', () => {
      this.audio.playSfx('click');
      this.socket.send({ type: 'remove_bot' });
    });

    panel.querySelector('[data-testid="btn-toggle-ready"]')?.addEventListener('click', () => {
      this.audio.playSfx('select');
      this.socket.send({ type: 'toggle_ready' });
    });

    wrap.appendChild(panel);
    this.root.appendChild(wrap);
  }

  private renderPlayingHud(): void {
    const room = this.state.currentRoom;
    const mapName = this.state.currentMap?.name ?? 'Arena';

    const hud = document.createElement('div');
    hud.className = 'hud-top';

    const meta = document.createElement('div');
    meta.className = 'hud-meta interactive';
    meta.innerHTML = `
      <span class="pill">R${this.state.currentRound} · ${this.escapeHtml(mapName)}</span>
      <span class="pill" data-testid="hud-mode-status">${this.state.currentMode.toUpperCase()}</span>
      <button type="button" class="icon-btn" data-testid="btn-hud-leave">Leave</button>
    `;
    meta.querySelector('[data-testid="btn-hud-leave"]')?.addEventListener('click', () => {
      this.audio.playSfx('cancel');
      this.socket.send({ type: 'leave_room' });
    });
    this.hudModeBadgeEl = meta.querySelector('[data-testid="hud-mode-status"]');
    this.hudRoundMetaEl = meta;

    const sb = document.createElement('div');
    sb.className = 'scoreboard';
    if (room) {
      sb.innerHTML = room.players
        .map(
          (m) => `
        <div class="score-entry" data-score-id="${m.id}">
          <span class="avatar-dot" style="width:14px; height:14px; background:${this.escapeHtml(m.color)}"></span>
          <span class="score-name">${this.escapeHtml(m.nickName)}</span>
          <div class="score-pips">
            ${[0, 1, 2, 3].map((idx) => `<span class="score-pip" style="background:${m.score >= idx + 1 ? this.escapeHtml(m.color) : 'rgba(148,163,184,0.22)'}"></span>`).join('')}
          </div>
          ${this.state.currentMode === 'deathmatch' ? '<span class="score-kills" style="font-size:11px; color:#fbbf24; font-weight:700;">0K</span>' : ''}
        </div>
      `,
        )
        .join('');
    }
    this.hudScoreContainer = sb;

    hud.appendChild(meta);
    hud.appendChild(sb);
    this.root.appendChild(hud);

    const buffsEl = document.createElement('div');
    buffsEl.className = 'hud-buffs';
    this.hudBuffsEl = buffsEl;
    this.root.appendChild(buffsEl);
  }

  private renderRoundWinnerOverlay(): void {
    const rw = this.state.roundWinner;
    if (!rw) return;

    const overlay = document.createElement('div');
    overlay.className = 'round-banner-overlay';
    const headline = rw.isDraw ? 'ROUND DRAW' : `${this.escapeHtml(rw.winnerName ?? 'WINNER')}`;
    const bannerColor = rw.winnerColor ?? '#ffca3a';

    overlay.innerHTML = `
      <div class="banner-strip banner-slide-left">ROUND ${rw.round} COMPLETE</div>
      <div class="panel" style="max-width:560px; text-align:center;">
        <div style="font-size:13px; color:#94a3b8; font-weight:700; letter-spacing:0.08em;">NEXT ARENA LOADING...</div>
        <h2 style="margin:8px 0 16px; font-size:32px; color:${this.escapeHtml(bannerColor)}">${rw.isDraw ? 'NO SURVIVORS — DRAW' : `${headline} WINS!`}</h2>
        <div class="scoreboard" style="justify-content:center;">
          ${rw.standings
            .map(
              (s) => `
            <div class="score-entry">
              <span class="avatar-dot" style="width:16px; height:16px; background:${this.escapeHtml(s.color)}"></span>
              <span class="score-name">${this.escapeHtml(s.nickName)}</span>
              <span class="badge badge-warn">${s.score} / 4</span>
            </div>
          `,
            )
            .join('')}
        </div>
      </div>
      <div class="banner-strip banner-slide-right" style="color:${this.escapeHtml(bannerColor)}">${headline}</div>
    `;
    this.root.appendChild(overlay);
  }

  private renderMatchWinnerScreen(): void {
    const mw = this.state.matchWinner;
    if (!mw) return;

    const wrap = this.createBackdrop();
    const panel = document.createElement('div');
    panel.className = 'panel panel-narrow interactive';
    const sorted = [...mw.standings].sort((a, b) => b.score - a.score);

    panel.innerHTML = `
      <div style="text-align:center;">
        <div class="badge badge-warn" style="margin-bottom:10px;">MATCH CHAMPION</div>
        <h1 style="margin:0 0 8px; font-size:34px; color:${this.escapeHtml(mw.winnerColor ?? '#ffca3a')}">${this.escapeHtml(mw.winnerName ?? 'Champion')}</h1>
        <p class="subtitle">Victory at 4 round wins!</p>
      </div>
      <div class="stack-v" style="margin-bottom:20px;">
        ${sorted
          .map(
            (s, i) => `
          <div class="room-card">
            <div style="display:flex; align-items:center; gap:10px;">
              <strong>#${i + 1}</strong>
              <span class="avatar-dot" style="width:18px; height:18px; background:${this.escapeHtml(s.color)}"></span>
              <span>${this.escapeHtml(s.nickName)}</span>
            </div>
            <span class="badge badge-ready">${s.score} Wins</span>
          </div>
        `,
          )
          .join('')}
      </div>
      <div class="row-between">
        <button type="button" class="btn btn-secondary" data-testid="btn-match-lobby">Back to Lobby</button>
        <button type="button" class="btn btn-accent" data-testid="btn-play-again">Play Again</button>
      </div>
    `;

    panel.querySelector('[data-testid="btn-match-lobby"]')?.addEventListener('click', () => {
      this.audio.playSfx('cancel');
      this.socket.send({ type: 'leave_room' });
    });

    panel.querySelector('[data-testid="btn-play-again"]')?.addEventListener('click', () => {
      this.audio.playSfx('select');
      this.socket.send({ type: 'play_again' });
    });

    wrap.appendChild(panel);
    this.root.appendChild(wrap);
  }

  private renderToast(): void {
    this.root.querySelectorAll('.toast').forEach((el) => el.remove());
    if (!this.toastMsg) return;
    const toast = document.createElement('div');
    toast.className = `toast ${this.toastMsg.kind === 'info' ? 'info' : ''}`;
    toast.textContent = this.toastMsg.text;
    this.root.appendChild(toast);
  }

  private createBackdrop(): HTMLDivElement {
    const div = document.createElement('div');
    div.className = 'screen-backdrop';
    return div;
  }

  private escapeHtml(str: string): string {
    return str
      .replaceAll('&', '&amp;')
      .replaceAll('<', '&lt;')
      .replaceAll('>', '&gt;')
      .replaceAll('"', '&quot;')
      .replaceAll("'", '&#39;');
  }
}

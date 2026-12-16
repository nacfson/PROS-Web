import { GameEventType } from '../protocol/types';

type BgmTrack = 'none' | 'lobby' | 'game';

export class AudioEngine {
  private readonly sfxUrls: Record<string, string> = {
    jump: './assets/sounds/jump.wav',
    death: './assets/sounds/die.wav',
    victory: './assets/sounds/victory.wav',
    lose: './assets/sounds/lose.wav',
    click: './assets/sounds/click.wav',
    select: './assets/sounds/select.wav',
    cancel: './assets/sounds/cancel.wav',
    join: './assets/sounds/join.wav',
    match: './assets/sounds/match.wav',
    success: './assets/sounds/success.wav',
    wind: './assets/sounds/wind.wav',
    error: './assets/sounds/error.wav',
    tick: './assets/sounds/tick.wav',
  };

  private readonly audioCache = new Map<string, HTMLAudioElement>();
  private bgmLobby: HTMLAudioElement | null = null;
  private bgmGame: HTMLAudioElement | null = null;
  private currentTrack: BgmTrack = 'none';
  private unlocked = false;
  public muted = false;

  public constructor() {
    const unlock = () => {
      this.unlocked = true;
      this.syncBgm();
      window.removeEventListener('pointerdown', unlock);
      window.removeEventListener('keydown', unlock);
    };
    window.addEventListener('pointerdown', unlock, { once: true });
    window.addEventListener('keydown', unlock, { once: true });
  }

  public setMuted(muted: boolean): void {
    this.muted = muted;
    this.syncBgm();
  }

  public toggleMute(): boolean {
    this.setMuted(!this.muted);
    return this.muted;
  }

  public setBgm(track: BgmTrack): void {
    if (this.currentTrack === track) return;
    this.currentTrack = track;
    this.syncBgm();
  }

  public playSfx(name: string, volume = 0.45): void {
    if (this.muted || !this.unlocked) return;
    const url = this.sfxUrls[name];
    if (!url) return;

    try {
      let base = this.audioCache.get(name);
      if (!base) {
        base = new Audio(url);
        this.audioCache.set(name, base);
      }
      const clone = base.cloneNode(true) as HTMLAudioElement;
      clone.volume = volume;
      void clone.play().catch(() => {});
    } catch {
      // Ignore audio errors in headless / restricted environments
    }
  }

  public playGameEvent(type: GameEventType): void {
    switch (type) {
      case 'jump':
        this.playSfx('jump', 0.35);
        break;
      case 'dash':
        this.playSfx('select', 0.35);
        break;
      case 'defend':
        this.playSfx('tick', 0.4);
        break;
      case 'parry':
        this.playSfx('success', 0.55);
        break;
      case 'clash':
        this.playSfx('match', 0.5);
        break;
      case 'otc':
        this.playSfx('error', 0.55);
        break;
      case 'death':
        this.playSfx('death', 0.5);
        break;
      case 'item_hit':
        this.playSfx('click', 0.4);
        break;
      case 'item_take':
        this.playSfx('success', 0.5);
        break;
      case 'wind_start':
        this.playSfx('wind', 0.4);
        break;
      case 'train_warn':
        this.playSfx('tick', 0.55);
        break;
      case 'train_go':
        this.playSfx('match', 0.5);
        break;
      default:
        break;
    }
  }

  private syncBgm(): void {
    if (!this.bgmLobby) {
      this.bgmLobby = new Audio('./assets/music/bgm_lobby.wav');
      this.bgmLobby.loop = true;
      this.bgmLobby.volume = 0.22;
    }
    if (!this.bgmGame) {
      this.bgmGame = new Audio('./assets/music/bgm_game.wav');
      this.bgmGame.loop = true;
      this.bgmGame.volume = 0.22;
    }

    this.bgmLobby.pause();
    this.bgmGame.pause();

    if (this.muted || !this.unlocked || this.currentTrack === 'none') {
      return;
    }

    const active = this.currentTrack === 'lobby' ? this.bgmLobby : this.bgmGame;
    void active.play().catch(() => {});
  }
}

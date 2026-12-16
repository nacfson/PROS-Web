import { ClientMessage, parseServerMessage, ServerMessage } from '../protocol/types';

declare global {
  interface Window {
    PROS_CONFIG?: {
      wsUrl?: string;
    };
  }
}

export function resolveWebSocketUrl(): string {
  const params = new URLSearchParams(window.location.search);
  const queryUrl = params.get('server') ?? params.get('ws');
  if (queryUrl && (queryUrl.startsWith('ws://') || queryUrl.startsWith('wss://'))) {
    return queryUrl;
  }

  const cfgUrl = window.PROS_CONFIG?.wsUrl;
  if (typeof cfgUrl === 'string' && (cfgUrl.startsWith('ws://') || cfgUrl.startsWith('wss://'))) {
    return cfgUrl;
  }

  const relativeWs = new URL('./ws', window.location.href);
  relativeWs.protocol = relativeWs.protocol === 'https:' ? 'wss:' : 'ws:';
  return relativeWs.toString();
}

export class GameSocket {
  private ws: WebSocket | null = null;
  private reconnectTimer: number | null = null;
  private pingTimer: number | null = null;
  private attempt = 0;
  private disposed = false;

  public rttMs = 0;
  public connected = false;

  private readonly messageListeners = new Set<(msg: ServerMessage) => void>();
  private readonly statusListeners = new Set<(connected: boolean) => void>();

  public connect(): void {
    if (this.disposed) return;
    this.clearTimers();

    const url = resolveWebSocketUrl();
    const socket = new WebSocket(url);
    this.ws = socket;

    socket.addEventListener('open', () => {
      this.attempt = 0;
      this.connected = true;
      this.emitStatus(true);
      this.startPingLoop();
    });

    socket.addEventListener('message', (ev) => {
      if (typeof ev.data !== 'string') return;
      try {
        const parsed: unknown = JSON.parse(ev.data);
        const msg = parseServerMessage(parsed);
        if (!msg) return;
        if (msg.type === 'pong') {
          this.rttMs = Math.max(0, Math.round(performance.now() - msg.clientTimeMs));
        }
        for (const fn of this.messageListeners) {
          fn(msg);
        }
      } catch {
        // Ignore malformed packets
      }
    });

    socket.addEventListener('close', () => {
      this.connected = false;
      this.emitStatus(false);
      this.stopPingLoop();
      if (!this.disposed) {
        this.scheduleReconnect();
      }
    });

    socket.addEventListener('error', () => {
      socket.close();
    });
  }

  public send(msg: ClientMessage): void {
    if (!this.ws || this.ws.readyState !== WebSocket.OPEN) {
      return;
    }
    this.ws.send(JSON.stringify(msg));
  }

  public onMessage(listener: (msg: ServerMessage) => void): () => void {
    this.messageListeners.add(listener);
    return () => this.messageListeners.delete(listener);
  }

  public onStatus(listener: (connected: boolean) => void): () => void {
    this.statusListeners.add(listener);
    return () => this.statusListeners.delete(listener);
  }

  public dispose(): void {
    this.disposed = true;
    this.clearTimers();
    this.ws?.close();
    this.ws = null;
  }

  private emitStatus(connected: boolean): void {
    for (const fn of this.statusListeners) {
      fn(connected);
    }
  }

  private startPingLoop(): void {
    this.stopPingLoop();
    this.pingTimer = window.setInterval(() => {
      this.send({ type: 'ping', clientTimeMs: Math.round(performance.now()) });
    }, 2000);
  }

  private stopPingLoop(): void {
    if (this.pingTimer !== null) {
      window.clearInterval(this.pingTimer);
      this.pingTimer = null;
    }
  }

  private scheduleReconnect(): void {
    const delay = Math.min(4000, 400 * Math.pow(1.6, this.attempt++));
    this.reconnectTimer = window.setTimeout(() => this.connect(), delay);
  }

  private clearTimers(): void {
    this.stopPingLoop();
    if (this.reconnectTimer !== null) {
      window.clearTimeout(this.reconnectTimer);
      this.reconnectTimer = null;
    }
  }
}

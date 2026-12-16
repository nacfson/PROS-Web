import { SnapshotData, SnapshotItem, SnapshotPlatform, SnapshotPlayer } from '../protocol/types';

interface TimedFrame {
  receivedAtMs: number;
  snapshot: SnapshotData;
}

export class InterpolationBuffer {
  private readonly frames: TimedFrame[] = [];
  private readonly renderDelayMs = 45;

  public clear(): void {
    this.frames.length = 0;
  }

  public push(snapshot: SnapshotData, nowMs: number): void {
    this.frames.push({ receivedAtMs: nowMs, snapshot });
    while (this.frames.length > 6) {
      this.frames.shift();
    }
  }

  public getLatest(): SnapshotData | null {
    return this.frames[this.frames.length - 1]?.snapshot ?? null;
  }

  public sample(nowMs: number): SnapshotData | null {
    if (this.frames.length === 0) return null;
    if (this.frames.length === 1) return this.frames[0]!.snapshot;

    const targetTime = nowMs - this.renderDelayMs;
    let prev = this.frames[0]!;
    let next = this.frames[this.frames.length - 1]!;

    for (let i = 0; i < this.frames.length - 1; i++) {
      const a = this.frames[i]!;
      const b = this.frames[i + 1]!;
      if (targetTime >= a.receivedAtMs && targetTime <= b.receivedAtMs) {
        prev = a;
        next = b;
        break;
      }
    }

    if (targetTime >= next.receivedAtMs) {
      return next.snapshot;
    }
    if (targetTime <= prev.receivedAtMs) {
      return prev.snapshot;
    }

    const span = Math.max(1, next.receivedAtMs - prev.receivedAtMs);
    const t = Math.max(0, Math.min(1, (targetTime - prev.receivedAtMs) / span));

    const prevPlayers = new Map<string, SnapshotPlayer>();
    for (const p of prev.snapshot.players) prevPlayers.set(p.id, p);

    const players: SnapshotPlayer[] = next.snapshot.players.map((np) => {
      const pp = prevPlayers.get(np.id);
      if (!pp || Math.hypot(np.x - pp.x, np.y - pp.y) > 8 || np.lifeState !== pp.lifeState) {
        return np;
      }
      return {
        ...np,
        x: pp.x + (np.x - pp.x) * t,
        y: pp.y + (np.y - pp.y) * t,
      };
    });

    const prevPlats = new Map<number, SnapshotPlatform>();
    for (const pl of prev.snapshot.platforms) prevPlats.set(pl.id, pl);

    const platforms: SnapshotPlatform[] = next.snapshot.platforms.map((npl) => {
      const ppl = prevPlats.get(npl.id);
      if (!ppl) return npl;
      return {
        ...npl,
        x: ppl.x + (npl.x - ppl.x) * t,
        y: ppl.y + (npl.y - ppl.y) * t,
        rotation: ppl.rotation + (npl.rotation - ppl.rotation) * t,
      };
    });

    const prevItems = new Map<string, SnapshotItem>();
    for (const it of prev.snapshot.items) prevItems.set(it.id, it);

    const items: SnapshotItem[] = next.snapshot.items.map((nit) => {
      const pit = prevItems.get(nit.id);
      if (!pit || Math.hypot(nit.x - pit.x, nit.y - pit.y) > 6) return nit;
      return {
        ...nit,
        x: pit.x + (nit.x - pit.x) * t,
        y: pit.y + (nit.y - pit.y) * t,
      };
    });

    return {
      ...next.snapshot,
      players,
      platforms,
      items,
    };
  }
}

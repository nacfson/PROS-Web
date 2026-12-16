import { RoomMember, SnapshotPlayer, Vec2 } from '../protocol/types';
import { ParticleSystem } from './ParticleSystem';

export class CharacterRenderer {
  private readonly trailHistory = new Map<string, Vec2[]>();

  public clear(): void {
    this.trailHistory.clear();
  }

  public renderPlayers(
    ctx: CanvasRenderingContext2D,
    players: SnapshotPlayer[],
    membersById: Map<string, RoomMember>,
    localPlayerId: string | null,
    aimWorld: Vec2,
    timeSec: number,
    particles: ParticleSystem,
  ): void {
    for (const p of players) {
      if (p.lifeState === 'dead') {
        this.trailHistory.delete(p.id);
        continue;
      }

      const member = membersById.get(p.id);
      const color = member?.color ?? '#ff595e';
      const name = member?.nickName ?? p.id;
      const isLocal = p.id === localPlayerId;

      // Update dash / knockout trails
      const history = this.trailHistory.get(p.id) ?? [];
      if (p.isDashing || p.lifeState === 'knocked_out') {
        history.push({ x: p.x, y: p.y });
        if (history.length > 10) history.shift();
        this.trailHistory.set(p.id, history);
      } else if (history.length > 0) {
        history.shift();
        this.trailHistory.set(p.id, history);
      }

      if (p.lifeState === 'knocked_out' && Math.random() < 0.7) {
        particles.spawnBurst(p.x, p.y, 1, 1.5, '#cbd5e1', 0.28, 0.4, 2);
      }

      this.drawTrail(ctx, history, p.lifeState === 'knocked_out' ? '#94a3b8' : color);

      if (p.lifeState === 'spawning') {
        this.drawSpawningGhost(ctx, p, color, name, timeSec);
        continue;
      }

      this.drawFighter(ctx, p, color, name, isLocal, aimWorld, timeSec);
    }
  }

  private drawTrail(ctx: CanvasRenderingContext2D, history: Vec2[], color: string): void {
    if (history.length < 2) return;
    for (let i = 0; i < history.length; i++) {
      const pt = history[i]!;
      const t = (i + 1) / history.length;
      ctx.save();
      ctx.globalAlpha = t * 0.42;
      ctx.fillStyle = color;
      ctx.beginPath();
      ctx.arc(pt.x, pt.y, 0.35 + t * 0.45, 0, Math.PI * 2);
      ctx.fill();
      ctx.restore();
    }
  }

  private drawSpawningGhost(
    ctx: CanvasRenderingContext2D,
    p: SnapshotPlayer,
    color: string,
    name: string,
    timeSec: number,
  ): void {
    const bob = Math.sin(timeSec * 5) * 0.25;
    const alpha = 0.28 + (Math.sin(timeSec * 8) + 1) * 0.25;
    ctx.save();
    ctx.translate(p.x, p.y + bob);
    ctx.globalAlpha = alpha;
    ctx.strokeStyle = color;
    ctx.lineWidth = 0.1;
    ctx.setLineDash([0.22, 0.18]);
    ctx.beginPath();
    ctx.arc(0, 0, 0.92, 0, Math.PI * 2);
    ctx.stroke();
    ctx.setLineDash([]);

    ctx.fillStyle = color;
    ctx.beginPath();
    ctx.arc(0, 0, 0.72, 0, Math.PI * 2);
    ctx.fill();
    ctx.restore();

    this.drawNameTag(ctx, p.x, p.y + bob + 1.35, name, color, false);
  }

  private drawFighter(
    ctx: CanvasRenderingContext2D,
    p: SnapshotPlayer,
    color: string,
    name: string,
    isLocal: boolean,
    aimWorld: Vec2,
    timeSec: number,
  ): void {
    const hasBuff = (t: string) => p.buffs.some((b) => b.type === t);

    // Local player dash aim reticle & range indicator when airborne with dash available
    if (isLocal && p.lifeState === 'alive' && !p.isGrounded && p.airDashesLeft > 0 && !p.isDashing) {
      const dx = aimWorld.x - p.x;
      const dy = aimWorld.y - p.y;
      const angle = Math.atan2(dy, dx);
      const hitRadius = hasBuff('range_up') ? 2.55 : 1.32;

      ctx.save();
      ctx.translate(p.x, p.y);
      ctx.strokeStyle = 'rgba(255, 255, 255, 0.28)';
      ctx.lineWidth = 0.06;
      ctx.setLineDash([0.25, 0.25]);
      ctx.beginPath();
      ctx.arc(0, 0, hitRadius, 0, Math.PI * 2);
      ctx.stroke();
      ctx.setLineDash([]);

      ctx.rotate(angle);
      ctx.strokeStyle = 'rgba(255, 255, 255, 0.75)';
      ctx.lineWidth = 0.08;
      ctx.beginPath();
      ctx.moveTo(1.1, 0);
      ctx.lineTo(2.3, 0);
      ctx.moveTo(1.95, 0.28);
      ctx.lineTo(2.3, 0);
      ctx.lineTo(1.95, -0.28);
      ctx.stroke();
      ctx.restore();
    }

    ctx.save();
    ctx.translate(p.x, p.y);

    // Active buff rings
    if (hasBuff('invincible')) {
      ctx.save();
      ctx.strokeStyle = '#ffd166';
      ctx.lineWidth = 0.12;
      ctx.globalAlpha = 0.65 + Math.sin(timeSec * 12) * 0.25;
      ctx.beginPath();
      ctx.arc(0, 0, 1.18, 0, Math.PI * 2);
      ctx.stroke();
      ctx.restore();
    }

    if (hasBuff('dashing')) {
      ctx.save();
      ctx.strokeStyle = '#ff6b35';
      ctx.lineWidth = 0.1;
      ctx.beginPath();
      ctx.arc(0, 0, 1.05 + Math.sin(timeSec * 16) * 0.08, 0, Math.PI * 2);
      ctx.stroke();
      ctx.restore();
    }

    if (hasBuff('range_up')) {
      ctx.save();
      ctx.strokeStyle = '#38bdf8';
      ctx.lineWidth = 0.07;
      ctx.setLineDash([0.3, 0.2]);
      ctx.beginPath();
      ctx.arc(0, 0, 1.45, 0, Math.PI * 2);
      ctx.stroke();
      ctx.restore();
    }

    // Rotate fighter cleanly on dash or knock-out tumble
    if (p.lifeState === 'knocked_out') {
      ctx.rotate(timeSec * 14);
    } else if (p.isDashing) {
      const dashAngle = Math.atan2(p.aimY, p.aimX);
      ctx.rotate(dashAngle - Math.PI * 0.5);
      ctx.scale(0.88, 1.22);
    } else if (p.isWallSliding) {
      ctx.rotate(p.facing * -0.15);
    }

    // Articulated PROS legs
    const speed = Math.abs(p.vx);
    const walkPhase = speed > 0.5 && p.isGrounded ? Math.sin(timeSec * 18) * 0.25 : 0;
    const legSpread = p.isGrounded ? 0.28 : 0.22;
    const legDrop = p.isGrounded ? -0.78 : -0.62;

    ctx.strokeStyle = '#0f172a';
    ctx.lineWidth = 0.22;
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(-0.22, -0.32);
    ctx.lineTo(-legSpread + walkPhase, legDrop);
    ctx.moveTo(0.22, -0.32);
    ctx.lineTo(legSpread - walkPhase, legDrop);
    ctx.stroke();

    ctx.strokeStyle = color;
    ctx.lineWidth = 0.13;
    ctx.beginPath();
    ctx.moveTo(-0.22, -0.32);
    ctx.lineTo(-legSpread + walkPhase, legDrop);
    ctx.moveTo(0.22, -0.32);
    ctx.lineTo(legSpread - walkPhase, legDrop);
    ctx.stroke();

    // Heavy buff armor ring vs standard body
    ctx.fillStyle = color;
    ctx.strokeStyle = hasBuff('heavy') ? '#cbd5e1' : '#0f172a';
    ctx.lineWidth = hasBuff('heavy') ? 0.16 : 0.09;
    ctx.beginPath();
    ctx.arc(0, 0.06, 0.66, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();

    // Expressive tracking eyes (EyeTracking.cs!)
    const lookX = Math.max(-1, Math.min(1, p.aimX)) * 0.09;
    const lookY = Math.max(-1, Math.min(1, p.aimY)) * 0.09;
    for (const ex of [-0.22, 0.22]) {
      ctx.fillStyle = '#ffffff';
      ctx.beginPath();
      ctx.arc(ex + lookX * 0.5, 0.16 + lookY * 0.5, 0.17, 0, Math.PI * 2);
      ctx.fill();

      ctx.fillStyle = '#0f172a';
      ctx.beginPath();
      ctx.arc(ex + lookX * 1.15, 0.16 + lookY * 1.15, 0.085, 0, Math.PI * 2);
      ctx.fill();
    }

    // Parry shield aura
    if (p.isDefending) {
      ctx.save();
      ctx.strokeStyle = '#2dd4bf';
      ctx.fillStyle = 'rgba(45, 212, 191, 0.22)';
      ctx.lineWidth = 0.14;
      ctx.beginPath();
      ctx.arc(0, 0, 1.12, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();
      ctx.restore();
    }

    ctx.restore();

    // Local player crown/marker & dash/defend mini indicators above name
    this.drawNameTag(ctx, p.x, p.y + 1.32, name, color, isLocal);

    if (isLocal && p.lifeState === 'alive') {
      // Air dash pips under player
      for (let i = 0; i < (hasBuff('double_dash') ? 2 : 1); i++) {
        const pipX = p.x + (i - (hasBuff('double_dash') ? 0.5 : 0)) * 0.42;
        ctx.fillStyle = i < p.airDashesLeft ? '#38bdf8' : 'rgba(148,163,184,0.35)';
        ctx.beginPath();
        ctx.arc(pipX, p.y - 1.12, 0.12, 0, Math.PI * 2);
        ctx.fill();
      }
      if (p.defendCooldown > 0) {
        const ratio = Math.max(0, Math.min(1, 1 - p.defendCooldown / 2.0));
        ctx.strokeStyle = '#2dd4bf';
        ctx.lineWidth = 0.08;
        ctx.beginPath();
        ctx.arc(p.x, p.y - 1.12, 0.24, Math.PI * 0.5, Math.PI * 0.5 + Math.PI * 2 * ratio);
        ctx.stroke();
      }
    }
  }

  private drawNameTag(
    ctx: CanvasRenderingContext2D,
    wx: number,
    wy: number,
    name: string,
    color: string,
    isLocal: boolean,
  ): void {
    ctx.save();
    ctx.translate(wx, wy);
    ctx.scale(1, -1); // Flip text upright inside Y-up world transform
    ctx.font = 'bold 0.62px system-ui, -apple-system, sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    const label = isLocal ? `▼ ${name}` : name;
    ctx.fillStyle = 'rgba(15, 23, 42, 0.78)';
    const metrics = ctx.measureText(label);
    const padX = 0.24;
    const boxW = metrics.width + padX * 2;
    ctx.fillRect(-boxW * 0.5, -0.4, boxW, 0.8);
    ctx.fillStyle = isLocal ? '#ffffff' : color;
    ctx.fillText(label, 0, 0);
    ctx.restore();
  }
}

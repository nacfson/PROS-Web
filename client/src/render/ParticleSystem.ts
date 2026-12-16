import { GameEvent } from '../protocol/types';

interface Particle {
  x: number;
  y: number;
  vx: number;
  vy: number;
  life: number;
  maxLife: number;
  size: number;
  color: string;
  gravity: number;
}

export class ParticleSystem {
  private readonly particles: Particle[] = [];
  private readonly maxParticles = 350;

  public clear(): void {
    this.particles.length = 0;
  }

  public spawnBurst(
    x: number,
    y: number,
    count: number,
    speed: number,
    color: string,
    size = 0.25,
    life = 0.45,
    gravity = -8,
  ): void {
    for (let i = 0; i < count; i++) {
      if (this.particles.length >= this.maxParticles) {
        this.particles.shift();
      }
      const angle = Math.random() * Math.PI * 2;
      const spd = speed * (0.35 + Math.random() * 0.75);
      this.particles.push({
        x,
        y,
        vx: Math.cos(angle) * spd,
        vy: Math.sin(angle) * spd,
        life,
        maxLife: life,
        size: size * (0.7 + Math.random() * 0.6),
        color,
        gravity,
      });
    }
  }

  public emitFromEvent(ev: GameEvent, playerColor?: string): void {
    const color = playerColor ?? '#ffffff';
    switch (ev.type) {
      case 'jump':
      case 'land':
        this.spawnBurst(ev.x, ev.y - 0.6, 8, 4.5, '#d9e2ec', 0.2, 0.35, -6);
        break;
      case 'dash':
        this.spawnBurst(ev.x, ev.y, 12, 7.0, color, 0.24, 0.35, 0);
        break;
      case 'defend':
        this.spawnBurst(ev.x, ev.y, 10, 5.0, '#72efdd', 0.22, 0.35, 0);
        break;
      case 'parry':
        this.spawnBurst(ev.x, ev.y, 24, 14.0, '#72efdd', 0.32, 0.55, -2);
        this.spawnBurst(ev.x, ev.y, 14, 10.0, '#ffffff', 0.24, 0.4, 0);
        break;
      case 'clash':
        this.spawnBurst(ev.x, ev.y, 20, 12.0, '#ffca3a', 0.3, 0.5, -2);
        break;
      case 'otc':
        this.spawnBurst(ev.x, ev.y, 26, 15.0, '#ff595e', 0.36, 0.65, -4);
        this.spawnBurst(ev.x, ev.y, 16, 9.0, '#ffca3a', 0.25, 0.45, -2);
        break;
      case 'death':
        this.spawnBurst(ev.x, ev.y, 32, 18.0, color, 0.42, 0.75, -6);
        break;
      case 'item_hit':
        this.spawnBurst(ev.x, ev.y, 8, 6.0, '#ffffff', 0.2, 0.3, 0);
        break;
      case 'item_take':
        this.spawnBurst(ev.x, ev.y, 22, 11.0, '#ffca3a', 0.3, 0.55, -2);
        break;
      case 'spawn':
        this.spawnBurst(ev.x, ev.y, 14, 6.5, color, 0.24, 0.4, 0);
        break;
      default:
        break;
    }
  }

  public step(dt: number): void {
    for (let i = this.particles.length - 1; i >= 0; i--) {
      const p = this.particles[i]!;
      p.life -= dt;
      if (p.life <= 0) {
        this.particles.splice(i, 1);
        continue;
      }
      p.vy += p.gravity * dt;
      p.x += p.vx * dt;
      p.y += p.vy * dt;
    }
  }

  public render(ctx: CanvasRenderingContext2D): void {
    for (const p of this.particles) {
      const alpha = Math.max(0, p.life / p.maxLife);
      ctx.save();
      ctx.globalAlpha = alpha;
      ctx.fillStyle = p.color;
      ctx.beginPath();
      ctx.arc(p.x, p.y, p.size * (0.4 + alpha * 0.6), 0, Math.PI * 2);
      ctx.fill();
      ctx.restore();
    }
  }
}

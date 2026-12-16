import {
  BuffType,
  MapDefinition,
  PlatformDef,
  RoomMember,
  SnapshotData,
  SnapshotItem,
  SnapshotOccupation,
  SnapshotPlatform,
  SnapshotTrain,
  SnapshotWind,
} from '../protocol/types';

export class ArenaRenderer {
  private readonly images = new Map<string, HTMLImageElement>();

  public constructor() {
    this.preload('invincible', './assets/icons/InvincibleItem.png');
    this.preload('dashing', './assets/icons/Dashing.png');
    this.preload('range_up', './assets/icons/RangeUpItem.png');
    this.preload('heavy', './assets/icons/HeavyItem.png');
    this.preload('double_dash', './assets/icons/DoubleItem.png');
    this.preload('obstacle', './assets/icons/ObstacleEdge.png');
  }

  private preload(key: string, src: string): void {
    const img = new Image();
    img.src = src;
    this.images.set(key, img);
  }

  public renderBackground(ctx: CanvasRenderingContext2D, map: MapDefinition, width: number, height: number): void {
    const grad = ctx.createLinearGradient(0, 0, 0, height);
    grad.addColorStop(0, '#0b1021');
    grad.addColorStop(0.55, '#11182d');
    grad.addColorStop(1, '#1a1029');
    ctx.fillStyle = grad;
    ctx.fillRect(0, 0, width, height);
    void map;
  }

  public renderWorldBackdrop(ctx: CanvasRenderingContext2D, map: MapDefinition): void {
    // Subtle coordinate grid inside arena bounds
    const b = map.bounds;
    ctx.save();
    ctx.strokeStyle = 'rgba(148, 163, 184, 0.06)';
    ctx.lineWidth = 0.05;
    for (let x = Math.floor(b.minX); x <= Math.ceil(b.maxX); x += 4) {
      ctx.beginPath();
      ctx.moveTo(x, b.minY);
      ctx.lineTo(x, b.maxY);
      ctx.stroke();
    }
    for (let y = Math.floor(b.minY); y <= Math.ceil(b.maxY); y += 4) {
      ctx.beginPath();
      ctx.moveTo(b.minX, y);
      ctx.lineTo(b.maxX, y);
      ctx.stroke();
    }

    // Danger boundary ring
    ctx.strokeStyle = 'rgba(244, 63, 94, 0.24)';
    ctx.lineWidth = 0.14;
    ctx.setLineDash([0.6, 0.6]);
    ctx.strokeRect(b.minX - 1.5, b.minY - 1.5, b.maxX - b.minX + 3, b.maxY - b.minY + 3);
    ctx.restore();
  }

  public renderPlatforms(
    ctx: CanvasRenderingContext2D,
    map: MapDefinition,
    snapshot: SnapshotData | null,
    timeSec: number,
  ): void {
    const dynamicMap = new Map<number, SnapshotPlatform>();
    if (snapshot) {
      for (const sp of snapshot.platforms) {
        dynamicMap.set(sp.id, sp);
      }
    }

    for (const def of map.platforms) {
      const dyn = dynamicMap.get(def.id);
      const x = dyn?.x ?? def.x;
      const y = dyn?.y ?? def.y;
      const rot = dyn?.rotation ?? def.rotation;

      if (def.kind === 'moving_box' || def.kind === 'moving_circle') {
        this.drawMovementRail(ctx, def);
      }

      if (def.kind === 'obstacle') {
        this.drawObstacle(ctx, x, y, def.radius, rot);
      } else if (def.kind === 'circle' || def.kind === 'moving_circle') {
        this.drawCirclePlatform(ctx, x, y, def.radius, def.color, def.alpha);
      } else if (def.kind === 'passable_wall') {
        this.drawPassableWall(ctx, x, y, def.width, def.height, rot, def.color);
      } else {
        this.drawBoxPlatform(ctx, x, y, def.width, def.height, rot, def.color, def.alpha, def.kind === 'wall');
      }
    }
    void timeSec;
  }

  private drawMovementRail(ctx: CanvasRenderingContext2D, def: PlatformDef): void {
    const half = def.moveDistance * 0.5;
    if (half <= 0.1) return;
    ctx.save();
    ctx.strokeStyle = 'rgba(255, 255, 255, 0.18)';
    ctx.lineWidth = 0.1;
    ctx.setLineDash([0.35, 0.35]);
    ctx.beginPath();
    if (def.moveAxis === 'x') {
      ctx.moveTo(def.x - half, def.y);
      ctx.lineTo(def.x + half, def.y);
    } else {
      ctx.moveTo(def.x, def.y - half);
      ctx.lineTo(def.x, def.y + half);
    }
    ctx.stroke();
    ctx.restore();
  }

  private drawBoxPlatform(
    ctx: CanvasRenderingContext2D,
    x: number,
    y: number,
    w: number,
    h: number,
    rot: number,
    color: string,
    alpha: number,
    isWall: boolean,
  ): void {
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(rot);
    ctx.globalAlpha = alpha;
    ctx.fillStyle = color;
    ctx.fillRect(-w * 0.5, -h * 0.5, w, h);

    ctx.strokeStyle = isWall ? 'rgba(255,255,255,0.4)' : 'rgba(255,255,255,0.28)';
    ctx.lineWidth = 0.08;
    ctx.strokeRect(-w * 0.5, -h * 0.5, w, h);
    ctx.restore();
  }

  private drawPassableWall(
    ctx: CanvasRenderingContext2D,
    x: number,
    y: number,
    w: number,
    h: number,
    rot: number,
    color: string,
  ): void {
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(rot);
    ctx.globalAlpha = 0.36;
    ctx.fillStyle = color;
    ctx.fillRect(-w * 0.5, -h * 0.5, w, h);

    ctx.globalAlpha = 0.72;
    ctx.strokeStyle = '#94a3b8';
    ctx.lineWidth = 0.07;
    ctx.setLineDash([0.25, 0.25]);
    ctx.strokeRect(-w * 0.5, -h * 0.5, w, h);
    ctx.restore();
  }

  private drawCirclePlatform(
    ctx: CanvasRenderingContext2D,
    x: number,
    y: number,
    radius: number,
    color: string,
    alpha: number,
  ): void {
    ctx.save();
    ctx.globalAlpha = alpha;
    ctx.fillStyle = color;
    ctx.beginPath();
    ctx.arc(x, y, radius, 0, Math.PI * 2);
    ctx.fill();
    ctx.strokeStyle = 'rgba(255,255,255,0.32)';
    ctx.lineWidth = 0.09;
    ctx.stroke();
    ctx.restore();
  }

  private drawObstacle(ctx: CanvasRenderingContext2D, x: number, y: number, radius: number, rot: number): void {
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(rot);

    const img = this.images.get('obstacle');
    if (img && img.complete && img.naturalWidth > 0) {
      const size = radius * 2.15;
      ctx.drawImage(img, -size * 0.5, -size * 0.5, size, size);
    } else {
      // Procedural sawblade fallback
      ctx.fillStyle = '#ba0000';
      ctx.beginPath();
      const teeth = 12;
      for (let i = 0; i < teeth * 2; i++) {
        const a = (i * Math.PI) / teeth;
        const r = i % 2 === 0 ? radius : radius * 0.75;
        if (i === 0) ctx.moveTo(Math.cos(a) * r, Math.sin(a) * r);
        else ctx.lineTo(Math.cos(a) * r, Math.sin(a) * r);
      }
      ctx.closePath();
      ctx.fill();
    }

    ctx.strokeStyle = 'rgba(255, 89, 94, 0.65)';
    ctx.lineWidth = 0.08;
    ctx.beginPath();
    ctx.arc(0, 0, radius, 0, Math.PI * 2);
    ctx.stroke();
    ctx.restore();
  }

  public renderOccupationZone(
    ctx: CanvasRenderingContext2D,
    occ: SnapshotOccupation | null,
    membersById: Map<string, RoomMember>,
  ): void {
    if (!occ) return;

    const ownerColor = occ.ownerId ? (membersById.get(occ.ownerId)?.color ?? '#38bdf8') : '#94a3b8';

    ctx.save();
    ctx.translate(occ.x, occ.y);

    // Base capture ring
    ctx.fillStyle = occ.contested ? 'rgba(251, 191, 36, 0.16)' : 'rgba(56, 189, 248, 0.1)';
    ctx.beginPath();
    ctx.arc(0, 0, occ.radius, 0, Math.PI * 2);
    ctx.fill();

    // Radial progress pie fill
    if (occ.progress > 0) {
      ctx.fillStyle = ownerColor;
      ctx.globalAlpha = 0.28;
      ctx.beginPath();
      ctx.moveTo(0, 0);
      ctx.arc(0, 0, occ.radius, Math.PI * 0.5, Math.PI * 0.5 - Math.PI * 2 * occ.progress, true);
      ctx.closePath();
      ctx.fill();
      ctx.globalAlpha = 1;
    }

    ctx.strokeStyle = occ.contested ? '#fbbf24' : ownerColor;
    ctx.lineWidth = 0.14;
    ctx.setLineDash([0.45, 0.25]);
    ctx.beginPath();
    ctx.arc(0, 0, occ.radius, 0, Math.PI * 2);
    ctx.stroke();
    ctx.setLineDash([]);

    // Upright percentage label
    ctx.scale(1, -1);
    ctx.font = 'bold 1.15px system-ui, -apple-system, sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillStyle = occ.contested ? '#fbbf24' : '#ffffff';
    ctx.fillText(occ.contested ? 'CONTESTED' : `${Math.round(occ.progress * 100)}%`, 0, 0);
    ctx.restore();
  }

  public renderItems(ctx: CanvasRenderingContext2D, items: SnapshotItem[], timeSec: number): void {
    const colorMap: Record<BuffType, string> = {
      invincible: '#ffd166',
      dashing: '#ff6b35',
      range_up: '#38bdf8',
      heavy: '#cbd5e1',
      double_dash: '#a78bfa',
    };

    for (const item of items) {
      const color = colorMap[item.buffType];
      const pulse = 1 + Math.sin(timeSec * 6) * 0.08;

      ctx.save();
      ctx.translate(item.x, item.y);

      ctx.fillStyle = 'rgba(15, 23, 42, 0.85)';
      ctx.strokeStyle = color;
      ctx.lineWidth = 0.12;
      ctx.beginPath();
      ctx.arc(0, 0, 0.92 * pulse, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();

      const img = this.images.get(item.buffType);
      if (img && img.complete && img.naturalWidth > 0) {
        ctx.save();
        ctx.scale(1, -1);
        ctx.drawImage(img, -0.62, -0.62, 1.24, 1.24);
        ctx.restore();
      }

      // Hit pips below item
      for (let i = 0; i < item.requiredHits; i++) {
        const px = (i - (item.requiredHits - 1) * 0.5) * 0.36;
        ctx.fillStyle = i < item.hits ? '#ff595e' : color;
        ctx.beginPath();
        ctx.arc(px, -1.2, 0.11, 0, Math.PI * 2);
        ctx.fill();
      }

      ctx.restore();
    }
  }

  public renderEventsOverlay(
    ctx: CanvasRenderingContext2D,
    map: MapDefinition,
    wind: SnapshotWind,
    train: SnapshotTrain,
    timeSec: number,
  ): void {
    // Wind streaks
    if (wind.active) {
      ctx.save();
      ctx.strokeStyle = 'rgba(186, 230, 253, 0.35)';
      ctx.lineWidth = 0.09;
      const span = map.bounds.maxX - map.bounds.minX + 12;
      for (let i = 0; i < 16; i++) {
        const y = map.bounds.minY + ((i * 2.7 + 1.1) % (map.bounds.maxY - map.bounds.minY));
        const rawX = ((timeSec * 36 * wind.direction + i * 7.3) % span + span) % span;
        const x = map.bounds.minX - 6 + rawX;
        ctx.beginPath();
        ctx.moveTo(x, y);
        ctx.lineTo(x + wind.direction * 3.8, y);
        ctx.stroke();
      }
      ctx.restore();
    }

    // Train warning track & express train
    if (train.phase === 'warning') {
      const flash = (Math.sin(timeSec * 18) + 1) * 0.5;
      ctx.save();
      ctx.fillStyle = `rgba(239, 68, 68, ${0.12 + flash * 0.25})`;
      ctx.fillRect(-45, train.y - 1.6, 90, 3.2);
      ctx.strokeStyle = `rgba(248, 113, 113, ${0.4 + flash * 0.5})`;
      ctx.lineWidth = 0.12;
      ctx.setLineDash([0.8, 0.6]);
      ctx.strokeRect(-45, train.y - 1.6, 90, 3.2);
      ctx.setLineDash([]);

      ctx.translate(0, train.y);
      ctx.scale(1, -1);
      ctx.font = 'bold 1.1px system-ui, -apple-system, sans-serif';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillStyle = '#fecaca';
      const arrow = train.direction > 0 ? '>>>' : '<<<';
      ctx.fillText(`! EXPRESS TRAIN ${arrow} !`, 0, 0);
      ctx.restore();
    } else if (train.phase === 'moving') {
      ctx.save();
      ctx.translate(train.x, train.y);
      ctx.fillStyle = '#e11d48';
      ctx.strokeStyle = '#fda4af';
      ctx.lineWidth = 0.16;
      ctx.fillRect(-5, -1.6, 10, 3.2);
      ctx.strokeRect(-5, -1.6, 10, 3.2);

      // Windows + headlight
      ctx.fillStyle = '#fef08a';
      for (const wx of [-3.2, -1.4, 0.4, 2.2]) {
        ctx.fillRect(wx, -0.4, 1.1, 1.1);
      }
      const headX = train.direction > 0 ? 5 : -5;
      ctx.fillStyle = 'rgba(254, 240, 138, 0.35)';
      ctx.beginPath();
      ctx.moveTo(headX, 0.8);
      ctx.lineTo(headX + train.direction * 9, 2.2);
      ctx.lineTo(headX + train.direction * 9, -2.2);
      ctx.lineTo(headX, -0.8);
      ctx.closePath();
      ctx.fill();
      ctx.restore();
    }
  }
}

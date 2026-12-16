import { MapBounds, Vec2 } from '../protocol/types';

export class Camera {
  private viewWidth = 1280;
  private viewHeight = 720;
  private centerX = 0;
  private centerY = 0;
  private scale = 20;

  private shakeMagnitude = 0;
  private shakeX = 0;
  private shakeY = 0;

  public resize(width: number, height: number): void {
    this.viewWidth = Math.max(1, width);
    this.viewHeight = Math.max(1, height);
  }

  public fitBounds(bounds: MapBounds): void {
    const spanX = Math.max(44, bounds.maxX - bounds.minX + 6);
    const spanY = Math.max(26, bounds.maxY - bounds.minY + 6);
    this.centerX = (bounds.minX + bounds.maxX) * 0.5;
    this.centerY = (bounds.minY + bounds.maxY) * 0.5;

    const scaleX = this.viewWidth / spanX;
    const scaleY = this.viewHeight / spanY;
    this.scale = Math.min(scaleX, scaleY);
  }

  public addShake(amount: number): void {
    this.shakeMagnitude = Math.min(1.6, Math.max(this.shakeMagnitude, amount));
  }

  public stepShake(dt: number): void {
    if (this.shakeMagnitude > 0.01) {
      this.shakeX = (Math.random() * 2 - 1) * this.shakeMagnitude;
      this.shakeY = (Math.random() * 2 - 1) * this.shakeMagnitude;
      this.shakeMagnitude *= Math.pow(0.02, dt);
    } else {
      this.shakeMagnitude = 0;
      this.shakeX = 0;
      this.shakeY = 0;
    }
  }

  public get pixelsPerUnit(): number {
    return this.scale;
  }

  public worldToScreen(wx: number, wy: number): Vec2 {
    return {
      x: this.viewWidth * 0.5 + (wx - this.centerX + this.shakeX) * this.scale,
      y: this.viewHeight * 0.5 - (wy - this.centerY + this.shakeY) * this.scale,
    };
  }

  public screenToWorld(sx: number, sy: number): Vec2 {
    return {
      x: (sx - this.viewWidth * 0.5) / this.scale + this.centerX,
      y: (this.viewHeight * 0.5 - sy) / this.scale + this.centerY,
    };
  }

  public applyTransform(ctx: CanvasRenderingContext2D): void {
    ctx.translate(this.viewWidth * 0.5, this.viewHeight * 0.5);
    ctx.scale(this.scale, -this.scale);
    ctx.translate(-this.centerX + this.shakeX, -this.centerY + this.shakeY);
  }
}

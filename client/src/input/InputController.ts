import { GameSocket } from '../net/GameSocket';
import { Camera } from '../render/Camera';
import { Vec2 } from '../protocol/types';

export class InputController {
  private readonly keysDown = new Set<string>();
  private mouseScreen: Vec2 = { x: 0, y: 0 };
  private hasMouseMoved = false;

  private pendingJump = false;
  private pendingDash = false;
  private pendingDefend = false;
  private seq = 0;
  private lastSentMoveX = 0;
  private lastSendAt = 0;
  private enabled = false;

  public localWorldPos: Vec2 = { x: 0, y: 0 };

  public constructor(
    private readonly canvas: HTMLCanvasElement,
    private readonly camera: Camera,
    private readonly socket: GameSocket,
  ) {
    window.addEventListener('keydown', this.onKeyDown);
    window.addEventListener('keyup', this.onKeyUp);
    window.addEventListener('blur', this.onBlur);
    canvas.addEventListener('mousemove', this.onMouseMove);
    canvas.addEventListener('mousedown', this.onMouseDown);
    canvas.addEventListener('contextmenu', this.onContextMenu);
  }

  public setEnabled(value: boolean): void {
    this.enabled = value;
    if (!value) {
      this.pendingJump = false;
      this.pendingDash = false;
      this.pendingDefend = false;
      this.keysDown.clear();
    }
  }

  public tickSend(nowMs: number): void {
    if (!this.enabled) return;

    const moveX = this.computeMoveX();
    const hasEdge = this.pendingJump || this.pendingDash || this.pendingDefend;
    const moveChanged = Math.abs(moveX - this.lastSentMoveX) > 0.01;
    const dueKeepalive = nowMs - this.lastSendAt >= 33;

    if (!hasEdge && !moveChanged && !dueKeepalive) {
      return;
    }

    const aim = this.computeAimVector();
    this.socket.send({
      type: 'input',
      seq: ++this.seq,
      moveX,
      jump: this.pendingJump,
      dash: this.pendingDash,
      defend: this.pendingDefend,
      aimX: aim.x,
      aimY: aim.y,
    });

    this.pendingJump = false;
    this.pendingDash = false;
    this.pendingDefend = false;
    this.lastSentMoveX = moveX;
    this.lastSendAt = nowMs;
  }

  public getAimWorld(): Vec2 {
    if (!this.hasMouseMoved) {
      return { x: this.localWorldPos.x + 4, y: this.localWorldPos.y };
    }
    return this.camera.screenToWorld(this.mouseScreen.x, this.mouseScreen.y);
  }

  private computeAimVector(): Vec2 {
    if (!this.hasMouseMoved) {
      const mx = this.computeMoveX();
      return mx !== 0 ? { x: mx, y: 0.2 } : { x: 1, y: 0.2 };
    }
    const worldMouse = this.camera.screenToWorld(this.mouseScreen.x, this.mouseScreen.y);
    const dx = worldMouse.x - this.localWorldPos.x;
    const dy = worldMouse.y - this.localWorldPos.y;
    const len = Math.hypot(dx, dy);
    if (len < 1e-4) return { x: 1, y: 0 };
    return { x: dx / len, y: dy / len };
  }

  private computeMoveX(): number {
    const left = this.keysDown.has('KeyA') || this.keysDown.has('ArrowLeft');
    const right = this.keysDown.has('KeyD') || this.keysDown.has('ArrowRight');
    if (left === right) return 0;
    return right ? 1 : -1;
  }

  private readonly onKeyDown = (e: KeyboardEvent): void => {
    const activeTag = document.activeElement?.tagName;
    if (activeTag === 'INPUT' || activeTag === 'TEXTAREA') {
      return;
    }

    // Prevent Space / Arrow keys from scrolling an outer host page or iframe
    if (e.code === 'Space' || e.code === 'ArrowUp' || e.code === 'ArrowDown' || e.code === 'ArrowLeft' || e.code === 'ArrowRight') {
      e.preventDefault();
    }

    if (!this.enabled) return;

    if (!e.repeat) {
      if (e.code === 'Space' || e.code === 'KeyW' || e.code === 'ArrowUp') {
        this.pendingJump = true;
      } else if (e.code === 'ShiftLeft' || e.code === 'ShiftRight') {
        this.pendingDash = true;
      } else if (e.code === 'KeyF') {
        this.pendingDefend = true;
      }
    }

    this.keysDown.add(e.code);
  };

  private readonly onKeyUp = (e: KeyboardEvent): void => {
    this.keysDown.delete(e.code);
  };

  private readonly onBlur = (): void => {
    this.keysDown.clear();
  };

  private readonly onMouseMove = (e: MouseEvent): void => {
    const rect = this.canvas.getBoundingClientRect();
    this.mouseScreen = { x: e.clientX - rect.left, y: e.clientY - rect.top };
    this.hasMouseMoved = true;
  };

  private readonly onMouseDown = (e: MouseEvent): void => {
    this.canvas.focus();
    const rect = this.canvas.getBoundingClientRect();
    this.mouseScreen = { x: e.clientX - rect.left, y: e.clientY - rect.top };
    this.hasMouseMoved = true;

    if (!this.enabled) return;
    if (e.button === 0) {
      this.pendingDash = true;
    } else if (e.button === 2) {
      this.pendingDefend = true;
    }
  };

  private readonly onContextMenu = (e: MouseEvent): void => {
    if (this.enabled) {
      e.preventDefault();
    }
  };

  public dispose(): void {
    window.removeEventListener('keydown', this.onKeyDown);
    window.removeEventListener('keyup', this.onKeyUp);
    window.removeEventListener('blur', this.onBlur);
    this.canvas.removeEventListener('mousemove', this.onMouseMove);
    this.canvas.removeEventListener('mousedown', this.onMouseDown);
    this.canvas.removeEventListener('contextmenu', this.onContextMenu);
  }
}

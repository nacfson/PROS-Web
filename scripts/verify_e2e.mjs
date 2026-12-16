#!/usr/bin/env node
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const PORT = 5055;
const CDP_PORT = 9229;
const BASE_URL = `http://127.0.0.1:${PORT}`;
const WS_URL = `ws://127.0.0.1:${PORT}/ws`;
const DOTNET_BIN = path.join(os.homedir(), '.dotnet', 'dotnet');
const CHROME_BIN = '/usr/bin/google-chrome';

function sleep(ms) {
  return new Promise((r) => setTimeout(r, ms));
}

async function waitForHealth(timeoutMs = 20000) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    try {
      const res = await fetch(`${BASE_URL}/api/health`);
      if (res.ok) return await res.json();
    } catch {
      // retry
    }
    await sleep(250);
  }
  throw new Error('Timed out waiting for .NET server health check.');
}

class CdpClient {
  constructor(wsUrl) {
    this.ws = new WebSocket(wsUrl);
    this.nextId = 1;
    this.pending = new Map();
    this.events = [];
  }

  async connect() {
    await new Promise((resolve, reject) => {
      this.ws.addEventListener('open', resolve, { once: true });
      this.ws.addEventListener('error', reject, { once: true });
    });
    this.ws.addEventListener('message', (ev) => {
      const msg = JSON.parse(String(ev.data));
      if (msg.id !== undefined && this.pending.has(msg.id)) {
        const { resolve, reject } = this.pending.get(msg.id);
        this.pending.delete(msg.id);
        if (msg.error) reject(new Error(JSON.stringify(msg.error)));
        else resolve(msg.result);
      } else if (msg.method) {
        this.events.push(msg);
      }
    });
  }

  call(method, params = {}) {
    const id = this.nextId++;
    return new Promise((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.ws.send(JSON.stringify({ id, method, params }));
    });
  }

  async evalJs(expression) {
    const res = await this.call('Runtime.evaluate', {
      expression,
      returnByValue: true,
      awaitPromise: true,
    });
    if (res.exceptionDetails) {
      throw new Error(`JS exception: ${JSON.stringify(res.exceptionDetails)}`);
    }
    return res.result?.value;
  }

  close() {
    this.ws.close();
  }
}

async function connectWsClient() {
  const ws = new WebSocket(WS_URL);
  const queue = [];
  ws.addEventListener('message', (ev) => {
    queue.push(JSON.parse(String(ev.data)));
  });
  await new Promise((resolve, reject) => {
    ws.addEventListener('open', resolve, { once: true });
    ws.addEventListener('error', reject, { once: true });
  });
  const waitFor = async (predicate, timeoutMs = 6000) => {
    const deadline = Date.now() + timeoutMs;
    while (Date.now() < deadline) {
      for (let i = 0; i < queue.length; i++) {
        if (predicate(queue[i])) {
          return queue.splice(i, 1)[0];
        }
      }
      await sleep(25);
    }
    throw new Error('Timed out waiting for WebSocket message.');
  };
  const send = (obj) => ws.send(JSON.stringify(obj));
  return { ws, send, waitFor };
}

async function verifyModeOverWebSocket(mode) {
  const c1 = await connectWsClient();
  const c2 = await connectWsClient();
  try {
    await c1.waitFor((m) => m.type === 'welcome');
    await c2.waitFor((m) => m.type === 'welcome');

    c1.send({ type: 'create_room', mode, name: `E2E_${mode.toUpperCase()}` });
    const rs = await c1.waitFor((m) => m.type === 'room_state');
    const roomId = rs.room.roomId;

    c2.send({ type: 'join_room', roomId });
    await c2.waitFor((m) => m.type === 'room_state' && m.room.players.length === 2);

    c1.send({ type: 'toggle_ready', ready: true });
    c2.send({ type: 'toggle_ready', ready: true });

    const start = await c1.waitFor((m) => m.type === 'round_start');
    assert.equal(start.mode, mode);
    assert.ok(start.map.platforms.length >= 1);

    const snap = await c1.waitFor((m) => m.type === 'snapshot' && m.data.tick >= 2);
    if (mode === 'occupation') {
      assert.ok(snap.data.occupation && typeof snap.data.occupation.radius === 'number');
    } else if (mode === 'deathmatch') {
      assert.ok(snap.data.deathMatch && snap.data.deathMatch.timeRemaining > 0);
    }
    console.log(`  [WS] ${mode} verified (room=${roomId}, map=${start.map.name}, tick=${snap.data.tick})`);
  } finally {
    c1.ws.close();
    c2.ws.close();
  }
}

async function main() {
  const serverEnv = {
    ...process.env,
    PATH: `${path.join(os.homedir(), '.dotnet')}:${process.env.PATH ?? ''}`,
    DOTNET_ROOT: path.join(os.homedir(), '.dotnet'),
    ASPNETCORE_URLS: BASE_URL,
  };

  console.log('1) Starting native C# .NET 10 server on', BASE_URL);
  const serverProc = spawn(
    DOTNET_BIN,
    ['run', '--no-build', '--project', path.join(ROOT, 'server', 'Pros.Server.csproj')],
    { cwd: ROOT, env: serverEnv, stdio: ['ignore', 'pipe', 'pipe'] },
  );

  let chromeProc = null;
  let chromeProfileDir = null;
  let cdp = null;

  try {
    const health = await waitForHealth();
    assert.equal(health.status, 'ok');
    assert.equal(health.mapCount, 15);
    console.log('   /api/health OK:', health);

    const mapsRes = await fetch(`${BASE_URL}/api/maps`);
    assert.equal(mapsRes.status, 200);
    const maps = await mapsRes.json();
    assert.equal(maps.length, 15);
    console.log('   /api/maps OK: 15 maps returned');

    const indexHtml = await (await fetch(`${BASE_URL}/`)).text();
    assert.ok(indexHtml.includes('./config.js'));
    assert.ok(indexHtml.includes('./assets/'));
    assert.ok(!indexHtml.includes('"/assets/'), 'index.html must use relative ./assets/ paths');
    console.log('   / index.html relative paths OK');

    console.log('2) Verifying Occupation and DeathMatch modes over native WebSocket...');
    await verifyModeOverWebSocket('occupation');
    await verifyModeOverWebSocket('deathmatch');

    console.log('3) Launching headless Chrome via CDP to test full UI + Canvas rendering...');
    chromeProfileDir = fs.mkdtempSync(path.join(os.tmpdir(), 'pros-chrome-'));
    chromeProc = spawn(
      CHROME_BIN,
      [
        '--headless=new',
        '--no-sandbox',
        '--disable-gpu',
        '--disable-dev-shm-usage',
        `--remote-debugging-port=${CDP_PORT}`,
        `--user-data-dir=${chromeProfileDir}`,
        '--window-size=1280,720',
        'about:blank',
      ],
      { stdio: ['ignore', 'pipe', 'pipe'] },
    );

    let targetWsUrl = null;
    for (let i = 0; i < 40; i++) {
      try {
        const targets = await (await fetch(`http://127.0.0.1:${CDP_PORT}/json/list`)).json();
        const page = targets.find((t) => t.type === 'page');
        if (page?.webSocketDebuggerUrl) {
          targetWsUrl = page.webSocketDebuggerUrl;
          break;
        }
      } catch {
        // wait
      }
      await sleep(200);
    }
    assert.ok(targetWsUrl, 'Failed to connect to headless Chrome CDP');

    cdp = new CdpClient(targetWsUrl);
    await cdp.connect();
    await cdp.call('Page.enable');
    await cdp.call('Runtime.enable');
    await cdp.call('Network.enable');

    const consoleErrors = [];
    const failedResponses = [];
    cdp.ws.addEventListener('message', (ev) => {
      const m = JSON.parse(String(ev.data));
      if (m.method === 'Runtime.exceptionThrown') {
        consoleErrors.push(JSON.stringify(m.params));
      } else if (m.method === 'Runtime.consoleAPICalled' && m.params?.type === 'error') {
        consoleErrors.push(JSON.stringify(m.params.args));
      } else if (m.method === 'Network.responseReceived' && m.params?.response?.status >= 400) {
        failedResponses.push(`${m.params.response.status} ${m.params.response.url}`);
      }
    });

    await cdp.call('Page.navigate', { url: BASE_URL });
    await sleep(900);

    // Drive UI: Nickname -> Create Room -> Survive -> Add Bot -> Ready
    await cdp.evalJs(`(() => {
      const inp = document.querySelector('[data-testid="input-nickname"]');
      if (!inp) throw new Error('Missing nickname input');
      inp.value = 'Verifier';
      document.querySelector('[data-testid="btn-enter-lobby"]').click();
    })()`);
    await sleep(250);

    await cdp.evalJs(`document.querySelector('[data-testid="btn-create-room"]').click()`);
    await sleep(250);

    await cdp.evalJs(`document.querySelector('[data-testid="btn-mode-survive"]').click()`);
    await sleep(400);

    await cdp.evalJs(`document.querySelector('[data-testid="btn-add-bot"]').click()`);
    await sleep(250);

    await cdp.evalJs(`document.querySelector('[data-testid="btn-toggle-ready"]').click()`);

    // Wait for active gameplay HUD
    let hudText = null;
    for (let i = 0; i < 40; i++) {
      hudText = await cdp.evalJs(`document.querySelector('[data-testid="hud-mode-status"]')?.textContent ?? null`);
      if (hudText) break;
      await sleep(150);
    }
    assert.ok(hudText, 'In-game HUD did not appear after starting match');

    // Wait past spawn animation (1.6s) and test real keyboard inputs
    await sleep(1700);
    for (const code of ['KeyD', 'Space', 'ShiftLeft', 'KeyF']) {
      await cdp.call('Input.dispatchKeyEvent', { type: 'keyDown', code, key: code });
      await sleep(60);
      await cdp.call('Input.dispatchKeyEvent', { type: 'keyUp', code, key: code });
    }
    await sleep(300);

    // Inspect canvas pixel diversity to confirm real non-blank arena rendering
    const renderStats = await cdp.evalJs(`(() => {
      const c = document.getElementById('game-canvas');
      const ctx = c.getContext('2d');
      const data = ctx.getImageData(0, 0, c.width, c.height).data;
      const samples = new Set();
      for (let i = 0; i < data.length; i += 4 * 97) {
        samples.add((data[i] >> 3) + ',' + (data[i+1] >> 3) + ',' + (data[i+2] >> 3));
      }
      return { width: c.width, height: c.height, distinctColors: samples.size };
    })()`);

    console.log('   Headless Chrome Canvas Stats:', renderStats);
    assert.ok(renderStats.width >= 1000 && renderStats.height >= 500);
    assert.ok(renderStats.distinctColors >= 8, `Expected rich rendered canvas, got ${renderStats.distinctColors} colors`);
    assert.equal(consoleErrors.length, 0, `Console/runtime errors: ${consoleErrors.join('; ')}`);
    assert.equal(failedResponses.length, 0, `Failed HTTP responses: ${failedResponses.join('; ')}`);

    console.log('E2E VERIFICATION PASSED!');
  } finally {
    if (cdp) cdp.close();
    const waitExit = (proc) =>
      proc && proc.exitCode === null
        ? new Promise((resolve) => {
            proc.once('exit', resolve);
            proc.kill('SIGTERM');
            setTimeout(() => {
              if (proc.exitCode === null) proc.kill('SIGKILL');
              resolve();
            }, 1500);
          })
        : Promise.resolve();
    await Promise.all([waitExit(chromeProc), waitExit(serverProc)]);
    if (chromeProfileDir) {
      fs.rmSync(chromeProfileDir, { recursive: true, force: true, maxRetries: 5, retryDelay: 100 });
    }
  }
}

main().catch((err) => {
  console.error('E2E VERIFICATION FAILED:', err);
  process.exit(1);
});

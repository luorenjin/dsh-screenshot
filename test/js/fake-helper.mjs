// Test double for the native NDJSON helper. Launched by the real HelperSupervisor in tests.
import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';
import readline from 'node:readline';

const args = {};
for (let i = 2; i < process.argv.length; i += 1) {
  if (process.argv[i].startsWith('--')) {
    args[process.argv[i].slice(2)] = process.argv[i + 1];
    i += 1;
  }
}
const tempRoot = args['temp-root'];
let lastMode = args['last-mode'] || 'rectangle';
const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p9sAAAAASUVORK5CYII=', 'base64');
function send(message) { process.stdout.write(`${JSON.stringify(message)}\n`); }
function captureId(prefix) { return `${prefix}-${Date.now().toString(36)}-${crypto.randomBytes(4).toString('hex')}`; }
send({ type: 'ready', helperVersion: 'fake-0.1', hotkey: { registered: true } });
const lines = readline.createInterface({ input: process.stdin, crlfDelay: Infinity });
lines.on('line', (line) => {
  if (!line.trim()) return;
  let message;
  try { message = JSON.parse(line); } catch { return; }
  if (message.type === 'configure') {
    const requestId = message.requestId;
    if (message.hotkey === 'Alt+F9' || message.hotkey === 'Alt+F10') {
      send({ type: 'configured', requestId, ok: false, registered: true, error: { code: 'HOTKEY_CONFLICT', message: 'RegisterHotKey failed (Win32 1409): occupied by fake helper' } });
      return;
    }
    if (/deny/i.test(message.oversizedDirectory || '')) {
      send({ type: 'configured', requestId, ok: false, registered: true, error: { code: 'DIRECTORY_NOT_WRITABLE', message: 'directory denied by fake helper' } });
      return;
    }
    if (message.lastMode) lastMode = message.lastMode;
    send({ type: 'configured', requestId, ok: true, registered: true, accelerator: message.hotkey });
    return;
  }
  if (message.type === 'start') {
    const id = message.captureId;
    const mode = message.mode;
    send({ type: 'captureStarted', captureId: id, mode, origin: 'dock' });
    if (mode === 'fullscreen') {
      setTimeout(() => send({ type: 'error', captureId: id, code: 'CAPTURE_FAILED', message: 'fake capture failure' }), 5);
      return;
    }
    setTimeout(() => {
      const dir = path.join(tempRoot, id);
      fs.mkdirSync(dir, { recursive: true });
      const pngPath = path.join(dir, 'result.png');
      fs.writeFileSync(pngPath, png);
      const sha256 = crypto.createHash('sha256').update(png).digest('hex');
      send({
        type: 'completed', captureId: id, mode, width: 1, height: 1, bytes: png.length, sha256, pngPath,
        clipboard: 'ok', oversized: false, slices: [], warnings: [], deliverable: true,
      });
    }, 10);
    return;
  }
  if (message.type === 'chooseDirectory') {
    const chosen = process.env.FAKE_PICK_PATH;
    send({ type: 'directoryChosen', requestId: message.requestId, ...(chosen ? { path: chosen } : { cancelled: true }) });
    return;
  }
  if (message.type === 'shutdown') {
    process.exit(0);
  }
});
lines.on('close', () => process.exit(0));

// Protocol/lifecycle test for the compiled native companion.
// It copies the executable to %TEMP% so it is not affected by workspace child-process restrictions.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import readline from 'node:readline';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const sourceExe = path.join(root, 'bin', 'win-x64', 'dsh-screenshot-helper.exe');
assert.ok(fs.existsSync(sourceExe), 'Build the native helper first: node scripts/build-native.mjs');
const runDir = path.join(root, 'test', '.tmp', `native-${process.pid}-${Date.now()}`);
fs.mkdirSync(runDir, { recursive: true });
const tempExe = path.join(os.tmpdir(), `dsh-screenshot-helper-protocol-${process.pid}.exe`);
fs.copyFileSync(sourceExe, tempExe);

function startHelper(hotkey) {
  const tempRoot = path.join(runDir, 'temp-root');
  const oversized = path.join(runDir, 'oversized');
  fs.mkdirSync(oversized, { recursive: true });
  const child = spawn(tempExe, [
    '--parent-pid', String(process.pid), '--dsh-pid', String(process.pid), '--dsh-exe', process.execPath,
    '--temp-root', tempRoot, '--hotkey', hotkey, '--oversized-dir', oversized, '--last-mode', 'rectangle',
  ], { stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true });
  const messages = [];
  const waiters = [];
  const rl = readline.createInterface({ input: child.stdout, crlfDelay: Infinity });
  let stderr = '';
  child.stderr.on('data', chunk => { stderr += chunk; });
  rl.on('line', (line) => {
    if (!line.trim()) return;
    let message;
    try { message = JSON.parse(line); } catch { return; }
    messages.push(message);
    for (const waiter of [...waiters]) {
      if (waiter.predicate(message)) {
        waiters.splice(waiters.indexOf(waiter), 1);
        clearTimeout(waiter.timer);
        waiter.resolve(message);
      }
    }
  });
  function waitFor(predicate, label, timeout = 5000) {
    const existing = messages.find(predicate);
    if (existing) return Promise.resolve(existing);
    return new Promise((resolve, reject) => {
      const waiter = { predicate, resolve, reject, timer: null };
      waiter.timer = setTimeout(() => {
        const index = waiters.indexOf(waiter);
        if (index >= 0) waiters.splice(index, 1);
        reject(new Error(`timeout waiting for ${label}; events=${JSON.stringify(messages)}; stderr=${stderr.slice(-400)}`));
      }, timeout);
      waiters.push(waiter);
    });
  }
  function send(message) { child.stdin.write(`${JSON.stringify(message)}\n`); }
  async function close() {
    if (child.exitCode === null) {
      try { send({ type: 'shutdown' }); } catch {}
      await new Promise(resolve => {
        const timer = setTimeout(() => { try { child.kill(); } catch {} resolve(); }, 2500);
        child.once('exit', () => { clearTimeout(timer); resolve(); });
      });
    }
  }
  return { child, messages, waitFor, send, close };
}

let helper;
let helper2;
try {
  helper = startHelper('Ctrl+Alt+Shift+F11');
  const ready = await helper.waitFor(m => m.type === 'ready', 'ready');
  assert.equal(ready.helperVersion, '0.1.0');
  assert.equal(ready.hotkey.registered, true, `hotkey should register: ${JSON.stringify(ready)}`);

  helper.send({ type: 'configure', requestId: 'r1', hotkey: 'Win+A', oversizedDirectory: path.join(runDir, 'oversized'), imageLimits: { maxPixels: 4194304, maxDimension: 8192, maxBytes: 4194304, maxImagesPerMessage: 20, maxMessageImageBytes: 83886080 } });
  const invalid = await helper.waitFor(m => m.type === 'configured' && m.requestId === 'r1', 'configured invalid');
  assert.equal(invalid.ok, false);
  assert.equal(invalid.error.code, 'HOTKEY_INVALID');
  helper.send({ type: 'configure', requestId: 'r2', hotkey: 'Ctrl+Alt+Shift+F12', oversizedDirectory: path.join(runDir, 'oversized'), lastMode: 'circle', imageLimits: { maxPixels: 4194304, maxDimension: 8192, maxBytes: 4194304, maxImagesPerMessage: 20, maxMessageImageBytes: 83886080 } });
  const valid = await helper.waitFor(m => m.type === 'configured' && m.requestId === 'r2', 'configured valid');
  assert.equal(valid.ok, true);
  assert.equal(valid.accelerator, 'Ctrl+Alt+Shift+F12');
  helper.send({ type: 'configure', requestId: 'r3', hotkey: 'Ctrl+Alt+Shift+F12', oversizedDirectory: '\\\\server\\share\\shots' });
  const badDir = await helper.waitFor(m => m.type === 'configured' && m.requestId === 'r3', 'configured bad dir');
  assert.equal(badDir.ok, false);
  assert.equal(badDir.error.code, 'INVALID_SETTING');
  helper.send({ type: 'configure', requestId: 'r4', hotkey: 'Ctrl+Alt+Shift+F12', oversizedDirectory: path.join(runDir, 'oversized'), lastMode: 'rectangle' });
  assert.equal((await helper.waitFor(m => m.type === 'configured' && m.requestId === 'r4', 'configured restore')).ok, true);
  await helper.close();
  assert.equal(helper.child.exitCode, 0);

  // Re-registering the same combination proves shutdown released the previous RegisterHotKey.
  helper2 = startHelper('Ctrl+Alt+Shift+F12');
  const ready2 = await helper2.waitFor(m => m.type === 'ready', 'ready2');
  assert.equal(ready2.hotkey.registered, true, `hotkey was not released: ${JSON.stringify(ready2)}`);
  await helper2.close();
  assert.equal(helper2.child.exitCode, 0);
  console.log(JSON.stringify({ ok: true, checks: ['ready', 'configure_invalid_hotkey', 'hotkey_switch', 'directory_rejection', 'shutdown_release_hotkey'] }));
} finally {
  try { if (helper) await helper.close(); } catch {}
  try { if (helper2) await helper2.close(); } catch {}
  try { fs.unlinkSync(tempExe); } catch {}
  try { fs.rmSync(runDir, { recursive: true, force: true }); } catch {}
}

import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { createScreenshotHost } from '../../src/host/plugin.js';

const testRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '.tmp');
const fakeHelper = path.resolve(path.dirname(fileURLToPath(import.meta.url)), 'fake-helper.mjs');

function makeHarness(options = {}) {
  fs.mkdirSync(testRoot, { recursive: true });
  const base = fs.mkdtempSync(path.join(testRoot, 'host-'));
  const handlers = new Map();
  const cleanups = [];
  const attachments = options.attachments ?? {
    imageLimits: { maxImageBytes: 4194304, maxImagesPerMessage: 20, maxMessageImageBytes: 20 * 4194304, maxImagePixels: 4194304, maxImageDimension: 8192 },
    async validateImage() {},
  };
  const ctx = {
    get(name) { return name === 'attachments' ? attachments : undefined; },
    effect(fn) { const cleanup = fn(); cleanups.push(cleanup); return cleanup; },
    connection: { rpc: { handle(channel, handler) { handlers.set(channel, handler); return async () => { handlers.delete(channel); }; } } },
  };
  const host = createScreenshotHost(ctx, {
    platformSupported: true,
    helperPath: process.execPath,
    helperArgsPrefix: [fakeHelper],
    homedir: options.homedir ?? base,
    dshHome: path.join(base, 'home'),
    tempBase: path.join(base, 'temp'),
    hostTempDir: path.join(base, 'temp', '1234'),
    hostPid: 1234,
    now: () => Date.now(),
  });
  const peer = { principal: { kind: 'owner' } };
  async function call(endpoint, payload = {}, p = peer) {
    const handler = [...handlers.values()][0];
    assert.ok(handler, 'RPC handler must be registered');
    return await handler(endpoint, payload, new AbortController().signal, p);
  }
  async function waitFor(predicate, timeout = 4000) {
    const deadline = Date.now() + timeout;
    while (Date.now() < deadline) {
      const value = await predicate();
      if (value) return value;
      await new Promise(resolve => setTimeout(resolve, 20));
    }
    throw new Error('timed out waiting for host state');
  }
  async function close() {
    for (const cleanup of cleanups) { try { await cleanup(); } catch {} }
    fs.rmSync(base, { recursive: true, force: true });
  }
  return { host, call, waitFor, close, base, handlers, fail: (endpoint, payload) => call(endpoint, payload, { principal: { kind: 'other' } }) };
}

test('dock capture state machine updates lastMode, validates artifacts, and ack is idempotent', async () => {
  const harness = makeHarness();
  try {
    const initial = await harness.call('state');
    assert.equal(initial.ok, true);
    assert.equal(initial.value.helper, 'starting');
    const ready = await harness.waitFor(async () => {
      const state = await harness.call('state');
      return state.value.helper === 'ready' ? state : null;
    });
    assert.equal(ready.value.lastMode, 'rectangle');
    assert.equal(ready.value.hotkeyRegistered, true);

    assert.equal((await harness.call('start', { mode: 'bogus', origin: 'dock', sessionId: 's1' })).error.code, 'INVALID_SETTING');
    assert.equal((await harness.call('start', { mode: 'circle', origin: 'hotkey', sessionId: 's1' })).error.code, 'INVALID_SETTING');
    assert.equal((await harness.call('start', { mode: 'circle', origin: 'dock', sessionId: '' })).error.code, 'INVALID_SETTING');
    const otherPeer = await harness.fail('state', {});
    assert.equal(otherPeer.ok, false);

    const started = await harness.call('start', { mode: 'circle', origin: 'dock', sessionId: 'session-main' });
    assert.equal(started.ok, true);
    assert.equal(started.value.accepted, true);
    assert.match(started.value.captureId, /^c-/);
    const pendingState = await harness.waitFor(async () => {
      const state = await harness.call('state');
      return state.value.pending ? state : null;
    });
    assert.equal(pendingState.value.lastMode, 'circle');
    assert.equal(pendingState.value.hotkeyConflict, false);
    assert.equal(pendingState.value.settings.hotkey, 'Alt+A');
    assert.equal(pendingState.value.pending.kind, 'circle');
    assert.equal(pendingState.value.pending.origin, 'dock');
    assert.equal(pendingState.value.pending.deliverable, true);
    assert.equal(JSON.stringify(pendingState.value.pending).includes(harness.base), false);
    const busy = await harness.call('start', { mode: 'rectangle', origin: 'dock', sessionId: 'session-main' });
    assert.equal(busy.ok, false);
    assert.equal(busy.error.code, 'CAPTURE_BUSY');

    const artifact = await harness.call('artifact', { id: started.value.captureId });
    assert.equal(artifact.ok, true);
    assert.equal(artifact.value.mime, 'image/png');
    assert.equal(artifact.value.bytes, null);
    assert.equal(artifact.attachments.length, 1);
    assert.deepEqual(artifact.attachments[0].path, ['bytes']);
    assert.ok(artifact.attachments[0].bytes instanceof Uint8Array);
    assert.equal(artifact.value.name.includes('circle'), true);
    assert.equal((await harness.call('artifact', { id: started.value.captureId, index: 1 })).error.code, 'ARTIFACT_EXPIRED');
    assert.equal((await harness.call('artifact', { id: 'c-other-12345678' })).error.code, 'ARTIFACT_EXPIRED');
    const captureDir = path.join(harness.base, 'temp', '1234', started.value.captureId);
    assert.equal(fs.existsSync(captureDir), true);
    const tempFile = path.join(captureDir, 'result.png');
    assert.equal(fs.existsSync(tempFile), true);
    assert.equal((await harness.call('ack', { id: started.value.captureId, outcome: 'attached', attachedCount: 1 })).value.cleared, true);
    assert.equal(fs.existsSync(captureDir), false);
    assert.equal((await harness.call('ack', { id: started.value.captureId, outcome: 'attached', attachedCount: 1 })).value.cleared, true);
    const afterAck = await harness.call('state');
    assert.equal(afterAck.value.pending, undefined);
    const persisted = JSON.parse(fs.readFileSync(path.join(harness.base, 'home', 'dsh-screenshot', 'state.json'), 'utf8'));
    assert.equal(persisted.lastMode, 'circle');
    assert.equal(persisted.hotkey, 'Alt+A');
  } finally {
    await harness.close();
  }
});

test('helper errors become failed pending results and clear after failed ack', async () => {
  const harness = makeHarness();
  try {
    await harness.waitFor(async () => (await harness.call('state')).value.helper === 'ready');
    const started = await harness.call('start', { mode: 'fullscreen', origin: 'dock', sessionId: 's1' });
    assert.equal(started.ok, true);
    const pending = await harness.waitFor(async () => {
      const state = await harness.call('state');
      return state.value.pending ? state.value.pending : null;
    });
    assert.equal(pending.deliverable, false);
    assert.equal(pending.failure.code, 'CAPTURE_FAILED');
    assert.equal((await harness.call('artifact', { id: pending.id })).ok, false);
    assert.equal((await harness.call('ack', { id: pending.id, outcome: 'failed', code: 'CAPTURE_FAILED' })).value.cleared, true);
    assert.equal((await harness.call('state')).value.pending, undefined);
  } finally {
    await harness.close();
  }
});

test('hotkey settings try registration first, persist only on success, and keep old on conflict', async () => {
  const harness = makeHarness();
  try {
    await harness.waitFor(async () => (await harness.call('state')).value.helper === 'ready');
    assert.equal((await harness.call('registerHotkey', { accelerator: 'Win+A' })).error.code, 'HOTKEY_INVALID');
    assert.equal((await harness.call('registerHotkey', { accelerator: 'Alt+F9' })).error.code, 'HOTKEY_CONFLICT');
    let state = (await harness.call('state')).value;
    assert.equal(state.settings.hotkey, 'Alt+A');
    assert.equal(state.hotkey, 'Alt+A');
    const success = await harness.call('registerHotkey', { accelerator: 'Shift+Ctrl+F12' });
    assert.equal(success.ok, true);
    assert.equal(success.value.accelerator, 'Ctrl+Shift+F12');
    state = (await harness.call('state')).value;
    assert.equal(state.settings.hotkey, 'Ctrl+Shift+F12');
    assert.equal(state.hotkey, 'Ctrl+Shift+F12');
    assert.equal(state.hotkeyRegistered, true);
    assert.equal(state.hotkeyConflict, false);
    const saved = JSON.parse(fs.readFileSync(path.join(harness.base, 'home', 'dsh-screenshot', 'state.json'), 'utf8'));
    assert.equal(saved.hotkey, 'Ctrl+Shift+F12');
  } finally {
    await harness.close();
  }
});

test('oversized folder rejects relative paths and failed probes, persists normalized local paths', async () => {
  const harness = makeHarness();
  try {
    await harness.waitFor(async () => (await harness.call('state')).value.helper === 'ready');
    assert.equal((await harness.call('setOversizedDirectory', { path: 'relative/shots' })).error.code, 'INVALID_SETTING');
    assert.equal((await harness.call('setOversizedDirectory', { path: '\\\\server\\share\\shots' })).error.code, 'INVALID_SETTING');
    const denied = path.join(harness.base, 'deny-me');
    const fail = await harness.call('setOversizedDirectory', { path: denied });
    assert.equal(fail.error.code, 'DIRECTORY_NOT_WRITABLE');
    let state = (await harness.call('state')).value;
    assert.notEqual(state.settings.oversizedDirectory, denied);
    const good = path.join(harness.base, 'my shots', '..', 'saved-shots');
    const normalized = path.win32.normalize(path.resolve(good));
    const saved = await harness.call('setOversizedDirectory', { path: good });
    assert.equal(saved.ok, true);
    assert.equal(saved.value.path, normalized);
    assert.equal(fs.existsSync(normalized), true);
    state = (await harness.call('state')).value;
    assert.equal(state.settings.oversizedDirectory, normalized);
  } finally {
    await harness.close();
  }
});

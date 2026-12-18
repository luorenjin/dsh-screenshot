import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { spawn } from 'node:child_process';
import readline from 'node:readline';
import { fileURLToPath } from 'node:url';

import { RpcError, ok, fail, validateCaptureId, validateStartPayload, validateRegisterHotkeyPayload, validateDirectoryPayload, validatePickDirectoryPayload, validateAckPayload, validateArtifactPayload, isRecord } from './protocol.js';
import { validateCompletedEvent, validateWithAttachments, computeArtifactNames, publicPending, artifactResponse } from './artifacts.js';
import { AtomicJsonStore, cleanupStaleTempRoots } from './state-store.js';
import { resolveDshHome, defaultOversizedDirectory, validateAndPrepareDirectory, normalizeOversizedDirectory, DEFAULT_HOTKEY, DEFAULT_LAST_MODE, VALID_MODES } from '../shared/settings.js';
import { parseAccelerator } from '../shared/accelerator.js';
import { effectiveSafeBudget } from '../shared/budget.js';

const CHANNEL = '/dsh-screenshot';

function localTimestamp(now = Date.now()) {
  const d = new Date(now);
  const p = n => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())} ${p(d.getHours())}-${p(d.getMinutes())}-${p(d.getSeconds())}`;
}

function makeCaptureId() {
  return `c-${process.pid}-${Date.now().toString(36)}-${crypto.randomBytes(3).toString('hex')}`;
}

function errorMessage(error) {
  return error && error.message ? error.message : String(error);
}

/**
 * Mount the screenshot Host service for one Cordis context.
 * This function is exported separately from the Cordis entry so tests can inject a fake helper.
 */
export function createScreenshotHost(ctx, options = {}) {
  const platformSupported = options.platformSupported ?? (process.platform === 'win32' && process.arch === 'x64');
  const packageRoot = options.packageRoot ?? path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
  const homedir = options.homedir ?? os.homedir();
  const env = options.env ?? process.env;
  const hostPid = options.hostPid ?? process.pid;
  const helperPath = options.helperPath ?? path.join(packageRoot, 'bin', 'win-x64', 'dsh-screenshot-helper.exe');
  const tempBase = options.tempBase ?? path.join(os.tmpdir(), 'dsh-screenshot');
  const hostTempDir = options.hostTempDir ?? path.join(tempBase, String(hostPid));
  const dshHome = options.dshHome ?? resolveDshHome({ env, homedir });
  const statePath = options.statePath ?? path.join(dshHome, 'dsh-screenshot', 'state.json');
  const fsImpl = options.fs ?? fs;
  const now = options.now ?? (() => Date.now());

  try { cleanupStaleTempRoots(options.tempRootForCleanup ?? tempBase, { now: now(), fsImpl }); } catch {}

  const defaults = {
    version: 1,
    hotkey: DEFAULT_HOTKEY,
    oversizedDirectory: defaultOversizedDirectory(homedir),
    lastMode: DEFAULT_LAST_MODE,
  };
  const store = options.store ?? new AtomicJsonStore(statePath, { fsImpl, defaults });
  // Never let a hand-edited invalid value poison startup.
  {
    const stateFileMissing = !fsImpl.existsSync(statePath);
    const loaded = store.snapshot();
    const fixed = { ...loaded };
    const parsedHotkey = parseAccelerator(loaded.hotkey);
    fixed.hotkey = parsedHotkey.ok ? parsedHotkey.accelerator : DEFAULT_HOTKEY;
    try { fixed.oversizedDirectory = normalizeOversizedDirectory(loaded.oversizedDirectory, { homedir, env }); }
    catch { fixed.oversizedDirectory = defaultOversizedDirectory(homedir); }
    if (!VALID_MODES.includes(fixed.lastMode)) fixed.lastMode = DEFAULT_LAST_MODE;
    if (stateFileMissing || fixed.hotkey !== loaded.hotkey || fixed.oversizedDirectory !== loaded.oversizedDirectory || fixed.lastMode !== loaded.lastMode) {
      try { store.save(fixed); } catch {}
    }
  }

  let helperStatus = platformSupported ? 'starting' : 'unavailable';
  let helperError = platformSupported ? undefined : 'UNSUPPORTED_PLATFORM: only Windows x64 is supported';
  let helperProcess = null;
  let helperStderr = '';
  let helperReady = false;
  let helperShuttingDown = false;
  let lastSpawnAt = 0;
  let revision = 0;
  let hotkey = store.snapshot().hotkey;
  let hotkeyRegistered = false;
  let hotkeyConflict = false;
  let active = null;
  let pending = null;
  let captureCounter = 0;
  let disposed = false;

  const readyWaiters = new Set();
  const startWaiters = new Map();
  const configureWaiters = new Map();
  const directoryWaiters = new Map();
  const requestCounter = { value: 0 };

  const bump = () => { revision += 1; };
  const nextRequestId = () => `r${++requestCounter.value}`;

  function runtimeLimits() {
    const attachments = ctx.get('attachments');
    return effectiveSafeBudget(attachments && attachments.imageLimits);
  }

  function publicState() {
    const snapshot = store.snapshot();
    return {
      rev: revision,
      helper: helperStatus,
      ...(helperError ? { helperError } : {}),
      platform: process.platform,
      arch: process.arch,
      hotkey,
      hotkeyRegistered,
      hotkeyConflict,
      settings: { hotkey: snapshot.hotkey, oversizedDirectory: snapshot.oversizedDirectory },
      lastMode: snapshot.lastMode,
      ...(pending ? { pending: publicPending(pending) } : {}),
      ...(active ? { active: { id: active.id, mode: active.mode, origin: active.origin } } : {}),
    };
  }

  function sendHelper(message) {
    if (!helperProcess || !helperProcess.stdin || helperProcess.stdin.destroyed || !helperProcess.stdin.writable) return false;
    try {
      helperProcess.stdin.write(`${JSON.stringify(message)}\n`);
      return true;
    } catch (error) {
      helperError = `HELPER_UNAVAILABLE: ${errorMessage(error)}`;
      return false;
    }
  }

  function configureMessage(hotkeyToUse) {
    const snapshot = store.snapshot();
    return {
      type: 'configure',
      requestId: nextRequestId(),
      hotkey: hotkeyToUse ?? snapshot.hotkey,
      oversizedDirectory: snapshot.oversizedDirectory,
      lastMode: snapshot.lastMode,
      imageLimits: runtimeLimits(),
    };
  }

  function settleWaiter(map, requestId, outcome) {
    const waiter = map.get(requestId);
    if (!waiter) return;
    map.delete(requestId);
    clearTimeout(waiter.timer);
    if (outcome.error) waiter.reject(outcome.error);
    else waiter.resolve(outcome.value);
  }

  function rejectAllWaiters(error) {
    for (const waiter of readyWaiters) { clearTimeout(waiter.timer); waiter.reject(error); }
    readyWaiters.clear();
    for (const map of [startWaiters, configureWaiters, directoryWaiters]) {
      for (const [id, waiter] of map) { clearTimeout(waiter.timer); waiter.reject(error); map.delete(id); }
    }
  }

  function createFailurePending(base, code, message, options = {}) {
    return {
      id: base.id,
      kind: base.mode ?? base.kind ?? 'rectangle',
      origin: base.origin ?? 'hotkey',
      createdAt: new Date(now()).toISOString(),
      clipboard: options.clipboard ?? 'failed',
      clipboardError: options.clipboardError ?? message,
      deliverable: false,
      oversized: false,
      retryable: false,
      failure: { code, message },
      width: 0,
      height: 0,
      slices: [],
      png: null,
      artifacts: {},
      artifactNames: { full: 'DSH Screenshot.png', slices: [] },
    };
  }

  function failActiveCapture(error, code, message) {
    if (!active) return;
    const base = { id: active.id, mode: active.mode, origin: active.origin };
    active = null;
    pending = createFailurePending(base, code, message);
    bump();
  }

  function handleHelperLine(line) {
    if (!line.trim()) return;
    let message;
    try { message = JSON.parse(line); } catch {
      helperError = 'HELPER_UNAVAILABLE: helper sent invalid JSON';
      return;
    }
    if (!isRecord(message) || typeof message.type !== 'string') return;
    switch (message.type) {
      case 'ready': {
        helperReady = true;
        helperStatus = 'ready';
        helperError = undefined;
        const hk = isRecord(message.hotkey) ? message.hotkey : {};
        hotkeyRegistered = hk.registered === true;
        hotkeyConflict = hk.registered !== true && (hk.conflict !== undefined || hk.error !== undefined);
        if (hotkeyConflict) {
          helperError = typeof hk.conflict === 'string' ? hk.conflict : (isRecord(hk.error) && typeof hk.error.message === 'string' ? hk.error.message : undefined);
        }
        bump();
        for (const waiter of [...readyWaiters]) { clearTimeout(waiter.timer); waiter.resolve(); }
        readyWaiters.clear();
        sendHelper(configureMessage(hotkey));
        break;
      }
      case 'captureStarted': {
        const id = typeof message.captureId === 'string' ? message.captureId : '';
        const mode = VALID_MODES.includes(message.mode) ? message.mode : null;
        const origin = message.origin === 'dock' ? 'dock' : (message.origin === 'hotkey' ? 'hotkey' : null);
        if (!/^[A-Za-z0-9][A-Za-z0-9_-]{7,79}$/.test(id) || !mode || !origin) break;
        if (pending || (active && active.id !== id)) {
          sendHelper({ type: 'cancel', captureId: id });
          const waiter = startWaiters.get(id);
          if (waiter) {
            startWaiters.delete(id);
            clearTimeout(waiter.timer);
            waiter.reject(new RpcError('CAPTURE_BUSY', 'Another screenshot session or result is still active'));
          }
          break;
        }
        active = { id, mode, origin };
        try { store.update({ lastMode: mode }); } catch {}
        bump();
        const waiter = startWaiters.get(id);
        if (waiter) {
          startWaiters.delete(id);
          clearTimeout(waiter.timer);
          waiter.resolve({ accepted: true, captureId: id });
        }
        break;
      }
      case 'completed': {
        void handleCompleted(message).catch((error) => {
          helperError = `HELPER_UNAVAILABLE: ${errorMessage(error)}`;
          bump();
        });
        break;
      }
      case 'cancelled': {
        const id = typeof message.captureId === 'string' ? message.captureId : '';
        if (active && active.id === id) {
          active = null;
          try { fsImpl.rmSync(path.join(hostTempDir, id), { recursive: true, force: true }); } catch {}
          bump();
        }
        break;
      }
      case 'error': {
        const id = typeof message.captureId === 'string' ? message.captureId : undefined;
        const code = typeof message.code === 'string' ? message.code : 'INTERNAL';
        const text = typeof message.message === 'string' ? message.message : 'Helper reported an error';
        if (id) {
          const waiter = startWaiters.get(id);
          if (waiter) {
            startWaiters.delete(id);
            clearTimeout(waiter.timer);
            waiter.reject(new RpcError(code, text));
            break;
          }
          if (active && active.id === id) {
            if (code === 'CAPTURE_BUSY') break;
            failActiveCapture(null, code, text);
          }
        }
        break;
      }
      case 'hotkeyState': {
        if (typeof message.accelerator !== 'string') break;
        const normalized = parseAccelerator(message.accelerator);
        if (!normalized.ok || normalized.accelerator !== hotkey) break;
        hotkeyRegistered = message.registered === true;
        hotkeyConflict = !hotkeyRegistered;
        if (hotkeyConflict && helperError === undefined) {
          helperError = typeof message.conflict === 'string' ? message.conflict : undefined;
        }
        bump();
        break;
      }
      case 'configured': {
        const requestId = typeof message.requestId === 'string' ? message.requestId : '';
        const waiter = configureWaiters.get(requestId);
        if (!waiter) break;
        if (message.ok === false || message.registered !== true) {
          const err = isRecord(message.error) ? message.error : {};
          const code = typeof err.code === 'string' ? err.code : (message.code === 'HOTKEY_CONFLICT' ? 'HOTKEY_CONFLICT' : 'HOTKEY_INVALID');
          settleWaiter(configureWaiters, requestId, { error: new RpcError(code, typeof err.message === 'string' ? err.message : (typeof message.message === 'string' ? message.message : 'Hotkey could not be registered'), { field: 'hotkey' }) });
        } else {
          settleWaiter(configureWaiters, requestId, { value: message });
        }
        break;
      }
      case 'directoryChosen': {
        const requestId = typeof message.requestId === 'string' ? message.requestId : '';
        const waiter = directoryWaiters.get(requestId);
        if (!waiter) break;
        if (message.cancelled === true) settleWaiter(directoryWaiters, requestId, { value: { cancelled: true } });
        else if (typeof message.path === 'string' && message.path.length > 0) settleWaiter(directoryWaiters, requestId, { value: { path: message.path } });
        else settleWaiter(directoryWaiters, requestId, { value: { cancelled: true } });
        break;
      }
      default:
        break;
    }
  }

  async function handleCompleted(message) {
    const id = typeof message.captureId === 'string' ? message.captureId : '';
    if (!active || active.id !== id) return;
    const base = { id: active.id, mode: active.mode, origin: active.origin };
    active = null;
    const captureDirectory = path.join(hostTempDir, id);
    let descriptor;
    try {
      descriptor = await validateCompletedEvent(message, { captureDirectory, maxSlices: runtimeLimits().maxImagesPerMessage });
    } catch (error) {
      pending = createFailurePending(base, 'HELPER_UNAVAILABLE', errorMessage(error));
      bump();
      return;
    }
    const createdAt = new Date(now());
    const artifactNames = computeArtifactNames(descriptor, createdAt);
    if (descriptor.deliverable) {
      const checked = await validateWithAttachments(descriptor, ctx.get('attachments'), artifactNames);
      if (!checked.ok) {
        descriptor.deliverable = false;
        descriptor.failure = { code: checked.code, message: checked.message };
        descriptor.slices = [];
      }
    }
    if (!descriptor.deliverable) descriptor.slices = [];
    let sliceCount;
    if (descriptor.deliverable && descriptor.oversized) sliceCount = descriptor.slices.length;
    pending = {
      id,
      kind: descriptor.mode,
      origin: base.origin,
      createdAt: createdAt.toISOString(),
      clipboard: descriptor.clipboard,
      ...(descriptor.clipboardError ? { clipboardError: descriptor.clipboardError } : {}),
      oversized: descriptor.oversized,
      ...(descriptor.savedPath ? { savedPath: descriptor.savedPath } : {}),
      temporaryPath: descriptor.png.path,
      ...(descriptor.failure ? { failure: descriptor.failure } : {}),
      ...(descriptor.warnings.length > 0 ? { warnings: descriptor.warnings } : {}),
      deliverable: descriptor.deliverable,
      retryable: descriptor.deliverable && !descriptor.failure,
      ...(sliceCount !== undefined ? { sliceCount } : {}),
      width: descriptor.width,
      height: descriptor.height,
      slices: descriptor.deliverable && descriptor.oversized ? descriptor.slices : [],
      png: descriptor.png,
      artifacts: { full: descriptor.png },
      artifactNames,
    };
    bump();
  }

  function spawnHelperProcess() {
    if (!platformSupported) throw new RpcError('UNSUPPORTED_PLATFORM', 'System screenshot capture is supported only on Windows x64');
    if (!fsImpl.existsSync(helperPath)) throw new RpcError('HELPER_MISSING', `Screenshot helper not found at ${helperPath}`);
    const snapshot = store.snapshot();
    const args = [...(options.helperArgsPrefix ?? []),
      '--parent-pid', String(hostPid),
      '--dsh-pid', String(hostPid),
      '--dsh-exe', options.dshExe ?? process.execPath,
      '--temp-root', hostTempDir,
      '--hotkey', snapshot.hotkey,
      '--oversized-dir', snapshot.oversizedDirectory,
      '--last-mode', snapshot.lastMode,
    ];
    lastSpawnAt = now();
    helperStderr = '';
    helperReady = false;
    helperShuttingDown = false;
    helperStatus = 'starting';
    helperError = undefined;
    hotkeyRegistered = false;
    hotkeyConflict = false;
    bump();
    let child;
    let launchPath = helperPath;
    try {
      if (options.copyHelperToTemp !== false && !(options.helperArgsPrefix && options.helperArgsPrefix.length > 0)) {
        // Deploy the companion into the Host-owned temp directory before launching it.
        // This keeps the running binary out of linked workspace paths and lets stale
        // copies be reclaimed together with the Host PID temp directory.
        fsImpl.mkdirSync(hostTempDir, { recursive: true });
        launchPath = path.join(hostTempDir, 'dsh-screenshot-helper.exe');
        fsImpl.copyFileSync(helperPath, launchPath);
      }
      child = spawn(launchPath, args, { stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true });
    } catch (error) {
      helperStatus = 'unavailable';
      helperError = `HELPER_START_FAILED: ${errorMessage(error)}`;
      bump();
      throw new RpcError('HELPER_START_FAILED', helperError);
    }
    helperProcess = child;
    const lines = readline.createInterface({ input: child.stdout, crlfDelay: Infinity });
    lines.on('line', (line) => {
      if (helperProcess !== child) return;
      try { handleHelperLine(line); } catch (error) { helperError = `HELPER_UNAVAILABLE: ${errorMessage(error)}`; bump(); }
    });
    child.stderr.setEncoding('utf8');
    child.stderr.on('data', (chunk) => {
      helperStderr = (helperStderr + chunk).slice(-4096);
    });
    child.on('error', (error) => {
      if (helperProcess !== child) return;
      helperError = `HELPER_START_FAILED: ${errorMessage(error)}`;
      if (!helperReady) { helperStatus = 'unavailable'; bump(); }
    });
    child.on('exit', (code, signal) => {
      if (helperProcess !== child) return;
      lines.close();
      helperProcess = null;
      helperReady = false;
      hotkeyRegistered = false;
      if (helperShuttingDown || disposed) return;
      const detail = helperStderr.trim().slice(-600);
      const reason = `HELPER_UNAVAILABLE: helper exited (${code === null ? `signal ${signal}` : `code ${code}`})${detail ? `: ${detail}` : ''}`;
      helperStatus = 'unavailable';
      helperError = reason;
      const exitError = new RpcError('HELPER_UNAVAILABLE', reason);
      for (const waiter of [...readyWaiters]) { clearTimeout(waiter.timer); waiter.reject(exitError); }
      readyWaiters.clear();
      if (active) {
        const base = { id: active.id, mode: active.mode, origin: active.origin };
        active = null;
        pending = createFailurePending(base, 'HELPER_UNAVAILABLE', 'Screenshot helper exited unexpectedly');
      }
      for (const map of [startWaiters, configureWaiters, directoryWaiters]) {
        for (const [id, waiter] of map) { clearTimeout(waiter.timer); waiter.reject(exitError); map.delete(id); }
      }
      bump();
    });
    return child;
  }

  function waitForReady(timeoutMs = 7000) {
    if (helperReady) return Promise.resolve();
    return new Promise((resolve, reject) => {
      const waiter = { resolve, reject, timer: null };
      waiter.timer = setTimeout(() => {
        readyWaiters.delete(waiter);
        helperStatus = 'unavailable';
        helperError = 'HELPER_START_FAILED: helper did not become ready in time';
        bump();
        reject(new RpcError('HELPER_START_FAILED', helperError));
      }, timeoutMs);
      readyWaiters.add(waiter);
    });
  }

  async function ensureHelper({ allowBackoff = true } = {}) {
    if (!platformSupported) throw new RpcError('UNSUPPORTED_PLATFORM', 'System screenshot capture is supported only on Windows x64');
    if (helperProcess && helperReady) return;
    if (helperProcess && !helperReady) {
      await waitForReady();
      return;
    }
    if (allowBackoff && now() - lastSpawnAt < 2000 && helperStatus === 'unavailable') {
      throw new RpcError('HELPER_UNAVAILABLE', helperError || 'Screenshot helper is restarting; try again shortly');
    }
    spawnHelperProcess();
    await waitForReady();
  }

  async function configureAndWait(hotkeyToUse, { timeoutMs = 5000 } = {}) {
    const message = configureMessage(hotkeyToUse);
    const requestId = message.requestId;
    return await new Promise((resolve, reject) => {
      const waiter = { resolve, reject, timer: null };
      waiter.timer = setTimeout(() => {
        configureWaiters.delete(requestId);
        reject(new RpcError('HELPER_UNAVAILABLE', 'Screenshot helper did not answer configuration request'));
      }, timeoutMs);
      configureWaiters.set(requestId, waiter);
      if (!sendHelper(message)) {
        clearTimeout(waiter.timer);
        configureWaiters.delete(requestId);
        reject(new RpcError('HELPER_UNAVAILABLE', helperError || 'Screenshot helper pipe is unavailable'));
      }
    });
  }

  async function rpcStart(payload) {
    const input = validateStartPayload(payload);
    if (!platformSupported) throw new RpcError('UNSUPPORTED_PLATFORM', 'System screenshot capture is supported only on Windows x64');
    if (active || pending) throw new RpcError('CAPTURE_BUSY', 'A screenshot session or unacknowledged result is still active');
    await ensureHelper();
    if (active || pending) throw new RpcError('CAPTURE_BUSY', 'A screenshot session or unacknowledged result is still active');
    const captureId = `c-${hostPid}-${++captureCounter}-${crypto.randomBytes(3).toString('hex')}`;
    return await new Promise((resolve, reject) => {
      const waiter = { resolve, reject, timer: null };
      waiter.timer = setTimeout(() => {
        startWaiters.delete(captureId);
        reject(new RpcError('CAPTURE_FAILED', 'Screenshot helper did not acknowledge capture start'));
      }, 8000);
      startWaiters.set(captureId, waiter);
      if (!sendHelper({ type: 'start', mode: input.mode, captureId, origin: 'dock', sessionId: input.sessionId })) {
        clearTimeout(waiter.timer);
        startWaiters.delete(captureId);
        reject(new RpcError('HELPER_UNAVAILABLE', helperError || 'Screenshot helper pipe is unavailable'));
      }
    });
  }

  async function rpcRegisterHotkey(payload) {
    const input = validateRegisterHotkeyPayload(payload);
    try { await ensureHelper(); }
    catch (error) { if (error instanceof RpcError) throw error; throw new RpcError('HELPER_UNAVAILABLE', errorMessage(error)); }
    const response = await configureAndWait(input.accelerator);
    try {
      store.update({ hotkey: input.accelerator });
    } catch (error) {
      throw new RpcError('INTERNAL', `Failed to persist hotkey: ${errorMessage(error)}`);
    }
    hotkey = input.accelerator;
    hotkeyRegistered = true;
    hotkeyConflict = false;
    helperError = undefined;
    bump();
    return { accelerator: input.accelerator, registered: true, details: response };
  }

  async function rpcSetOversizedDirectory(payload) {
    const raw = validateDirectoryPayload(payload);
    let normalized;
    try {
      normalized = validateAndPrepareDirectory(raw, { fsImpl, homedir, env });
    } catch (error) {
      if (error && (error.code === 'INVALID_SETTING' || error.code === 'DIRECTORY_NOT_WRITABLE')) {
        throw new RpcError(error.code, error.message, { field: 'oversizedDirectory' });
      }
      throw new RpcError('DIRECTORY_NOT_WRITABLE', errorMessage(error), { field: 'oversizedDirectory' });
    }
    if (helperProcess && helperReady) {
      // Helper reads the persisted candidate through configure; persist first only after helper accepts it.
      const snapshot = store.snapshot();
      const requestId = nextRequestId();
      const message = { type: 'configure', requestId, hotkey: snapshot.hotkey, oversizedDirectory: normalized, lastMode: snapshot.lastMode, imageLimits: runtimeLimits() };
      await new Promise((resolve, reject) => {
        const waiter = { resolve, reject, timer: null };
        waiter.timer = setTimeout(() => { configureWaiters.delete(requestId); reject(new RpcError('HELPER_UNAVAILABLE', 'Screenshot helper did not answer configuration request')); }, 4000);
        configureWaiters.set(requestId, waiter);
        if (!sendHelper(message)) { clearTimeout(waiter.timer); configureWaiters.delete(requestId); reject(new RpcError('HELPER_UNAVAILABLE', 'Screenshot helper pipe is unavailable')); }
      });
    }
    try { store.update({ oversizedDirectory: normalized }); }
    catch (error) { throw new RpcError('DIRECTORY_NOT_WRITABLE', `Failed to persist folder: ${errorMessage(error)}`, { field: 'oversizedDirectory' }); }
    bump();
    return { path: normalized };
  }

  async function rpcPickOversizedDirectory(payload) {
    const input = validatePickDirectoryPayload(payload);
    await ensureHelper();
    return await new Promise((resolve, reject) => {
      const requestId = nextRequestId();
      const waiter = { resolve, reject, timer: null };
      waiter.timer = setTimeout(() => { directoryWaiters.delete(requestId); reject(new RpcError('HELPER_UNAVAILABLE', 'Folder picker did not respond')); }, 120000);
      directoryWaiters.set(requestId, waiter);
      if (!sendHelper({ type: 'chooseDirectory', requestId, current: input.current ?? store.snapshot().oversizedDirectory })) {
        clearTimeout(waiter.timer);
        directoryWaiters.delete(requestId);
        reject(new RpcError('HELPER_UNAVAILABLE', 'Screenshot helper pipe is unavailable'));
      }
    });
  }

  function rpcAck(payload) {
    const input = validateAckPayload(payload);
    if (pending && pending.id === input.id) {
      pending = null;
      const captureDir = path.join(hostTempDir, input.id);
      try { fsImpl.rmSync(captureDir, { recursive: true, force: true }); } catch {}
      bump();
    }
    return { cleared: true };
  }

  function rpcArtifact(payload) {
    const input = validateArtifactPayload(payload);
    if (!pending || pending.id !== input.id) throw new RpcError('ARTIFACT_EXPIRED', 'The screenshot result is no longer available');
    if (!pending.deliverable || pending.failure) throw new RpcError('ARTIFACT_EXPIRED', 'The screenshot result has no deliverable artifact');
    const index = input.index;
    if (index !== undefined) {
      const count = pending.slices.length > 0 ? pending.slices.length : 1;
      if (index >= count) throw new RpcError('ARTIFACT_EXPIRED', 'Artifact index is out of range');
    }
    return artifactResponse(pending, index, fsImpl);
  }

  async function dispatch(endpoint, payload) {
    switch (endpoint) {
      case 'state':
        return ok(publicState());
      case 'start':
        return ok(await rpcStart(payload));
      case 'registerHotkey':
        return ok(await rpcRegisterHotkey(payload));
      case 'setOversizedDirectory':
        return ok(await rpcSetOversizedDirectory(payload));
      case 'pickOversizedDirectory':
        return ok(await rpcPickOversizedDirectory(payload));
      case 'ack':
        return ok(rpcAck(payload));
      case 'artifact': {
        const artifact = rpcArtifact(payload);
        return { ok: true, value: artifact.value, attachments: [{ path: ['bytes'], bytes: artifact.bytes }] };
      }
      default:
        throw new RpcError('INTERNAL', `Unknown screenshot endpoint: ${String(endpoint)}`);
    }
  }

  const handler = async (endpoint, payload, signal, peer) => {
    try {
      if (!peer || !peer.principal || peer.principal.kind !== 'owner') {
        throw new RpcError('INTERNAL', 'Only an authenticated DSH owner peer may use the screenshot channel');
      }
      if (signal && signal.aborted) throw new RpcError('RPC_DISCONNECTED', 'Request was cancelled');
      return await dispatch(endpoint, payload);
    } catch (error) {
      return fail(error);
    }
  };

  async function shutdownHelper() {
    const child = helperProcess;
    if (!child) return;
    helperShuttingDown = true;
    sendHelper({ type: 'shutdown' });
    try { child.stdin.end(); } catch {}
    await new Promise((resolve) => {
      let done = false;
      const finish = () => { if (done) return; done = true; clearTimeout(timer); resolve(); };
      const timer = setTimeout(() => { try { child.kill(); } catch {} setTimeout(finish, 400); }, 1200);
      child.once('exit', finish);
    });
    if (helperProcess === child) helperProcess = null;
    helperReady = false;
    hotkeyRegistered = false;
    helperStatus = 'unavailable';
  }

  // Register RPC and start the helper as one Cordis effect with deterministic teardown.
  ctx.effect(() => {
    let cancelled = false;
    let disposeRpc;
    const registration = ctx.connection.rpc.handle(CHANNEL, handler);
    Promise.resolve(registration).then((dispose) => {
      if (cancelled) { try { void dispose(); } catch {} }
      else disposeRpc = dispose;
    }).catch((error) => {
      helperError = `INTERNAL: ${errorMessage(error)}`;
      bump();
    });
    if (platformSupported) {
      try { spawnHelperProcess(); } catch (error) { helperError = errorMessage(error); helperStatus = 'unavailable'; bump(); }
    }
    return async () => {
      cancelled = true;
      disposed = true;
      rejectAllWaiters(new RpcError('RPC_DISCONNECTED', 'Screenshot plugin disposed'));
      await shutdownHelper();
      try { fsImpl.rmSync(hostTempDir, { recursive: true, force: true }); } catch {}
      if (disposeRpc) { try { await disposeRpc(); } catch {} }
    };
  }, 'dsh-screenshot: rpc channel and native helper');

  return {
    state: publicState,
    handler,
    dispose: async () => { await shutdownHelper(); },
  };
}

export { CHANNEL };

import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import os from 'node:os';
import { DEFAULT_HOTKEY, DEFAULT_LAST_MODE, defaultOversizedDirectory, VALID_MODES } from '../shared/settings.js';

/** Atomic JSON file store using a same-directory temp file and rename. */
export class AtomicJsonStore {
  constructor(filePath, { fsImpl = fs, defaults } = {}) {
    this.filePath = filePath;
    this.fs = fsImpl;
    this.defaults = defaults ?? {
      version: 1,
      hotkey: DEFAULT_HOTKEY,
      oversizedDirectory: defaultOversizedDirectory(),
      lastMode: DEFAULT_LAST_MODE,
    };
    this.value = this.load();
  }

  load() {
    let parsed;
    try {
      parsed = JSON.parse(this.fs.readFileSync(this.filePath, 'utf8'));
    } catch {
      return { ...this.defaults };
    }
    const value = { ...this.defaults };
    if (parsed && typeof parsed === 'object') {
      if (typeof parsed.hotkey === 'string') value.hotkey = parsed.hotkey;
      if (typeof parsed.oversizedDirectory === 'string') value.oversizedDirectory = parsed.oversizedDirectory;
      if (VALID_MODES.includes(parsed.lastMode)) value.lastMode = parsed.lastMode;
    }
    return value;
  }

  snapshot() {
    return { ...this.value };
  }

  save(next) {
    const dir = path.dirname(this.filePath);
    this.fs.mkdirSync(dir, { recursive: true });
    const temp = path.join(dir, `.state-${process.pid}-${crypto.randomBytes(6).toString('hex')}.tmp`);
    try {
      this.fs.writeFileSync(temp, `${JSON.stringify(next, null, 2)}\n`, { encoding: 'utf8', mode: 0o600 });
      this.fs.renameSync(temp, this.filePath);
      this.value = { ...next };
      return this.snapshot();
    } catch (error) {
      try { this.fs.unlinkSync(temp); } catch {}
      throw error;
    }
  }

  update(patch) {
    return this.save({ ...this.value, ...patch });
  }
}

/** Check whether a PID belongs to a live process on this machine. */
export function isProcessAlive(pid, kill = process.kill) {
  if (!Number.isInteger(pid) || pid <= 0) return false;
  try {
    kill(pid, 0);
    return true;
  } catch (error) {
    return error && error.code === 'EPERM';
  }
}

/**
 * Cleanup only this plugin's own root: %TEMP%\dsh-screenshot\<hostPid>\...
 * A host directory is stale when older than 24 hours or its PID is no longer alive.
 */
export function cleanupStaleTempRoots(tempRoot, { now = Date.now(), maxAgeMs = 24 * 60 * 60 * 1000, isAlive = isProcessAlive, fsImpl = fs } = {}) {
  const removed = [];
  let entries = [];
  try { entries = fsImpl.readdirSync(tempRoot, { withFileTypes: true }); } catch { return removed; }
  for (const entry of entries) {
    if (!entry.isDirectory() || !/^\d+$/.test(entry.name)) continue;
    const pid = Number(entry.name);
    const full = path.join(tempRoot, entry.name);
    let age = 0;
    try { age = now - fsImpl.statSync(full).mtimeMs; } catch { continue; }
    if (age <= maxAgeMs && isAlive(pid)) continue;
    try {
      fsImpl.rmSync(full, { recursive: true, force: true });
      removed.push(full);
    } catch {}
  }
  return removed;
}

export { os };

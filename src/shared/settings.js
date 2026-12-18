import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import crypto from 'node:crypto';
import { parseAccelerator } from './accelerator.js';

export const DEFAULT_HOTKEY = 'Alt+A';
export const DEFAULT_LAST_MODE = 'rectangle';
export const VALID_MODES = ['rectangle', 'fullscreen', 'circle', 'long'];

const TZ = new Date();

function settingError(code, message, cause) {
  const error = new Error(message);
  error.code = code;
  if (cause !== undefined) error.cause = cause;
  return error;
}

function expandTilde(value, homedir) {
  if (value === '~') return homedir;
  if (value.startsWith('~\\') || value.startsWith('~/')) return path.join(homedir, value.slice(2));
  return value;
}

function expandEnvironment(value, env) {
  return value.replace(/%([^%]+)%/g, (whole, name) => {
    const replacement = env[name];
    return typeof replacement === 'string' ? replacement : whole;
  });
}

/** Resolve DSH home by the same documented rule: nonblank $DSH_HOME, else ~/.dsh. */
export function resolveDshHome({ env = process.env, homedir = os.homedir() } = {}) {
  const configured = typeof env.DSH_HOME === 'string' ? env.DSH_HOME.trim() : '';
  if (configured !== '') return path.resolve(expandTilde(configured, homedir));
  return path.resolve(homedir, '.dsh');
}

export function defaultOversizedDirectory(homedir = os.homedir()) {
  return path.resolve(homedir, 'Pictures', 'DSH Screenshots');
}

/**
 * Validate and normalize a local absolute directory. Relative and network paths are refused.
 * @returns {string} normalized absolute local path.
 */
export function normalizeOversizedDirectory(input, { homedir = os.homedir(), env = process.env } = {}) {
  if (typeof input !== 'string') throw settingError('INVALID_SETTING', 'Folder path must be a string');
  let value = input.trim();
  if (value === '') throw settingError('INVALID_SETTING', 'Folder path cannot be empty');
  if (value.includes('\0')) throw settingError('INVALID_SETTING', 'Folder path contains a NUL character');
  if (value.length > 1024) throw settingError('INVALID_SETTING', 'Folder path is too long');
  value = expandEnvironment(expandTilde(value, homedir), env);
  if (/^[\\/]{2}/.test(value)) throw settingError('INVALID_SETTING', 'Network paths are not accepted');
  if (!/^[A-Za-z]:[\\/]/.test(value)) throw settingError('INVALID_SETTING', 'Folder path must be an absolute local path');
  const normalized = path.win32.normalize(value);
  if (!/^[A-Za-z]:\\/.test(normalized)) throw settingError('INVALID_SETTING', 'Folder path must be an absolute local path');
  const canonical = normalized[0].toUpperCase() + normalized.slice(1);
  if (/^[A-Za-z]:\\$/.test(canonical)) return canonical.toUpperCase();
  return canonical.replace(/\\+$/, '');
}

/** Create/verify a directory and perform a real exclusive-write probe. */
export function validateAndPrepareDirectory(input, { fsImpl = fs, homedir = os.homedir(), env = process.env } = {}) {
  const normalized = normalizeOversizedDirectory(input, { homedir, env });
  const probe = path.join(normalized, `.dsh-screenshot-write-probe-${process.pid}-${crypto.randomBytes(4).toString('hex')}.tmp`);
  try {
    fsImpl.mkdirSync(normalized, { recursive: true });
    const fd = fsImpl.openSync(probe, 'wx');
    try {
      fsImpl.writeFileSync(fd, 'dsh-screenshot-write-probe');
    } finally {
      fsImpl.closeSync(fd);
    }
    fsImpl.unlinkSync(probe);
    return normalized;
  } catch (error) {
    try { fsImpl.unlinkSync(probe); } catch {}
    throw settingError('DIRECTORY_NOT_WRITABLE', `Folder is not writable: ${error && error.message ? error.message : String(error)}`, error);
  }
}

export function validateHotkeySettings(input) {
  return parseAccelerator(input);
}

export function formatTimestamp(date = new Date()) {
  const pad = n => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())} ${pad(date.getHours())}-${pad(date.getMinutes())}-${pad(date.getSeconds())}`;
}

const WINDOWS_RESERVED = /^(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\..*)?$/i;

/** Remove Windows-illegal characters and reserved device names from one path component. */
export function sanitizeWindowsFileName(name) {
  let clean = String(name).replace(/[<>:"/\\|?*\u0000-\u001f]/g, '_').replace(/[. ]+$/g, '');
  if (clean === '') clean = 'Untitled';
  if (WINDOWS_RESERVED.test(clean.split('.')[0])) clean = `_${clean}`;
  return clean.slice(0, 200) || 'Untitled';
}

/** Choose "DSH Screenshot YYYY-MM-DD HH-mm-ss.png" with automatic " (2)" suffixes. */
export function uniqueScreenshotPath(directory, date = new Date(), { fsImpl = fs } = {}) {
  const stem = sanitizeWindowsFileName(`DSH Screenshot ${formatTimestamp(date)}`);
  for (let index = 1; index < 10000; index += 1) {
    const suffix = index === 1 ? '' : ` (${index})`;
    const candidate = path.join(directory, `${stem}${suffix}.png`);
    if (!fsImpl.existsSync(candidate)) return candidate;
  }
  throw settingError('SAVE_FAILED', 'Unable to allocate a unique screenshot file name');
}

export { settingError, TZ };

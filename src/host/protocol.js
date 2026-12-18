import { parseAccelerator } from '../shared/accelerator.js';
import { VALID_MODES } from '../shared/settings.js';

export class RpcError extends Error {
  constructor(code, message, details = {}) {
    super(message);
    this.name = 'RpcError';
    this.code = code;
    this.details = details;
  }
}

export function ok(value = {}) {
  return { ok: true, value };
}

export function fail(error) {
  if (error instanceof RpcError) {
    return { ok: false, error: { code: error.code, message: error.message, details: error.details ?? {} } };
  }
  const message = error && error.message ? error.message : String(error);
  const code = error && typeof error.code === 'string' && /^[A-Z][A-Z0-9_]+$/.test(error.code) ? error.code : 'INTERNAL';
  return { ok: false, error: { code, message, details: {} } };
}

export function isRecord(value) {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

export function validateCaptureId(id) {
  if (typeof id !== 'string' || !/^[A-Za-z0-9][A-Za-z0-9_-]{7,79}$/.test(id)) {
    throw new RpcError('ARTIFACT_EXPIRED', 'Invalid or expired capture id');
  }
  return id;
}

export function validateMode(mode) {
  if (typeof mode !== 'string' || !VALID_MODES.includes(mode)) {
    throw new RpcError('INVALID_SETTING', 'Invalid screenshot mode', { field: 'mode' });
  }
  return mode;
}

export function validateStartPayload(payload) {
  if (!isRecord(payload)) throw new RpcError('INVALID_SETTING', 'Start payload must be an object');
  const mode = validateMode(payload.mode);
  if (payload.origin !== 'dock') throw new RpcError('INVALID_SETTING', 'Client start origin must be dock');
  if (typeof payload.sessionId !== 'string' || payload.sessionId.trim() === '' || payload.sessionId.length > 200 || /[\u0000-\u001f]/.test(payload.sessionId)) {
    throw new RpcError('INVALID_SETTING', 'sessionId must be a non-empty printable string', { field: 'sessionId' });
  }
  return { mode, origin: 'dock', sessionId: payload.sessionId };
}

export function validateRegisterHotkeyPayload(payload) {
  if (!isRecord(payload) || typeof payload.accelerator !== 'string') {
    throw new RpcError('HOTKEY_INVALID', 'accelerator must be a string', { field: 'accelerator' });
  }
  const parsed = parseAccelerator(payload.accelerator);
  if (!parsed.ok) throw new RpcError('HOTKEY_INVALID', parsed.message, { field: 'accelerator' });
  return { accelerator: parsed.accelerator, parsed };
}

export function validateDirectoryPayload(payload) {
  if (!isRecord(payload) || typeof payload.path !== 'string') {
    throw new RpcError('INVALID_SETTING', 'path must be a string', { field: 'oversizedDirectory' });
  }
  return payload.path;
}

export function validatePickDirectoryPayload(payload) {
  if (payload === undefined || payload === null) return {};
  if (!isRecord(payload)) throw new RpcError('INVALID_SETTING', 'pick payload must be an object');
  if (payload.current !== undefined && typeof payload.current !== 'string') {
    throw new RpcError('INVALID_SETTING', 'current must be a string');
  }
  return payload.current === undefined ? {} : { current: payload.current };
}

export function validateAckPayload(payload) {
  if (!isRecord(payload)) throw new RpcError('INVALID_SETTING', 'ack payload must be an object');
  const id = validateCaptureId(payload.id);
  if (payload.outcome !== 'attached' && payload.outcome !== 'failed') {
    throw new RpcError('INVALID_SETTING', 'ack outcome must be attached or failed');
  }
  const normalized = { id, outcome: payload.outcome };
  if (payload.code !== undefined) {
    if (typeof payload.code !== 'string' || payload.code.length === 0 || payload.code.length > 64) {
      throw new RpcError('INVALID_SETTING', 'ack code must be a short string');
    }
    normalized.code = payload.code;
  }
  if (payload.attachedCount !== undefined) {
    if (!Number.isInteger(payload.attachedCount) || payload.attachedCount < 0 || payload.attachedCount > 1000) {
      throw new RpcError('INVALID_SETTING', 'attachedCount must be a non-negative integer');
    }
    normalized.attachedCount = payload.attachedCount;
  }
  return normalized;
}

export function validateArtifactPayload(payload) {
  if (!isRecord(payload)) throw new RpcError('INVALID_SETTING', 'artifact payload must be an object');
  const id = validateCaptureId(payload.id);
  let index;
  if (payload.index !== undefined) {
    if (!Number.isInteger(payload.index) || payload.index < 0) {
      throw new RpcError('ARTIFACT_EXPIRED', 'Artifact index must be a non-negative integer');
    }
    index = payload.index;
  }
  return index === undefined ? { id } : { id, index };
}

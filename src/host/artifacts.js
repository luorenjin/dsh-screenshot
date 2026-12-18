import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { RpcError, isRecord, validateCaptureId, validateMode } from './protocol.js';
import { formatTimestamp } from '../shared/settings.js';
import { DEFAULT_SAFE_BUDGET, effectiveSafeBudget, isSafeSingle } from '../shared/budget.js';
export { formatTimestamp, DEFAULT_SAFE_BUDGET, effectiveSafeBudget, isSafeSingle };

export function ensureInside(baseDirectory, candidate) {
  if (typeof candidate !== 'string' || candidate.includes('\0')) return false;
  const base = path.resolve(baseDirectory);
  const target = path.resolve(candidate);
  const relative = path.relative(base, target);
  return relative !== '' && !relative.startsWith('..') && !path.isAbsolute(relative);
}

export async function sha256File(filePath, fsImpl = fs) {
  return await new Promise((resolve, reject) => {
    const hash = crypto.createHash('sha256');
    const stream = fsImpl.createReadStream(filePath);
    stream.on('error', reject);
    stream.on('data', chunk => hash.update(chunk));
    stream.on('end', () => resolve(hash.digest('hex')));
  });
}

function expectString(value, field, max = 4000) {
  if (typeof value !== 'string' || value.length > max) {
    throw new RpcError('HELPER_UNAVAILABLE', `Helper event field ${field} is invalid`);
  }
  return value;
}

async function verifyFile(entry, captureDirectory, expected) {
  if (!isRecord(entry)) throw new RpcError('HELPER_UNAVAILABLE', 'Helper file descriptor is invalid');
  const filePath = expectString(entry.path ?? entry.pngPath, 'path');
  if (!ensureInside(captureDirectory, filePath)) throw new RpcError('HELPER_UNAVAILABLE', 'Helper path escapes the capture temporary directory');
  const bytes = entry.bytes;
  if (!Number.isInteger(bytes) || bytes <= 0) throw new RpcError('HELPER_UNAVAILABLE', 'Helper file size is invalid');
  const sha256 = expectString(entry.sha256, 'sha256', 64).toLowerCase();
  if (!/^[a-f0-9]{64}$/.test(sha256)) throw new RpcError('HELPER_UNAVAILABLE', 'Helper sha256 is invalid');
  let stat;
  try { stat = fs.statSync(filePath); } catch { throw new RpcError('HELPER_UNAVAILABLE', 'Helper result file is missing'); }
  if (!stat.isFile() || stat.size !== bytes) throw new RpcError('HELPER_UNAVAILABLE', 'Helper result file size does not match');
  if (expected && bytes !== expected.bytes) throw new RpcError('HELPER_UNAVAILABLE', 'Helper result byte count mismatch');
  const actual = await sha256File(filePath);
  if (actual !== sha256) throw new RpcError('HELPER_UNAVAILABLE', 'Helper result sha256 mismatch');
  const width = Number(entry.width);
  const height = Number(entry.height);
  if (!Number.isInteger(width) || !Number.isInteger(height) || width <= 0 || height <= 0) {
    throw new RpcError('HELPER_UNAVAILABLE', 'Helper image dimensions are invalid');
  }
  return { path: path.resolve(filePath), width, height, bytes, sha256 };
}

/**
 * Validate one completed helper event against the controlled capture directory.
 * Returns a normalized result descriptor; it never trusts paths or hashes from stdio.
 */
export async function validateCompletedEvent(event, { captureDirectory, maxSlices = 20, fsImpl = fs } = {}) {
  if (!isRecord(event)) throw new RpcError('HELPER_UNAVAILABLE', 'Completed event must be an object');
  const id = validateCaptureId(event.captureId);
  const mode = validateMode(event.mode);
  const width = Number(event.width);
  const height = Number(event.height);
  if (!Number.isInteger(width) || !Number.isInteger(height) || width <= 0 || height <= 0 || width > 100000 || height > 100000) {
    throw new RpcError('HELPER_UNAVAILABLE', 'Completed dimensions are invalid');
  }
  if (!['ok', 'failed'].includes(event.clipboard)) throw new RpcError('HELPER_UNAVAILABLE', 'Completed clipboard status is invalid');
  if (typeof event.deliverable !== 'boolean' || typeof event.oversized !== 'boolean') {
    throw new RpcError('HELPER_UNAVAILABLE', 'Completed deliverability flags are invalid');
  }
  let failure;
  if (event.failure !== undefined && event.failure !== null) {
    if (!isRecord(event.failure) || typeof event.failure.code !== 'string' || typeof event.failure.message !== 'string') {
      throw new RpcError('HELPER_UNAVAILABLE', 'Completed failure descriptor is invalid');
    }
    failure = { code: event.failure.code.slice(0, 64), message: event.failure.message.slice(0, 1000) };
  }
  if (!event.deliverable && !failure) throw new RpcError('HELPER_UNAVAILABLE', 'Non-deliverable result needs a failure descriptor');
  const clipboardError = event.clipboardError === undefined ? undefined : expectString(event.clipboardError, 'clipboardError', 1000);
  const savedPath = event.savedPath === undefined ? undefined : expectString(event.savedPath, 'savedPath', 1024);
  if (savedPath !== undefined && !/^[A-Za-z]:\\/.test(savedPath)) throw new RpcError('HELPER_UNAVAILABLE', 'Saved path must be an absolute local path');
  const warnings = Array.isArray(event.warnings) ? event.warnings.slice(0, 10).map(w => {
    if (typeof w === 'string') return { code: 'WARNING', message: w.slice(0, 800) };
    if (isRecord(w) && typeof w.code === 'string' && typeof w.message === 'string') return { code: w.code.slice(0, 64), message: w.message.slice(0, 800) };
    return null;
  }).filter(Boolean) : [];
  if (!captureDirectory) throw new RpcError('HELPER_UNAVAILABLE', 'Missing capture directory');
  const png = await verifyFile({ path: event.pngPath, width, height, bytes: event.bytes, sha256: event.sha256 }, captureDirectory, null);
  let slices = [];
  if (event.deliverable && event.oversized) {
    if (!Array.isArray(event.slices) || event.slices.length === 0) throw new RpcError('HELPER_UNAVAILABLE', 'Oversized deliverable result has no slices');
    if (event.slices.length > maxSlices) throw new RpcError('HELPER_UNAVAILABLE', 'Helper returned too many slices');
    for (let i = 0; i < event.slices.length; i += 1) {
      const slice = event.slices[i];
      if (!isRecord(slice) || slice.index !== i) throw new RpcError('HELPER_UNAVAILABLE', 'Helper slices are not contiguous');
      if (slice.width !== width) throw new RpcError('HELPER_UNAVAILABLE', 'Helper slice width mismatch');
      const file = await verifyFile(slice, captureDirectory, null);
      if (file.height > height) throw new RpcError('HELPER_UNAVAILABLE', 'Helper slice height exceeds full image');
      slices.push(file);
    }
  } else if (event.slices !== undefined && event.slices !== null && !Array.isArray(event.slices)) {
    throw new RpcError('HELPER_UNAVAILABLE', 'Completed slices field is invalid');
  }
  return {
    captureId: id,
    mode,
    width,
    height,
    png,
    clipboard: event.clipboard,
    clipboardError,
    oversized: event.oversized,
    savedPath,
    slices: event.deliverable && event.oversized ? slices : [],
    warnings,
    deliverable: event.deliverable,
    failure,
    fsImpl,
  };
}

/** Validate planned attachments against DSH's live attachments service, if present. */
export async function validateWithAttachments(descriptor, attachments, artifactNames) {
  if (!attachments || typeof attachments.validateImage !== 'function') return { ok: true };
  const files = descriptor.deliverable && descriptor.oversized
    ? descriptor.slices.map((file, i) => ({ file, name: artifactNames.slices[i] }))
    : [{ file: descriptor.png, name: artifactNames.full }];
  try {
    for (const { file, name } of files) {
      const data = await fs.promises.readFile(file.path);
      if (data.length !== file.bytes || crypto.createHash('sha256').update(data).digest('hex') !== file.sha256) {
        return { ok: false, code: 'ARTIFACT_EXPIRED', message: 'Result file changed before DSH validation' };
      }
      await attachments.validateImage({ data: new Uint8Array(data.buffer, data.byteOffset, data.byteLength), mediaType: 'image/png', name });
    }
    if (attachments.imageLimits) {
      const limits = attachments.imageLimits;
      if (files.length > limits.maxImagesPerMessage) {
        return { ok: false, code: 'TOO_MANY_TILES', message: `DSH allows at most ${limits.maxImagesPerMessage} images per message` };
      }
      const total = files.reduce((sum, item) => sum + item.file.bytes, 0);
      if (total > limits.maxMessageImageBytes) {
        return { ok: false, code: 'UNSPLITABLE_WIDTH', message: 'Tiles exceed the runtime message image byte limit' };
      }
    }
    return { ok: true };
  } catch (error) {
    return { ok: false, code: 'ATTACH_FAILED', message: error && error.message ? error.message : String(error) };
  }
}

export function computeArtifactNames(descriptor, createdAt = new Date()) {
  const stem = `DSH Screenshot ${formatTimestamp(createdAt)} ${descriptor.mode}`;
  const total = descriptor.oversized && descriptor.slices.length > 0 ? descriptor.slices.length : 0;
  const pad = Math.max(2, String(total).length);
  return {
    full: `${stem}.png`,
    slices: Array.from({ length: total }, (_, i) => `${stem} ${String(i + 1).padStart(pad, '0')}-of-${String(total).padStart(pad, '0')}.png`),
  };
}

export function publicPending(record) {
  return {
    id: record.id,
    kind: record.kind,
    origin: record.origin,
    createdAt: record.createdAt,
    clipboard: record.clipboard,
    retryable: record.retryable,
    deliverable: record.deliverable,
    oversized: record.oversized,
    ...(record.notice ? { notice: record.notice } : {}),
    ...(record.clipboardError ? { clipboardError: record.clipboardError } : {}),
    ...(record.savedPath ? { savedPath: record.savedPath } : {}),
    ...(record.temporaryPath ? { temporaryPath: record.temporaryPath } : {}),
    ...(record.failure ? { failure: record.failure } : {}),
    ...(record.warnings && record.warnings.length > 0 ? { warnings: record.warnings } : {}),
    ...(record.sliceCount !== undefined ? { sliceCount: record.sliceCount } : {}),
    ...(record.width !== undefined ? { width: record.width, height: record.height } : {}),
  };
}

export function artifactResponse(record, index, fsImpl = fs) {
  const fullArtifact = record.slices.length > 0 && index === undefined;
  let file;
  let name;
  if (fullArtifact) {
    if (!record.artifacts.full) throw new RpcError('ARTIFACT_EXPIRED', 'No complete image is available for this result');
    file = record.artifacts.full;
    name = record.artifactNames.full;
  } else {
    const at = index === undefined ? 0 : index;
    file = record.slices.length > 0 ? record.slices[at] : (at === 0 ? record.png : undefined);
    if (at === 0 && record.slices.length === 0) name = record.artifactNames.full;
    else if (file) name = record.artifactNames.slices[at];
    if (!file || !name) throw new RpcError('ARTIFACT_EXPIRED', 'Artifact index is out of range');
  }
  let bytes;
  try { bytes = fsImpl.readFileSync(file.path); } catch { throw new RpcError('ARTIFACT_EXPIRED', 'Artifact is no longer available'); }
  if (bytes.length !== file.bytes || crypto.createHash('sha256').update(bytes).digest('hex') !== file.sha256) {
    throw new RpcError('ARTIFACT_EXPIRED', 'Artifact integrity check failed');
  }
  return {
    value: { name, mime: 'image/png', width: file.width, height: file.height, sha256: file.sha256, bytes: null },
    bytes: new Uint8Array(bytes.buffer, bytes.byteOffset, bytes.byteLength),
  };
}

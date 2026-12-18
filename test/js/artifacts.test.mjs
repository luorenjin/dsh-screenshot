import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { ensureInside, validateCompletedEvent, computeArtifactNames, publicPending, artifactResponse } from '../../src/host/artifacts.js';

const testRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '.tmp');

function makeCapture() {
  fs.mkdirSync(testRoot, { recursive: true });
  const base = fs.mkdtempSync(path.join(testRoot, 'capture-'));
  const dir = path.join(base, 'capture-12345678');
  fs.mkdirSync(dir, { recursive: true });
  const full = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/p9sAAAAASUVORK5CYII=', 'base64');
  const fullPath = path.join(dir, 'result.png');
  fs.writeFileSync(fullPath, full);
  const sha = crypto.createHash('sha256').update(full).digest('hex');
  return { base, dir, full, fullPath, sha };
}

test('artifact path containment blocks traversal and arbitrary paths', () => {
  const base = path.resolve('C:\\Users\\tester\\Temp\\capture-1');
  assert.equal(ensureInside(base, path.join(base, 'result.png')), true);
  assert.equal(ensureInside(base, path.join(base, '..', 'capture-2', 'result.png')), false);
  assert.equal(ensureInside(base, 'C:\\Windows\\win.ini'), false);
  assert.equal(ensureInside(base, base), false);
  assert.equal(ensureInside(base, ''), false);
});

test('completed helper event is validated by path, size and sha256', async () => {
  const ctx = makeCapture();
  try {
    const event = {
      type: 'completed', captureId: 'capture-12345678', mode: 'rectangle', width: 1, height: 1,
      bytes: ctx.full.length, sha256: ctx.sha, pngPath: ctx.fullPath, clipboard: 'ok',
      oversized: false, slices: [], warnings: [], deliverable: true,
    };
    const descriptor = await validateCompletedEvent(event, { captureDirectory: ctx.dir });
    assert.equal(descriptor.captureId, 'capture-12345678');
    assert.equal(descriptor.mode, 'rectangle');
    assert.equal(descriptor.png.path, path.resolve(ctx.fullPath));
    assert.deepEqual(descriptor.slices, []);
    await assert.rejects(validateCompletedEvent({ ...event, sha256: '0'.repeat(64) }, { captureDirectory: ctx.dir }), error => error.code === 'HELPER_UNAVAILABLE');
    await assert.rejects(validateCompletedEvent({ ...event, bytes: 999999 }, { captureDirectory: ctx.dir }), error => error.code === 'HELPER_UNAVAILABLE');
    const outside = path.join(ctx.base, 'outside.png');
    fs.writeFileSync(outside, ctx.full);
    await assert.rejects(validateCompletedEvent({ ...event, pngPath: outside }, { captureDirectory: ctx.dir }), error => error.code === 'HELPER_UNAVAILABLE');
    await assert.rejects(validateCompletedEvent({ ...event, deliverable: false, failure: undefined }, { captureDirectory: ctx.dir }), error => error.code === 'HELPER_UNAVAILABLE');
    await assert.rejects(validateCompletedEvent({ ...event, captureId: '../bad' }, { captureDirectory: ctx.dir }), error => error.code === 'ARTIFACT_EXPIRED');
  } finally {
    fs.rmSync(ctx.base, { recursive: true, force: true });
  }
});

test('slices are contiguous, all verified, and names are ordered', async () => {
  const ctx = makeCapture();
  try {
    const slice1 = path.join(ctx.dir, 'slice-01.png');
    const slice2 = path.join(ctx.dir, 'slice-02.png');
    fs.writeFileSync(slice1, ctx.full);
    fs.writeFileSync(slice2, ctx.full);
    const event = {
      captureId: 'capture-12345678', mode: 'long', width: 1, height: 2, bytes: ctx.full.length, sha256: ctx.sha, pngPath: ctx.fullPath,
      clipboard: 'ok', oversized: true, deliverable: true, warnings: [],
      slices: [
        { index: 0, path: slice1, width: 1, height: 1, bytes: ctx.full.length, sha256: ctx.sha },
        { index: 1, path: slice2, width: 1, height: 1, bytes: ctx.full.length, sha256: ctx.sha },
      ],
    };
    const descriptor = await validateCompletedEvent(event, { captureDirectory: ctx.dir });
    assert.equal(descriptor.slices.length, 2);
    const names = computeArtifactNames(descriptor, new Date(2026, 11, 17, 12, 34, 56));
    assert.equal(names.full, 'DSH Screenshot 2026-12-17 12-34-56 long.png');
    assert.deepEqual(names.slices, ['DSH Screenshot 2026-12-17 12-34-56 long 01-of-02.png', 'DSH Screenshot 2026-12-17 12-34-56 long 02-of-02.png']);
    await assert.rejects(validateCompletedEvent({ ...event, slices: [{ ...event.slices[0], index: 1 }] }, { captureDirectory: ctx.dir }), error => error.code === 'HELPER_UNAVAILABLE');
    await assert.rejects(validateCompletedEvent({ ...event, slices: [] }, { captureDirectory: ctx.dir }), error => error.code === 'HELPER_UNAVAILABLE');
    fs.writeFileSync(slice1, Buffer.from('tampered'));
    await assert.rejects(validateCompletedEvent(event, { captureDirectory: ctx.dir }), error => error.code === 'HELPER_UNAVAILABLE');
  } finally {
    fs.rmSync(ctx.base, { recursive: true, force: true });
  }
});

test('artifact RPC data and public pending do not leak internal paths', () => {
  const ctx = makeCapture();
  try {
    const record = {
      id: 'capture-12345678', kind: 'long', origin: 'dock', createdAt: new Date().toISOString(), clipboard: 'ok', retryable: true,
      deliverable: true, oversized: true, savedPath: 'C:\\Users\\tester\\Pictures\\DSH Screenshots\\original.png',
      width: 1, height: 2, slices: [{ path: ctx.fullPath, width: 1, height: 1, bytes: ctx.full.length, sha256: ctx.sha }],
      png: { path: ctx.fullPath, width: 1, height: 2, bytes: ctx.full.length, sha256: ctx.sha },
      artifacts: { full: { path: ctx.fullPath, width: 1, height: 2, bytes: ctx.full.length, sha256: ctx.sha } },
      artifactNames: { full: 'full.png', slices: ['tile-01.png'] }, temporaryPath: ctx.fullPath,
    };
    const slice = artifactResponse(record, 0);
    assert.equal(slice.value.name, 'tile-01.png');
    assert.equal(slice.value.mime, 'image/png');
    assert.equal(slice.value.bytes, null);
    assert.ok(slice.bytes instanceof Uint8Array);
    assert.equal(slice.bytes.length, ctx.full.length);
    const full = artifactResponse(record, undefined);
    assert.equal(full.value.name, 'full.png');
    assert.throws(() => artifactResponse(record, 1), error => error.code === 'ARTIFACT_EXPIRED');
    const pub = publicPending(record);
    assert.equal(JSON.stringify(pub).includes(ctx.fullPath), false);
    assert.equal(pub.savedPath, record.savedPath);
    assert.equal(pub.sliceCount, undefined);
  } finally {
    fs.rmSync(ctx.base, { recursive: true, force: true });
  }
});

import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import {
  resolveDshHome, defaultOversizedDirectory, normalizeOversizedDirectory, validateAndPrepareDirectory,
  uniqueScreenshotPath, sanitizeWindowsFileName, formatTimestamp, DEFAULT_HOTKEY,
} from '../../src/shared/settings.js';
import {
  DEFAULT_SAFE_BUDGET, effectiveSafeBudget, isSafeSingle, planSlices, buildSliceRanges, overlapForSliceHeight,
} from '../../src/shared/budget.js';

const testRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '.tmp');

test('DSH home and default save routes follow the SPEC', () => {
  assert.equal(DEFAULT_HOTKEY, 'Alt+A');
  assert.equal(resolveDshHome({ env: {}, homedir: 'C:\\Users\\tester' }), path.resolve('C:\\Users\\tester', '.dsh'));
  assert.equal(resolveDshHome({ env: { DSH_HOME: '  D:\\Harness Home  ' }, homedir: 'C:\\Users\\tester' }), path.resolve('D:\\Harness Home'));
  assert.equal(resolveDshHome({ env: { DSH_HOME: '~/custom' }, homedir: 'C:\\Users\\tester' }), path.resolve('C:\\Users\\tester', 'custom'));
  assert.equal(defaultOversizedDirectory('C:\\Users\\tester'), path.resolve('C:\\Users\\tester', 'Pictures', 'DSH Screenshots'));
});

test('directory validation accepts local absolute paths and rejects relative/UNC/network', () => {
  const opts = { homedir: 'C:\\Users\\tester', env: {} };
  assert.equal(normalizeOversizedDirectory('c:/shots/../pics/', opts), 'C:\\pics');
  assert.equal(normalizeOversizedDirectory('C:\\', opts), 'C:\\');
  for (const bad of ['', 'shots', '..\\shots', '\\\\server\\share\\shots', '//server/share', '/tmp/shots', 'C:relative']) {
    assert.throws(() => normalizeOversizedDirectory(bad, opts), error => error.code === 'INVALID_SETTING', bad);
  }
});

test('directory save performs mkdir and a real write probe', () => {
  fs.mkdirSync(testRoot, { recursive: true });
  const base = fs.mkdtempSync(path.join(testRoot, 'dir-'));
  try {
    const target = path.join(base, 'nested', 'shots');
    const normalized = validateAndPrepareDirectory(target);
    assert.equal(normalized, target);
    assert.equal(fs.existsSync(target), true);
    assert.deepEqual(fs.readdirSync(target), []);
    const fakeFs = {
      mkdirSync() { throw new Error('access denied by injected probe'); },
      unlinkSync() {},
    };
    assert.throws(() => validateAndPrepareDirectory('C:\\shots', { fsImpl: fakeFs }), error => error.code === 'DIRECTORY_NOT_WRITABLE' && /access denied/.test(error.message));
  } finally {
    fs.rmSync(base, { recursive: true, force: true });
  }
});

test('screenshot filename sanitization and timestamp suffixing', () => {
  assert.equal(sanitizeWindowsFileName('a<b>c:d"e/f\\g|h?i*'), 'a_b_c_d_e_f_g_h_i_');
  assert.equal(sanitizeWindowsFileName('CON'), '_CON');
  assert.equal(formatTimestamp(new Date(2026, 11, 17, 9, 5, 7)), '2026-12-17 09-05-07');
  const base = fs.mkdtempSync(path.join(fs.mkdirSync(testRoot, { recursive: true }) ?? testRoot, 'names-'));
  try {
    const date = new Date(2026, 11, 17, 12, 34, 56);
    const first = uniqueScreenshotPath(base, date);
    assert.equal(path.basename(first), 'DSH Screenshot 2026-12-17 12-34-56.png');
    fs.writeFileSync(first, 'x');
    const second = uniqueScreenshotPath(base, date);
    assert.equal(path.basename(second), 'DSH Screenshot 2026-12-17 12-34-56 (2).png');
    fs.writeFileSync(second, 'x');
    assert.equal(path.basename(uniqueScreenshotPath(base, date)), 'DSH Screenshot 2026-12-17 12-34-56 (3).png');
  } finally {
    fs.rmSync(base, { recursive: true, force: true });
  }
});

test('safe single-image budget clamps to the stricter runtime limits', () => {
  assert.deepEqual(effectiveSafeBudget(null), DEFAULT_SAFE_BUDGET);
  const tight = effectiveSafeBudget({ maxImagePixels: 1000000, maxImageDimension: 4000, maxImageBytes: 2000000, maxImagesPerMessage: 8, maxMessageImageBytes: 5000000 });
  assert.deepEqual(tight, { maxPixels: 1000000, maxDimension: 4000, maxBytes: 2000000, maxImagesPerMessage: 8, maxMessageImageBytes: 5000000 });
  const loose = effectiveSafeBudget({ maxImagePixels: 99999999, maxImageDimension: 99999, maxImageBytes: 99999999, maxImagesPerMessage: 99, maxMessageImageBytes: 999999999 });
  assert.deepEqual(loose, DEFAULT_SAFE_BUDGET);
  assert.equal(isSafeSingle({ width: 2048, height: 2048, byteLength: 4194304 }), true);
  assert.equal(isSafeSingle({ width: 2049, height: 2048, byteLength: 1 }), false);
  assert.equal(isSafeSingle({ width: 8192, height: 512, byteLength: 4194304 }), true);
  assert.equal(isSafeSingle({ width: 8193, height: 100, byteLength: 1 }), false);
  assert.equal(isSafeSingle({ width: 100, height: 100, byteLength: 4194305 }), false);
});

test('slice planning keeps overlap, safe budgets, and respects the 20-tile cap', () => {
  assert.equal(overlapForSliceHeight(2000), 64);
  assert.equal(overlapForSliceHeight(100), 25);
  const ranges = buildSliceRanges(6000, 1000);
  assert.equal(ranges[0].start, 0);
  assert.equal(ranges[ranges.length - 1].start + 1000, 6000);
  for (let i = 1; i < ranges.length; i += 1) {
    const overlap = ranges[i - 1].start + ranges[i - 1].height - ranges[i].start;
    assert.ok(overlap >= 64, `overlap ${overlap}`);
  }
  const geometric = planSlices({ width: 800, height: 6000, budget: { ...DEFAULT_SAFE_BUDGET, maxImagesPerMessage: 20 } });
  assert.equal(geometric.ok, true);
  assert.ok(geometric.ranges.length <= 20);
  const limited = planSlices({ width: 800, height: 60000, budget: { ...DEFAULT_SAFE_BUDGET, maxImagesPerMessage: 2 } });
  assert.equal(limited.ok, false);
  assert.equal(limited.code, 'TOO_MANY_TILES');
  const tooWide = planSlices({ width: 9000, height: 1000 });
  assert.equal(tooWide.code, 'UNSPLITABLE_WIDTH');
  const adaptive = planSlices({
    width: 1000,
    height: 25000,
    minReadableHeight: 64,
    budget: { ...DEFAULT_SAFE_BUDGET, maxImagesPerMessage: 20 },
    measureSlice: (_start, height) => height * 2200,
  });
  assert.equal(adaptive.ok, true);
  assert.ok(adaptive.sliceHeight <= Math.floor(DEFAULT_SAFE_BUDGET.maxBytes / 2200));
  assert.ok(adaptive.ranges.every(range => range.height === adaptive.sliceHeight));
  const impossibleBytes = planSlices({
    width: 1000,
    height: 25000,
    minReadableHeight: 64,
    measureSlice: (_start, height) => height * 1000000,
  });
  assert.equal(impossibleBytes.ok, false);
  assert.equal(impossibleBytes.code, 'UNSPLITABLE_WIDTH');
});

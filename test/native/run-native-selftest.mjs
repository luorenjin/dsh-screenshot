// Runs the native --selftest from a %TEMP% copy and reports its checks.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const exe = path.join(root, 'bin', 'win-x64', 'dsh-screenshot-helper.exe');
assert.ok(fs.existsSync(exe), 'Native helper missing. Run: npm run build:native');
const tempExe = path.join(os.tmpdir(), `dsh-screenshot-helper-selftest-${process.pid}.exe`);
fs.copyFileSync(exe, tempExe);
try {
  const result = spawnSync(tempExe, ['--selftest'], { encoding: 'utf8', windowsHide: true, timeout: 120000 });
  const report = JSON.parse(result.stdout.trim().split(/\r?\n/).at(-1));
  const failed = report.checks.filter(check => !check.ok);
  console.log(`native selftest: ${report.checks.length - failed.length}/${report.checks.length} checks passed`);
  for (const check of failed) console.error(`FAILED ${check.name}: ${check.detail || ''}`);
  fs.mkdirSync(path.join(root, 'test', 'native'), { recursive: true });
  fs.writeFileSync(path.join(root, 'test', 'native', 'selftest-output.json'), JSON.stringify(report, null, 2));
  assert.equal(result.status, 0);
  assert.equal(report.ok, true);
  assert.equal(failed.length, 0);
} finally {
  try { fs.unlinkSync(tempExe); } catch {}
}

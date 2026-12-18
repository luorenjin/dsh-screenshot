// Regression guard: the stdio message-pump helper must not create a visible WinForms window.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import readline from 'node:readline';
import { spawn, spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const sourceExe = path.join(root, 'bin', 'win-x64', 'dsh-screenshot-helper.exe');
assert.ok(fs.existsSync(sourceExe), 'Build the native helper first');
const runDir = path.join(root, 'test', '.tmp', `audit-${process.pid}-${Date.now()}`);
fs.mkdirSync(runDir, { recursive: true });
const tempExe = path.join(os.tmpdir(), `dsh-screenshot-helper-audit-${process.pid}.exe`);
fs.copyFileSync(sourceExe, tempExe);
const tempRoot = path.join(runDir, 'temp-root');
const oversized = path.join(runDir, 'oversized');
fs.mkdirSync(oversized, { recursive: true });
const child = spawn(tempExe, [
  '--parent-pid', String(process.pid), '--dsh-pid', String(process.pid), '--dsh-exe', process.execPath,
  '--temp-root', tempRoot, '--hotkey', 'Ctrl+Alt+Shift+F11', '--oversized-dir', oversized, '--last-mode', 'rectangle',
], { stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true });
try {
  const ready = await new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error('helper did not become ready')), 5000);
    const rl = readline.createInterface({ input: child.stdout, crlfDelay: Infinity });
    rl.on('line', (line) => {
      if (!line.includes('"type":"ready"')) return;
      clearTimeout(timer);
      resolve(true);
    });
    child.once('exit', code => reject(new Error(`helper exited early with ${code}`)));
  });
  assert.equal(ready, true);
  const ps = path.join(process.env.SystemRoot || 'C:\\Windows', 'System32', 'WindowsPowerShell', 'v1.0', 'powershell.exe');
  const audit = spawnSync(ps, ['-NoProfile', '-Command', `$p = Get-Process -Id ${child.pid}; Write-Output ("HANDLE=" + $p.MainWindowHandle); Write-Output ("TITLE=" + $p.MainWindowTitle)`], { encoding: 'utf8', windowsHide: true });
  assert.equal(audit.status, 0, audit.stderr);
  assert.match(audit.stdout, /HANDLE=0\b/, `helper must not show a top-level window, got: ${audit.stdout.trim()}`);
  assert.match(audit.stdout, /TITLE=\s*$/m, `helper window title must be empty, got: ${audit.stdout.trim()}`);
  console.log(JSON.stringify({ ok: true, audit: audit.stdout.trim().split(/\r?\n/) }));
} finally {
  try { child.stdin.write(JSON.stringify({ type: 'shutdown' }) + '\n'); } catch {}
  await new Promise(resolve => {
    const timer = setTimeout(() => { try { child.kill(); } catch {} resolve(); }, 2000);
    child.once('exit', () => { clearTimeout(timer); resolve(); });
  });
  try { fs.unlinkSync(tempExe); } catch {}
  try { fs.rmSync(runDir, { recursive: true, force: true }); } catch {}
}

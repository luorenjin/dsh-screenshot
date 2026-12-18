// Portable Node wrapper around the .NET Framework 4.x C# compiler.
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const candidates = [
  process.env.CSC_EXE,
  'C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe',
  'C:\\Windows\\Microsoft.NET\\Framework\\v4.0.30319\\csc.exe',
].filter(Boolean);
const csc = candidates.find(candidate => fs.existsSync(candidate));
if (!csc) {
  console.error('C# compiler (csc.exe, .NET Framework 4.x) is required to build the native companion.');
  process.exit(1);
}
const sourceDir = path.join(root, 'native');
const outDir = path.join(root, 'bin', 'win-x64');
fs.mkdirSync(outDir, { recursive: true });
const sources = fs.readdirSync(sourceDir).filter(name => name.endsWith('.cs')).sort().map(name => path.join(sourceDir, name));
const outExe = path.join(outDir, 'dsh-screenshot-helper.exe');
const args = [
  '/nologo', '/target:winexe', '/optimize+', '/utf8output', '/codepage:65001', `/out:${outExe}`,
  '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll',
  ...sources,
];
const result = spawnSync(csc, args, { cwd: root, stdio: 'inherit', windowsHide: true });
if (result.status !== 0) process.exit(result.status ?? 1);
console.log(`Built ${path.relative(root, outExe)} (${fs.statSync(outExe).size} bytes)`);

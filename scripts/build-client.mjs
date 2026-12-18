import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const template = fs.readFileSync(path.join(root, 'src', 'client', 'app.js'), 'utf8');
const zh = JSON.parse(fs.readFileSync(path.join(root, 'locale', 'zh.json'), 'utf8'));
const en = JSON.parse(fs.readFileSync(path.join(root, 'locale', 'en.json'), 'utf8'));
delete zh.meta;
delete en.meta;
const acceleratorSource = fs.readFileSync(path.join(root, 'src', 'shared', 'accelerator.js'), 'utf8')
  .replace(/^export\s*\{[^}]*\};?\s*$/gm, '')
  .replace(/^export\s+/gm, '');
const output = template
  .replace('/*__ACCELERATOR__*/', acceleratorSource)
  .replace('__DICT_ZH__', JSON.stringify(zh))
  .replace('__DICT_EN__', JSON.stringify(en));
const target = path.join(root, 'client.js');
fs.writeFileSync(target, output, 'utf8');
console.log(`Built ${path.relative(root, target)} (${Buffer.byteLength(output)} bytes)`);

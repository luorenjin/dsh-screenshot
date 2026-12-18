import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { cleanupStaleTempRoots, AtomicJsonStore, isProcessAlive } from '../../src/host/state-store.js';
import { inject } from '../../index.js';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
const testRoot = path.join(root, 'test', '.tmp');

test('bundle manifest declares DSH metadata, exports, icon, client and engine', () => {
  const pkg = JSON.parse(fs.readFileSync(path.join(root, 'package.json'), 'utf8'));
  assert.equal(pkg.name, '@luorenjin/dsh-screenshot');
  assert.equal(pkg.version, '0.1.0');
  assert.equal(pkg.engines.dsh, '^0.3.0-rc.3');
  assert.equal(pkg.dsh.bundle.patch, './cordis.patch.yml');
  assert.equal(pkg.dsh.client.platform, 'web');
  assert.equal(pkg.dsh.client.immediately, true);
  for (const subpath of ['.', './client', './locale/*.json', './icon']) {
    assert.ok(pkg.exports[subpath], `missing export ${subpath}`);
    const target = pkg.exports[subpath];
    if (!target.includes('*')) assert.ok(fs.existsSync(path.join(root, target)), `missing export target ${target}`);
  }
  for (const file of ['index.js', 'client.js', 'cordis.patch.yml', 'icon.svg', 'locale/zh.json', 'locale/en.json', 'bin/win-x64/dsh-screenshot-helper.exe']) {
    assert.ok(fs.existsSync(path.join(root, file)), `missing ${file}`);
  }
  const patch = fs.readFileSync(path.join(root, 'cordis.patch.yml'), 'utf8');
  assert.match(patch, /id:\s*dsh-screenshot/);
  assert.match(patch, /name:\s*'@luorenjin\/dsh-screenshot'/);
  // rc.4 requires the WebServer provider for connection.rpc.handle; injecting only connection
  // starts the plugin too early and leaves the client on RPC_DISCONNECTED.
  assert.deepEqual([...inject].sort(), ['connection', 'webServer']);
});

test('icon is original SVG within the size limit and contains no active or raster content', () => {
  const icon = fs.readFileSync(path.join(root, 'icon.svg'), 'utf8');
  assert.ok(Buffer.byteLength(icon) <= 256 * 1024);
  assert.match(icon, /viewBox="0 0 36 36"/);
  assert.doesNotMatch(icon, /<script|<style|<image|<foreignObject|<text\b|onload=|onclick=/i);
  assert.match(icon, /<\/svg>\s*$/);
});

test('zh and en locale dictionaries have identical keys and localized plugin metadata', () => {
  const zh = JSON.parse(fs.readFileSync(path.join(root, 'locale', 'zh.json'), 'utf8'));
  const en = JSON.parse(fs.readFileSync(path.join(root, 'locale', 'en.json'), 'utf8'));
  assert.ok(zh.meta.title && zh.meta.description && en.meta.title && en.meta.description);
  const zhKeys = Object.keys(zh).filter(key => key !== 'meta').sort();
  const enKeys = Object.keys(en).filter(key => key !== 'meta').sort();
  assert.deepEqual(zhKeys, enKeys);
  assert.ok(zhKeys.length > 40);
  for (const key of ['entry.tooltip', 'entry.menuSettings', 'notice.hotkeyConflictTitle', 'notice.hotkeyConflict', 'notice.attach.title', 'notice.attach.detail.NO_ATTACH_TARGET', 'notice.success.title', 'error.LONG_NO_SCROLL', 'error.TOO_MANY_TILES', 'settings.hotkey.conflict']) {
    assert.ok(zh[key] && en[key], `missing locale key ${key}`);
  }
  for (const key of Object.keys(zh)) {
    if (typeof zh[key] === 'string') assert.equal(typeof en[key], 'string', `locale type mismatch at ${key}`);
  }
});

test('client module uses only React from the module table and exposes the three public slots', () => {
  const client = fs.readFileSync(path.join(root, 'client.js'), 'utf8');
  assert.match(client, /window\.__ModuleLoader__\.load\(\{\s*id: '@luorenjin\/dsh-screenshot'/);
  assert.match(client, /name: 'plugins\.bundle\.config',\s*key: '@luorenjin\/dsh-screenshot'/);
  const requires = [...client.matchAll(/require\('([^']+)'\)/g)].map(match => match[1]);
  assert.deepEqual([...new Set(requires)], ['react']);
  assert.match(client, /conversation\.composer\.dock/);
  assert.match(client, /shell\.overlay/);
  assert.match(client, /plugins\.bundle\.config/);
  assert.match(client, /id: 'dsh-screenshot-entry'/);
  assert.doesNotMatch(client, /react-dom|dsh-client-ui-primitives|@deepseek-ai\//);
});

test('host and client never register model tools, prompts, commands, or network requests', () => {
  const host = fs.readFileSync(path.join(root, 'index.js'), 'utf8') + fs.readFileSync(path.join(root, 'src', 'host', 'plugin.js'), 'utf8');
  const client = fs.readFileSync(path.join(root, 'client.js'), 'utf8');
  for (const forbidden of ['ctx.tools', 'ctx.systemPrompt', 'ctx.commands', 'createServer(', 'listen(', 'http.request', 'https.request', 'fetch(']) {
    assert.equal(host.includes(forbidden), false, `host contains forbidden ${forbidden}`);
  }
  for (const forbidden of ['ctx.tools', 'ctx.systemPrompt', 'ctx.commands', 'WebSocket(', 'fetch(', 'XMLHttpRequest', 'sendBeacon', 'localStorage']) {
    assert.equal(client.includes(forbidden), false, `client contains forbidden ${forbidden}`);
  }
});

test('stale temp cleanup only touches dead or older-than-24h numeric host directories', () => {
  fs.mkdirSync(testRoot, { recursive: true });
  const base = fs.mkdtempSync(path.join(testRoot, 'cleanup-'));
  try {
    const now = Date.now();
    const aliveRecent = path.join(base, '1001');
    const deadRecent = path.join(base, '1002');
    const aliveOld = path.join(base, '1003');
    const notOurs = path.join(base, 'other-app');
    for (const dir of [aliveRecent, deadRecent, aliveOld, notOurs]) fs.mkdirSync(path.join(dir, 'capture'), { recursive: true });
    fs.utimesSync(aliveRecent, new Date(now - 1000), new Date(now - 1000));
    fs.utimesSync(deadRecent, new Date(now - 1000), new Date(now - 1000));
    fs.utimesSync(aliveOld, new Date(now - 25 * 60 * 60 * 1000), new Date(now - 25 * 60 * 60 * 1000));
    const removed = cleanupStaleTempRoots(base, { now, isAlive: pid => pid === 1001 || pid === 1003 });
    assert.equal(fs.existsSync(aliveRecent), true);
    assert.equal(fs.existsSync(deadRecent), false);
    assert.equal(fs.existsSync(aliveOld), false);
    assert.equal(fs.existsSync(notOurs), true);
    assert.equal(removed.length, 2);
    assert.equal(isProcessAlive(process.pid), true);
    assert.equal(isProcessAlive(99999999), false);
  } finally {
    fs.rmSync(base, { recursive: true, force: true });
  }
});

test('atomic state store replaces a valid JSON file and recovers malformed content', () => {
  fs.mkdirSync(testRoot, { recursive: true });
  const base = fs.mkdtempSync(path.join(testRoot, 'state-'));
  try {
    const file = path.join(base, 'nested', 'state.json');
    const defaults = { version: 1, hotkey: 'Alt+A', oversizedDirectory: 'C:\\shots', lastMode: 'rectangle' };
    const store = new AtomicJsonStore(file, { defaults });
    assert.deepEqual(store.snapshot(), defaults);
    store.update({ hotkey: 'Ctrl+Shift+F12', lastMode: 'long' });
    const reread = new AtomicJsonStore(file, { defaults });
    assert.equal(reread.snapshot().hotkey, 'Ctrl+Shift+F12');
    assert.equal(reread.snapshot().lastMode, 'long');
    assert.deepEqual(fs.readdirSync(path.dirname(file)).filter(name => name.endsWith('.tmp')), []);
    fs.writeFileSync(file, '{ invalid');
    const recovered = new AtomicJsonStore(file, { defaults });
    assert.deepEqual(recovered.snapshot(), defaults);
  } finally {
    fs.rmSync(base, { recursive: true, force: true });
  }
});

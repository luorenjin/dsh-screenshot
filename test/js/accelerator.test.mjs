import test from 'node:test';
import assert from 'node:assert/strict';
import { parseAccelerator, keyEventToAccelerator } from '../../src/shared/accelerator.js';

test('accelerator accepts default and normalizes modifier order', () => {
  assert.equal(parseAccelerator('Alt+A').accelerator, 'Alt+A');
  assert.equal(parseAccelerator('Shift+Ctrl+F12').accelerator, 'Ctrl+Shift+F12');
  assert.equal(parseAccelerator('Control+Alt+Shift+PageDown').accelerator, 'Ctrl+Alt+Shift+PageDown');
  assert.deepEqual(parseAccelerator('Ctrl+Insert').modifiers, { ctrl: true, alt: false, shift: false, win: false });
});

test('accelerator rejects missing modifiers, Win, unknown, duplicate and reserved keys', () => {
  for (const value of ['A', 'Ctrl', 'Ctrl+Alt', 'Win+A', 'Meta+F1', 'Ctrl+A+B', 'Ctrl+Unknown', 'Ctrl+Ctrl+A', '', 'ctrl+', 'Alt+F4', 'Alt+Tab', 'Ctrl+Shift+Esc', 'Ctrl+Alt+Delete']) {
    const result = parseAccelerator(value);
    assert.equal(result.ok, false, `expected reject: ${value}`);
    assert.equal(result.code, 'HOTKEY_INVALID');
  }
});

test('recorder maps DOM key events to canonical candidates', () => {
  assert.deepEqual(keyEventToAccelerator({ key: 'Escape' }), { kind: 'cancel' });
  assert.deepEqual(keyEventToAccelerator({ key: 'Control' }), { kind: 'modifier' });
  assert.equal(keyEventToAccelerator({ key: 'a', code: 'KeyA', altKey: true }).accelerator, 'Alt+A');
  const win = keyEventToAccelerator({ key: 'a', code: 'KeyA', ctrlKey: true, metaKey: true });
  assert.equal(win.kind, 'candidate');
  assert.equal(win.error.code, 'HOTKEY_INVALID');
  const noModifier = keyEventToAccelerator({ key: 'a', code: 'KeyA' });
  assert.equal(noModifier.error.code, 'HOTKEY_INVALID');
  assert.equal(keyEventToAccelerator({ key: 'ArrowUp', code: 'ArrowUp', ctrlKey: true, shiftKey: true }).accelerator, 'Ctrl+Shift+Up');
});

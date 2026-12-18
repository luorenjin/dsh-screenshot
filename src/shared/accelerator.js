/**
 * Pure hotkey parsing/validation shared by Host validation and the Client recorder.
 * Canonical form uses Ctrl, Alt, Shift in that order plus one non-modifier key.
 */

const MODIFIER_ORDER = ['Ctrl', 'Alt', 'Shift'];
const NAMED_KEYS = new Map([
  ['space', 'Space'],
  ['insert', 'Insert'],
  ['delete', 'Delete'],
  ['home', 'Home'],
  ['end', 'End'],
  ['pageup', 'PageUp'],
  ['pagedown', 'PageDown'],
  ['up', 'Up'],
  ['arrowup', 'Up'],
  ['down', 'Down'],
  ['arrowdown', 'Down'],
  ['left', 'Left'],
  ['arrowleft', 'Left'],
  ['right', 'Right'],
  ['arrowright', 'Right'],
]);

const RESERVED = new Set([
  'Alt+F4',
  'Alt+Tab',
  'Alt+Esc',
  'Alt+Space',
  'Ctrl+Esc',
  'Ctrl+Alt+Delete',
  'Ctrl+Shift+Esc',
  'Ctrl+Shift+Delete',
]);

function normalizeModifier(token) {
  const value = token.trim().toLowerCase();
  if (value === 'ctrl' || value === 'control') return 'Ctrl';
  if (value === 'alt') return 'Alt';
  if (value === 'shift') return 'Shift';
  if (value === 'win' || value === 'windows' || value === 'meta' || value === 'super' || value === 'cmd' || value === 'command') return 'Win';
  return null;
}

function normalizeKey(token) {
  if (typeof token !== 'string') return null;
  const raw = token.trim();
  if (raw === '') return null;
  if (/^[a-z]$/i.test(raw)) return raw.toUpperCase();
  if (/^[0-9]$/.test(raw)) return raw;
  if (/^f(?:[1-9]|1[0-9]|2[0-4])$/i.test(raw)) return raw.toUpperCase();
  return NAMED_KEYS.get(raw.toLowerCase()) ?? null;
}

function invalid(message) {
  return { ok: false, code: 'HOTKEY_INVALID', message };
}

/**
 * Parse and validate one accelerator.
 * @param {unknown} input candidate string such as "Alt+A" or "Ctrl+Shift+F9".
 */
export function parseAccelerator(input) {
  if (typeof input !== 'string' || input.trim() === '') return invalid('Hotkey must be a non-empty string');
  if (input.length > 120) return invalid('Hotkey string is too long');
  const tokens = input.split('+').map(token => token.trim());
  if (tokens.some(token => token === '')) return invalid('Hotkey contains an empty token');
  const modifiers = new Set();
  let key = null;
  for (const token of tokens) {
    const modifier = normalizeModifier(token);
    if (modifier !== null) {
      if (modifiers.has(modifier)) return invalid(`Duplicate modifier: ${modifier}`);
      modifiers.add(modifier);
      continue;
    }
    const normalizedKey = normalizeKey(token);
    if (normalizedKey === null) return invalid(`Unsupported key: ${token}`);
    if (key !== null) return invalid('Hotkey must contain exactly one non-modifier key');
    key = normalizedKey;
  }
  if (key === null) return invalid('Hotkey requires one non-modifier key');
  if (modifiers.has('Win')) return invalid('Win combinations are not accepted');
  if (!MODIFIER_ORDER.some(name => modifiers.has(name))) {
    return invalid('Hotkey requires at least one of Ctrl, Alt, or Shift');
  }
  const parts = MODIFIER_ORDER.filter(name => modifiers.has(name));
  parts.push(key);
  const accelerator = parts.join('+');
  if (RESERVED.has(accelerator)) return invalid('This key combination is reserved by Windows');
  return {
    ok: true,
    accelerator,
    modifiers: {
      ctrl: modifiers.has('Ctrl'),
      alt: modifiers.has('Alt'),
      shift: modifiers.has('Shift'),
      win: false,
    },
    key,
  };
}

/**
 * Convert a DOM keyboard event into a recorder result. Pure over the fields it reads.
 * @returns {{kind:'cancel'}|{kind:'modifier'}|{kind:'candidate', accelerator:string, error?:object}}
 */
export function keyEventToAccelerator(event) {
  const key = String(event.key ?? '');
  if (key === 'Escape') return { kind: 'cancel' };
  if (['Control', 'Alt', 'Shift', 'Meta', 'OS', 'AltGraph'].includes(key) || key === 'Unidentified') return { kind: 'modifier' };
  const parts = [];
  if (event.ctrlKey) parts.push('Ctrl');
  if (event.altKey) parts.push('Alt');
  if (event.shiftKey) parts.push('Shift');
  if (event.metaKey) parts.push('Win');
  let keyName = null;
  const code = String(event.code ?? '');
  if (/^Key[A-Z]$/.test(code)) keyName = code.slice(3);
  else if (/^Digit[0-9]$/.test(code)) keyName = code.slice(5);
  else if (/^F(?:[1-9]|1[0-9]|2[0-4])$/.test(code)) keyName = code;
  else if (key === ' ') keyName = 'Space';
  else if (/^[a-zA-Z]$/.test(key)) keyName = key.toUpperCase();
  else if (/^[0-9]$/.test(key)) keyName = key;
  else if (/^F(?:[1-9]|1[0-9]|2[0-4])$/.test(key)) keyName = key;
  else keyName = NAMED_KEYS.get(key.toLowerCase()) ?? null;
  if (keyName === null) return { kind: 'candidate', accelerator: parts.join('+'), error: invalid('Unsupported key') };
  const candidate = [...parts, keyName].join('+');
  const parsed = parseAccelerator(candidate);
  return { kind: 'candidate', accelerator: candidate, ...(parsed.ok ? {} : { error: parsed }) };
}

export { MODIFIER_ORDER };

using System;
using System.Collections.Generic;

namespace DshScreenshot
{
    public sealed class HotkeySpec
    {
        public bool Ctrl;
        public bool Alt;
        public bool Shift;
        public bool Win;
        public uint VirtualKey;
        public string KeyName;
        public string Canonical;

        public uint Modifiers()
        {
            uint value = NativeMethods.MOD_NOREPEAT;
            if (Ctrl) value |= NativeMethods.MOD_CONTROL;
            if (Alt) value |= NativeMethods.MOD_ALT;
            if (Shift) value |= NativeMethods.MOD_SHIFT;
            if (Win) value |= NativeMethods.MOD_WIN;
            return value;
        }
    }

    public static class HotkeyParser
    {
        private static readonly Dictionary<string, uint> NamedKeys = BuildNamedKeys();
        private static readonly HashSet<string> Reserved = new HashSet<string>(new string[] {
            "Alt+F4", "Alt+Tab", "Alt+Esc", "Alt+Space", "Ctrl+Esc", "Ctrl+Alt+Delete", "Ctrl+Shift+Esc", "Ctrl+Shift+Delete"
        });

        private static Dictionary<string, uint> BuildNamedKeys()
        {
            Dictionary<string, uint> map = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            map["space"] = 0x20;
            map["insert"] = 0x2D;
            map["delete"] = 0x2E;
            map["home"] = 0x24;
            map["end"] = 0x23;
            map["pageup"] = 0x21;
            map["pagedown"] = 0x22;
            map["up"] = 0x26; map["arrowup"] = 0x26;
            map["down"] = 0x28; map["arrowdown"] = 0x28;
            map["left"] = 0x25; map["arrowleft"] = 0x25;
            map["right"] = 0x27; map["arrowright"] = 0x27;
            return map;
        }

        public static HotkeySpec Parse(string input, out string code, out string message)
        {
            code = null; message = null;
            if (String.IsNullOrWhiteSpace(input)) { code = "HOTKEY_INVALID"; message = "Hotkey must be a non-empty string"; return null; }
            string[] tokens = input.Split('+');
            HotkeySpec spec = new HotkeySpec();
            bool hasKey = false;
            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i].Trim();
                if (token.Length == 0) { code = "HOTKEY_INVALID"; message = "Hotkey contains an empty token"; return null; }
                string lower = token.ToLowerInvariant();
                if (lower == "ctrl" || lower == "control") { if (spec.Ctrl) { code = "HOTKEY_INVALID"; message = "Duplicate modifier: Ctrl"; return null; } spec.Ctrl = true; continue; }
                if (lower == "alt") { if (spec.Alt) { code = "HOTKEY_INVALID"; message = "Duplicate modifier: Alt"; return null; } spec.Alt = true; continue; }
                if (lower == "shift") { if (spec.Shift) { code = "HOTKEY_INVALID"; message = "Duplicate modifier: Shift"; return null; } spec.Shift = true; continue; }
                if (lower == "win" || lower == "windows" || lower == "meta" || lower == "super" || lower == "cmd" || lower == "command") { code = "HOTKEY_INVALID"; message = "Win combinations are not accepted"; return null; }
                if (hasKey) { code = "HOTKEY_INVALID"; message = "Hotkey must contain exactly one non-modifier key"; return null; }
                string keyName = null;
                uint vk = 0;
                if (token.Length == 1 && ((token[0] >= 'a' && token[0] <= 'z') || (token[0] >= 'A' && token[0] <= 'Z')))
                {
                    keyName = token.ToUpperInvariant(); vk = (uint)char.ToUpperInvariant(token[0]);
                }
                else if (token.Length == 1 && token[0] >= '0' && token[0] <= '9')
                {
                    keyName = token; vk = (uint)token[0];
                }
                else if (lower.StartsWith("f") && lower.Length >= 2 && lower.Length <= 3)
                {
                    int fn;
                    if (int.TryParse(lower.Substring(1), out fn) && fn >= 1 && fn <= 24)
                    {
                        keyName = "F" + fn; vk = (uint)(0x70 + fn - 1);
                    }
                }
                if (keyName == null && NamedKeys.ContainsKey(lower))
                {
                    vk = NamedKeys[lower];
                    if (lower == "arrowup") keyName = "Up";
                    else if (lower == "arrowdown") keyName = "Down";
                    else if (lower == "arrowleft") keyName = "Left";
                    else if (lower == "arrowright") keyName = "Right";
                    else keyName = token.Substring(0, 1).ToUpperInvariant() + token.Substring(1).ToLowerInvariant();
                }
                if (keyName == null) { code = "HOTKEY_INVALID"; message = "Unsupported key: " + token; return null; }
                spec.KeyName = keyName; spec.VirtualKey = vk; hasKey = true;
            }
            if (!hasKey) { code = "HOTKEY_INVALID"; message = "Hotkey requires one non-modifier key"; return null; }
            if (!spec.Ctrl && !spec.Alt && !spec.Shift) { code = "HOTKEY_INVALID"; message = "Hotkey requires at least one of Ctrl, Alt, or Shift"; return null; }
            List<string> parts = new List<string>();
            if (spec.Ctrl) parts.Add("Ctrl");
            if (spec.Alt) parts.Add("Alt");
            if (spec.Shift) parts.Add("Shift");
            parts.Add(spec.KeyName);
            spec.Canonical = String.Join("+", parts.ToArray());
            if (Reserved.Contains(spec.Canonical)) { code = "HOTKEY_INVALID"; message = "This key combination is reserved by Windows"; return null; }
            return spec;
        }
    }
}

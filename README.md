# Desktop screenshots for DeepSeek Harness

`@luorenjin/dsh-screenshot@0.1.0` is a user-triggered Windows desktop screenshot plugin for DeepSeek Harness Desktop `0.3.0-rc.3` / `0.3.0-rc.4`. It adds a compact screenshot button below the chat composer, a native global hotkey (default `Alt+A`), a native annotation editor, scrolling capture, and safe attachment delivery into the current conversation composer. It never sends messages, invokes a model, or uploads images.

中文简介：本插件在当前 DSH 桌面端提供“聊天输入区下方截图入口 + 全局快捷键（默认 Alt+A）+ 原生标注编辑器 + 长截屏 + 剪贴板与输入区附件交付”。只由用户主动触发，不注册任何模型工具，不自动发送消息，不上传图片。

## Install

The deliverable directory is this checkout. Build the native helper and client bundle first, then install the directory as a local bundle in the current `desktop` profile:

```powershell
npm run build
```

In DeepSeek Harness, open **Plugins → Add plugin**, choose this directory, or use the current runtime's `plugin_manager install_bundle` with this absolute directory. The bundle declares `engines.dsh: "^0.3.0-rc.3"`; re-run the acceptance matrix after upgrading DSH.

## Use

- **Dock button:** below the composer card, the main button starts the last successful mode (initially rectangle). The arrow opens the mode menu: Full screen, Rectangle, Circle, Scrolling capture, Settings…. The menu is portaled to `document.body` and supports mouse, arrow keys, Home/End, Enter/Space, and Esc.
- **Global hotkey:** `Alt+A` by default, registered with Win32 `RegisterHotKey` + `MOD_NOREPEAT` by the native companion. It works while DSH is unfocused or minimized and starts the last successful mode. A conflict is reported explicitly; the dock button remains usable.
- **Capture modes:** full screen captures the monitor under the mouse; rectangle and circle select within that monitor; circle output is an 8-bit PNG with transparent pixels outside the antialiased circle. Esc or right-click cancels selection.
- **Editor:** the capture stays the main stage and the command dock floats **centered directly below the image** when there is room (or bottom-center over the stage for fullscreen/long captures), never as a top-left toolbar. It has two centered, wrapping rows: tools/style controls above, then Undo/Redo, Clear (undoable), Save as PNG (does not end the session), Cancel, Confirm (primary), long-image zoom controls, and a compact size/zoom status. Selection/move, text (IME, new lines, plain-text paste), rectangle, ellipse, arrow, freehand pen, mosaic, blur, and incrementing numbered markers are supported. The select/move tool is labelled **Select (选择)** — it only picks existing text or a number for editing/moving and does not draw; use the separate **↗ Arrow** tool to draw arrows. Text uses an inline multiline native text box; click away or press Esc/Ctrl+Enter to commit. Select text or a number to drag it, double-click text or press Enter to edit, Delete removes the selected item. Colors, three widths, and font sizes 14–72 px apply to new annotations. Confirm restores and focuses the DSH main window **before** closing the topmost editor (minimized windows are restored first); Cancel restores the window that was active before capture. Shortcuts: Esc (while typing, first exits input), Ctrl+Z, Ctrl+Y / Ctrl+Shift+Z. For long screenshots, a thumbnail overview rail on the right shows the current viewport and supports dragging, mouse wheel, arrow keys, PageUp/PageDown, and Home/End. The bottom command dock reserves space so the end of the image stays visible above it; Ctrl+wheel zooms around the pointer. If the image will exceed the single-image budget, the status area gives an oversized-save/tiling heads-up before Confirm and the tooltip shows the save folder.
- **Scrolling capture:** select a rectangle over the scrollable content, then the **Choose how to scroll** card offers two modes. Once either mode starts, a non-activating **live preview** panel appears beside the selection: it shows the entire stitched image updated after every newly captured strip, scaled to fit, with a blue rectangle marking the current viewport so you can judge whether the top and bottom are complete. The preview is placed outside the selection when possible (and excluded from capture via `WDA_EXCLUDEFROMCAPTURE` if it has to overlap; it is skipped on old systems that cannot exclude it). **Manual scroll (recommended, Enter):** scroll the mouse wheel up or down inside the selection at a comfortable pace; the helper samples the region, aligns each frame, and adds newly exposed strips above or below what is already captured. Direction comes from the mouse wheel (calibrated automatically for natural/inverted scrolling) and is a hard gate for adjacent matching; keyboard, scrollbar and touchpad input without a wheel signal uses bidirectional content matching. On reverse scroll, a frame that aligns inside the already-captured range only moves the blue viewport and appends nothing; truly new content above the initial top is prepended. If confidence is unclear it checks against the whole stitched image. When a frame cannot be confirmed, it is not appended: the card shows “内容相似，本次未追加” and keeps listening (recover by scrolling back to an aligned position); Finish stays available and opens the editor with a warning that unconfirmed content was skipped. The status card shows `Filled N screens · about X px`; press **Finish and preview** when satisfied. **Auto-scroll down:** the helper injects mouse-wheel-down input, captures frames, aligns overlap, and stitches only new bottom strips, with Space pause/resume, Pause, Stop and preview, Cancel confirmation, and three stable no-new frames (with progressive lazy-load grace) before announcing the bottom. Both modes place the card outside the selection when possible; a full-screen selection pins it to the edge and excludes it from capture on Windows 10 2004+. Esc requests cancel in both modes, and Cancel for a manual capture with content asks for confirmation. Safety limits are 64,000,000 pixels, 65,000 px height, about 120 s for auto (about 5 min for manual); reaching them finishes with the valid content and an explicit `LONG_LIMIT_REACHED` warning.
- **Confirm:** first exports the final PNG, writes the system clipboard (PNG + CF_DIBV5 + bitmap fallback), and restores/focuses the DSH main window. The client then synthesizes a document-level paste event carrying PNG `File` objects through DSH's public composer file-intake router. The existing draft text, quotes, and attachments are preserved; nothing is sent. If attachment is refused or the composer is busy, the draft is untouched and the clipboard keeps the image.
- **Oversized long results:** only when the final flattened scrolling screenshot exceeds the safe single-image budget (4,194,304 px, 8,192 px edge, 4 MiB by default, tightened by the live DSH `attachments.imageLimits`), the complete PNG is saved automatically to the configured folder (default `%USERPROFILE%\Pictures\DSH Screenshots`) with a unique `DSH Screenshot YYYY-MM-DD HH-mm-ss.png` name. The full image stays on the clipboard; the composer receives ordered safe tiles with up to 64 px overlap. If the DSH limit is tighter, that runtime limit is used. More than 20 tiles, an unsplittable width, or a save failure never attaches partial tiles; any saved original path and clipboard state are reported.
- **Settings:** dock menu → Settings…, or the bundle page's configuration slot. Change the global hotkey with the recorder (Esc cancels recording), reset to `Alt+A`, or type/browse for the oversized folder. Hotkey changes are tried by the native helper first and persisted only if registration succeeds; old keys stay active on failure. Folder changes are created and write-probed before saving; relative and network paths are rejected.

## Files and lifecycle

- Temporary capture frames, stitched intermediates, final PNGs, and tiles live only in `%TEMP%\dsh-screenshot\<hostPid>\<captureId>\`. The client acknowledges every delivered or failed pending result; the Host then deletes that capture directory. Stale directories older than 24 h or belonging to dead Host PIDs are cleaned on startup. Settings and `lastMode` live in `$DSH_HOME/dsh-screenshot/state.json` and are written through a same-directory temporary file + atomic rename.
- The native companion is a single unsigned C# `.NET Framework 4.8` WinForms/GDI+ executable at `bin/win-x64/dsh-screenshot-helper.exe`. Build with `npm run build:native` (uses `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, C# 5). It opens no ports, performs no network requests, and uses only parent/child stdio.

## Troubleshooting

- `HELPER_MISSING` / `HELPER_START_FAILED` / `HELPER_UNAVAILABLE`: check that `bin/win-x64/dsh-screenshot-helper.exe` exists and rebuild native; the dock still shows an unavailable warning and lets you retry.
- `HOTKEY_CONFLICT` / `HOTKEY_INVALID`: choose another combination; old registration is left intact. Occupied `Alt+A` shows a dock warning dot, a one-time warning notice, and a settings warning.
- `CAPTURE_FAILED`: protected content, lock screen, secure desktop, or a GDI failure; no black placeholder is produced.
- `LONG_NO_SCROLL`: the inline status card offers **Select again**; the target may be a canvas/virtualized list, a game/DRM surface, already at the bottom, or the selection center is not over the scrollable area.
- Manual scrolling ambiguity (“内容相似，本次未追加”): the frame cannot be confidently matched to previous/captured content, so nothing is appended. Keep listening by scrolling slowly back to an aligned position; finishing is allowed with a warning that unconfirmed content was skipped.
- `NO_ATTACH_TARGET` / `COMPOSER_BUSY` / `ATTACH_FAILED`: no main composer is mounted, the composer is submitting/sending, another dialog/user menu owns the foreground, or DSH refused the image limits. The image stays on the clipboard when clipboard write succeeded; paste manually with Ctrl+V or retake.
- Inspect plugin state without exposing images: Host RPC `/dsh-screenshot` endpoint `state`; settings `state.json`.

## Known limitations

- Windows 10/11 x64 only; no macOS/Linux/ARM64 Web capture.
- Native UI is high-contrast neutral and follows the system UI language (`zh-*` or English), not DSH CSS tokens; DSH-side UI uses `--dsw-alias-*` tokens and zh/en dictionaries.
- Fixed headers/floating navigation in scrolling capture may appear once or create seams; games, DRM/protected windows, remote desktop, pure canvas, and virtual-list rebuilds are not guaranteed.
- Scrolling capture is heuristic image alignment, not a DOM export; automatic mode only scrolls down, manual mode follows your mouse wheel up or down, and neither scrolls left/right or sends keyboard PageDown. Manual captures need successive frames to keep some overlap; scroll slowly.
- Native selection/editor artwork is custom-painted; basic DPI awareness is enabled, but full screen-reader support for the custom canvas is not promised.
- The helper is unsigned (local/self-use build).
- DSH versions `0.3.0-rc.3` and `0.3.0-rc.4` were tested. Re-run acceptance after upgrading. On rc.4 the Host plugin must declare `webServer` alongside `connection` in its injected services, because RPC channel registration is mounted through the WebServer provider.

## Verification

- `npm test` — JS unit tests for accelerator parsing, settings/path/budget, artifact verification, RPC state machine, hotkey conflict persistence, directory probes, and idempotent ack.
- `npm run test:native` — native `--selftest` (circle alpha, PNG round trip, all annotation kinds, mosaic/blur, snapshot undo/redo/clear, slicing budgets/overlap/hashes, synthetic constant/nonconstant/fixed-header/no-scroll stitching, and bidirectional manual scrolling: prepend above, append below, ignore already-captured movement, reject lost overlap).
- `node test/native/helper-protocol.mjs` — real compiled helper readiness, configure/validation/hotkey switch, folder rejection, shutdown and hotkey release.
- `node test/native/helper-window-audit.mjs` — regression guard that the stdio/hotkey helper has no visible top-level WinForms window (`MainWindowHandle=0`, empty title).
- `dsh-screenshot-helper.exe --layout-selftest` (from a `%TEMP%` copy) — checks the command dock is centered directly below a small capture, bottom-centered for fullscreen, wraps without overflow at 700 px, runs the pre-close confirm callback while the editor is still visible, and covers the long-image overview rail, dock-end clearance, oversized notice, scrolling-card states and first-frame button bounds, global shortcut hook, callbacks, confirmation, placement fallback, and the live preview panel placement/render.
- `dsh-screenshot-helper.exe --focus-selftest` (from a `%TEMP%` copy) — checks foreground restoration while the editor is foreground and restoration of a minimized window from the background.
- The redesigned native editor contract is in `designs/dsh-screenshot/DESIGN.md`.
- Live DSH Desktop acceptance and remaining unverified items are recorded in `VERIFICATION.md`.

## License

[MIT](LICENSE) © 2026 luorenjin

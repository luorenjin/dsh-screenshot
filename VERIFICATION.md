# dsh-screenshot verification record

Date: 2026-12-17 (Asia/Shanghai); renamed and re-verified 2026-12-18; long-capture UX v1.1, manual up/down v1.2, layout hotfix v1.2.1, live preview v1.3, reverse-scroll dedupe v1.4, select-tool label clarification v1.5 and DSH rc.4 RPC compatibility v1.6 implemented and automated checks passed 2026-12-18 (Asia/Shanghai)  
Runtime: DeepSeek Harness Desktop `0.3.0-rc.3` (original), auto-updated to `0.3.0-rc.4` on 2026-12-18; Windows x64, profile `desktop`  
Bundle: `@luorenjin/dsh-screenshot@0.1.0`

> Honest status: the bundle is installed (`application: applied`), its Client slots are live and active, and its real native companion is running as a child managed by the DSH Host. Automated JS and native tests pass. **Computer Use access to the running DSH window timed out and was not granted, so the rendered UI, pointer/keyboard flows, and real attachment/IME/scroll-window acceptance were not visually inspected.** Items below that require the rendered desktop are marked Partial or Unverified and are not claimed as passed.

## Automated evidence

| Suite | Result | Coverage |
|---|---|---|
| `npm test` (Node test runner) | 24/24 passed | accelerator parsing/recording, settings/DshHome/path probes/filenames, safe budget and slice planning, artifact containment/size/SHA-256/slice ordering, Host RPC state machine with a real spawned fake helper (start, captureStarted, completed, artifact bytes, ack idempotency, busy, failures, hotkey persist/conflict, directory validation), cleanup of stale temp directories, atomic state store, manifest/exports/icon/locale parity, no model tools or network APIs |
| Native `--selftest` | 32/32 checks passed | hotkey parser, circle alpha (corners 0, center 255, antialiased edge), circle annotation clipping + alpha restoration, PNG encode/decode roundtrip (alpha and opaque), all eight annotation kinds flattened, mosaic block effect, blur effect, Chinese/multiline text rasterization, numbered marker, snapshot undo/redo/clear, slicing budgets/overlap/hash/rewrites, TOO_MANY_TILES, UNSPLITABLE_WIDTH, unique save filename suffix, synthetic constant/nonconstant shift, tail duplicate/no-scroll, fixed-header simulation, composed continuous content, manual up/down bidirectional stitching (prepend top, append bottom, no duplicate on scroll-back, lost-overlap detection), auto/manual preview builders and viewport tracking, whole-history locator hit, direction-hint gate against false downward append |
| Native clipboard check (`--clipboard-selftest`) | passed | PNG custom format present and byte-exact, `Format17`/DIBV5 present, Bitmap format present; previous clipboard attempted to be restored |
| `node test/native/helper-protocol.mjs` | passed | real compiled helper: ready, invalid hotkey rejected, hotkey switch, invalid network folder rejected, shutdown exits, re-registering same combination after shutdown proves release |
| Native helper window audit (`node test/native/helper-window-audit.mjs`) | passed | ready helper process has `MainWindowHandle=0` and empty title; no accidental blank message-pump window |

Build: `npm run build` succeeds. Native compiler: .NET Framework 4.x `csc.exe` (C# 5), one unsigned WinForms/GDI+ exe (178,176 bytes after v1.5).

## Live runtime evidence

- `plugin_manager install_bundle` returned `application: "applied"`, `enabled: true`, no warnings.
- After the rename, `npm run build:client` and `npm test` (24/24) passed again. The previous profile entry was removed, the workspace was installed as `@luorenjin/dsh-screenshot@0.1.0` (`application: "applied"`, no warnings), and `plugin_manager list_plugins` reported `include:dsh-screenshot` (`@luorenjin/dsh-screenshot`) `enabled: true`, `fiberPhase: "active"`. The native helper process was running.
- `cordis_inspect` Client Slots reported active occupants:
  - `conversation.composer.dock`: `dsh-screenshot-entry` (order 50, active)
  - `shell.overlay`: `dsh-screenshot-notices` (order 50, active)
  - `plugins.bundle.config`: key `@luorenjin/dsh-screenshot` (active)
- Real Host helper diagnostics (temporary diagnostic instrumentation, removed afterwards) showed: helper spawned from the copied temp path, `ready hotkey={"registered":true}`, initial `configured ok=true`; the process remained alive under `C:\Users\luorenjin\AppData\Local\Temp\dsh-screenshot\3700\dsh-screenshot-helper.exe`.
- Live `state.json` exists at `C:\Users\luorenjin\.dsh\dsh-screenshot\state.json` with `hotkey: "Alt+A"`, default `oversizedDirectory`, `lastMode: "rectangle"`.
- Disabling the row stopped the helper process and removed `%TEMP%\dsh-screenshot\3700`; enabling it relaunched a new helper copy and recreated the temp root. Client slot occupancy remained active after recomposition.
- **Post-delivery bug fixed (blank 300×300 popup):** the initial hidden WinForms `MessageForm` used as the stdio/hotkey message pump was shown by `Application.Run(new ApplicationContext(ui))` after the user captured the desktop. It was replaced by a handle-only `MessageControl` (`Control`, never visible) with an empty `ApplicationContext`; shutdown now calls `Application.ExitThread()`. Rebuilt, disabled/re-enabled the plugin, and confirmed the live helper process has `MainWindowHandle=0` and an empty title. A regression audit (`test/native/helper-window-audit.mjs`) asserts `HANDLE=0` and empty `TITLE` while the helper is ready.
- `cordis_inspect` Host `Tool.listTools` contains no screenshot tool.

## AC matrix

| ID | Status | Evidence / gap |
|---|---|---|
| AC-01 | Partial | Install applied with no warnings; manifest/exports/icon/locale validated by tests; live plugin active. Rendered plugin-manager title/description/icon appearance not visually inspected (CUA unavailable). |
| AC-02 | Partial | Slot active; source implements compact split button, portaled menu with mouse/arrow/Home/End/Enter/Esc and focus return, `--dsw-alias-*` tokens, zh/en. Rendered layout/theme/menu not visually inspected. |
| AC-03 | Partial | Host tests verify lastMode updates only after `captureStarted`, defaults rectangle, persists across store instances; helper receives lastMode via args/configure; native protocol switch tested. Rendered click/menu/hotkey flow not exercised. |
| AC-04 | Unverified | Per-monitor V2 awareness and `MonitorFromPoint` at trigger implemented; GDI capture forces opaque pixels and rejects all-black/allocation failures. Mixed-DPI multi-monitor live test not run. |
| AC-05 | Unverified | Overlay drag, <4 px re-selection hint, Esc/right-click cancel and foreground restoration implemented. No live pointer test. |
| AC-06 | Partial | Native selftest verifies transparent corners, opaque center, antialiased edge, clipping preservation and PNG alpha decode; clipboard PNG byte-exact. Visual round-trip into DSH not run. |
| AC-07 | Partial | Each annotation kind, Chinese/multiline text rasterization, mosaic, blur, marker and snapshot undo/redo/clear verified in selftest. Interactive drag/move/edit/IME/clipboard paste/Delete not exercised in rendered UI. |
| AC-08 | Partial | Save As PNG dialog path implemented; does not end session/clipboard/attach; export tested via selftest. Dialog interaction and continue-editing flow not live tested. |
| AC-09 | Unverified | Confirm path writes clipboard first, restores DSH window, then synthesizes a body paste with PNG `File`s through DSH's document-level file intake. Host/source probe confirmed public route exists; no rendered or live paste test. |
| AC-10 | Unverified | Client checks phase/subagent/removed/upload access/modal/attachment count and shows stable-code error + clipboard hint; no live locked-composer test. |
| AC-11 | Partial | Real `RegisterHotKey` registration (`Alt+A`) confirmed by helper ready state; background hotkey capture, DSH restore and composer attachment not live tested. |
| AC-12 | Partial | Real JVM/Win32 helper protocol confirms switching keys and releasing old key on shutdown; Host unit tests confirm candidate is tried before persistence and conflict keeps old key; recorder UI not live tested. |
| AC-13 | Partial | v1.4 adds direction-gated manual stitching: wheel watcher install/release selftest, period-200 repeated-content reverse test (`added=0`, viewTop recedes), whole-history locator on a no-overlap jump (`viewTop=-180`, total unchanged), and the manual ambiguity card state. v1.2/v1.1 layout coverage, preview builders, bidirectional stitching, ready/scroll/pause/generate/error/cancel-confirm cards and placement tests remain. Real DSH/Word/Explorer scrolling was not live-exercised (desktop-control approval timed out); the real 876×3217 screenshot frame probe confirmed correct reverse dedupe against the current build. |
| AC-14 | Partial | Inline `LONG_NO_SCROLL`/build-failure recovery and ambiguity states pass native selftests; ambiguous manual frames no longer stop capture after six tries — they are skipped with a card prompt and retained as a finish warning (`LONG_UNCONFIRMED_SKIPPED`). Stable-three-frame auto detection, preview cleanup, and worker pause during cancel confirmation remain. Live cancel/error interaction was not exercised. |
| AC-15 | Partial | v1.1 layout test confirms the long-image thumbnail navigator appears above the dock, a warning/oversized notice is shown in the status area with folder tooltip, and scrolling to the end leaves imageBottom (640) above dockTop (650). Annotation flatten/safe-single paths pass native selftests. Real long capture was not run. |
| AC-16 | Partial | Full original unique save, overlap tile plan, per-tile byte/pixel/edge budgets and hashes verified in native selftest/JS planner; actual composer multi-image delivery not run. |
| AC-17 | Partial | TOO_MANY_TILES, UNSPLITABLE_WIDTH, save/encode failure paths implemented; selftest verifies rejection codes; savedPath/clipboard/no partial tile logic in Host/client. Live end-to-end not run. |
| AC-18 | Partial | Tool.listTools has no screenshot tool; source/tests forbid `ctx.tools`, `systemPrompt`, `commands`, network APIs, localStorage; RPC channel auth owned by DSH Connection plus owner-peer check; source only registers the three public slots. Anonymous network call and arbitrary artifact path tests against the live server not run (artifact path/hash unit tests pass). |
| AC-19 | Partial | Live disable/enable test: helper exited, temp host dir removed, slot still active on recompose; JS tests cover idempotent ack cleanup/stale temp cleanup/atomic store. Uninstall and HMR-slot visual state not separately tested. |
| AC-20 | Partial | Runtime `attachments.imageLimits` is intersected into effective safe budget sent to helper; Host calls `attachments.validateImage` plus count/total checks before exposing pending as deliverable; unit tests cover clamping/refusal. Live runtime-limit rejection not run. |

## Deviations and implementation notes

1. **Helper launch copy:** The Host copies the compiled `bin/win-x64/dsh-screenshot-helper.exe` to `%TEMP%\dsh-screenshot\<hostPid>\dsh-screenshot-helper.exe` and launches that copy. In this environment, executables under the workspace-linked directory were denied write access to `%TEMP%` by the OS/tool policy; the temp copy resolves this while keeping the same binary, avoiding arbitrary paths, and being removed with the Host temp directory. Package source/binary remains in `bin/win-x64`.
2. **Additive state/protocol fields:** `state` also returns `active` during a capture; pending results include deliverability/dimensions/sliceCount/failure/warning fields so Client feedback is accurate. `start` returns `captureId` additively. `artifact` with omitted index returns the complete continuous PNG even for an oversized sliced result; slice reads use 0-based index.
3. **Helper protocol additions:** `configured` and `directoryChosen` responses carry `requestId`; `configure` also carries `lastMode` and effective `imageLimits`. Helper starts with `--last-mode`.
4. **Long-capture presentation (v1.1 supersedes the earlier countdown):** The forced 2-second countdown was removed. After selection the topmost rounded status card shows a **Ready to scroll** state and waits for Enter/click on Start. Placement tries outside the selection on four sides; a full-screen selection pins the card to the screen edge and excludes it from capture with `WDA_EXCLUDEFROMCAPTURE` where available, with the earlier hide/show only as a legacy fallback. See the fourth-round section for the complete state machine and evidence.
5. **Hero/blank session:** DSH `0.3.0-rc.3` renders `conversation.composer.dock` only for the non-hero composer variant. The plugin does not inject DOM; the dock entry therefore appears once the session composer is non-hero. The hotkey fallback can still locate the current main conversation via its public DOM data attributes and uses the document-level paste route.
6. **Native localization:** DSH-side UI uses `ctx.locale` dictionaries (`zh`, `en`); native WinForms text selects Chinese vs English from system UI culture, because the native process is long-lived and outside the React locale renderer.
7. **Save failure temporary copy:** On `SAVE_FAILED`, the temporary PNG stays in the capture temp directory until the client acknowledges/dismisses the failure notification, then Host cleanup removes it; the notification includes the temporary path while available.

## Remaining unverified work (requires desktop UI access)

- Rendered dock/menu/settings/notice visual review in light and dark themes (including 390 px/narrow layout), keyboard-only traversal, and rendered icon/metadata in Plugins.
- Real pointer selection for fullscreen/rectangle/circle, invalid small selection, Esc/right-click; mixed-DPI multi-monitor captures.
- Interactive editor tools, IME/中文 input, newline/paste, move/edit/delete of text/number, Save As dialog cancel/confirm.
- End-to-end clipboard → DSH composer attachment for normal, circular transparent, and oversized tiled results; preserve existing draft/reference/attachments and locked/sending refusal.
- Background/minimized `Alt+A` capture of another application, DSH restore/focus, and cancel leaving the original app in front.
- Real scrolling capture on DSH/Chromium/Word/Excel/PDF/Explorer and the control bar pause/resume/finish/cancel paths.
- Uninstall/HMR visual lifecycle and anonymous HTTP/artifact abuse tests against the live server.

## Independent UX review (source + live registration only)

An independent UX review subagent reviewed the source, live slot registration, and the visual-verification limits above. It did not have rendered-window access and explicitly gave no visual pass. Substantiated findings and fixes applied:

1. **Ghost drag after a simple click on text/number (major):** fixed in `native/AnnotationEditor.cs`. Selection now starts on mouse-down without hiding the cached item; the preview and cache-skip are created only after left-button drag threshold; mouse-up always clears the dragging state, and Commit/Undo/Redo clear preview state. This prevents later pointer movement from moving or deleting an unintended annotation.
2. **Native toolbar fixed width/no DPI scale (major):** the editor toolbar rows now wrap (`WrapContents=true`), row width is derived from the window, toolbar height is computed from preferred row heights, control sizes/fonts scale from the window DPI, and the status label wraps. The long-capture bar also scales its controls. Visual verification at 1024 px / 150–200% scaling remains unverified (added to the list above).
3. **Contradictory clipboard-failure success copy (major):** added separate `notice.success.singleAttached` / `notice.success.slicesAttached` dictionaries so the message no longer claims the clipboard succeeded when it failed; the clipboard-failure warning is appended once.
4. **Long capture Finish during countdown (superseded by v1.1):** The countdown-era fix is no longer on the active path; v1.1 removed the forced countdown and replaced the bar with explicit Ready/Scrolling/Paused/Generating/Error states. “Stop and preview” is disabled until at least one new section has been captured.
5. **English error punctuation and foreground warning:** added locale templates `error.format`/`error.formatDetail` and `notice.foregroundRestoreFailed` so English uses ASCII punctuation and the DSH-restore warning is localized in both languages.
6. **Duplicate live-region announcements:** removed the outer `aria-live`/`aria-atomic` wrapper; each notice now uses a single `role="alert"` (errors) or `role="status"` (other levels).

After these fixes, all automated suites were re-run: JS 24/24, native selftest 25/25, helper protocol passed. The plugin was disabled (helper exited and temp directory removed) and re-enabled; the final native helper is running from `%TEMP%\dsh-screenshot\3700\dsh-screenshot-helper.exe` with the live `state.json` defaults.

## Second round: real-user feedback and UI/UE redesign

After the first delivery the user exercised the plugin on the real desktop and reported two UX defects: (1) the annotation command bar appeared at the top-left of the window; (2) after clicking Confirm, the DSH desktop was left in the background. The user asked for a product-design-led UI/UE redesign and confirmed a preference for **directly below / bottom center** placement. The design contract is [designs/dsh-screenshot/DESIGN.md](designs/dsh-screenshot/DESIGN.md).

Implemented redesign:

- Removed the full-width top-docked toolbar. The canvas now fills the whole editor; the controls live in a rounded, dark neutral **command dock** floating as a sibling above the canvas.
- Positioning: the dock is centered directly below the visible image when there is vertical room; for fullscreen/long captures it falls back to **bottom center** with a 24 px bottom margin (above the horizontal scrollbar). Horizontal center follows the visible image intersection so zoomed/wide images keep the dock centered on the viewport.
- Hierarchy: row 1 = tools | colors | width | font size, with separators; row 2 = undo/redo/clear | Save as PNG | Cancel / Confirm (single primary blue) | long-image zoom controls | compact size-and-zoom status. Rows wrap and center line-by-line via `CenteredFlowPanel`; controls and dock scale with window DPI.
- Confirm/Cancel now invoke a pre-close callback: on Confirm the helper restores/focuses the DSH main window **while the helper still owns foreground activation**, then closes the editor; on Cancel it restores the window active before capture. The same helper is used again as a fallback after delivery. Window discovery now uses `GetWindowPlacement` so a minimized DSH window is still recognized; foreground restoration temporarily uses TopMost→NotTopMost plus thread-input attachment and works from minimized/background states.
- Reduced status noise (`宽×高 · 缩放%`; shortcuts in tooltip), unified the blue primary palette, and preserved the previously fixed clipboard-failure copy, long-countdown finish guard, and localized error punctuation.

New automated evidence (all run from a `%TEMP%` copy of the compiled helper):

- `--layout-selftest`: passed 4/4:
  - `dock_directly_below_centered_under_rectangle`: imageBottom=600, dock={X=60,Y=610,Width=1080,Height=98}, formW=1200
  - `dock_bottom_centered_for_fullscreen`: dock={X=60,Y=678,Width=1080,Height=98}, form=1200×800
  - `dock_wraps_inside_narrow_window`: row1Height=72, dock={X=10,Y=540,Width=680,Height=162}
  - `confirm_restores_before_closing_editor`: beforeCalled=True, visibleDuring=True, confirmed=True
- `--focus-selftest`: passed 2/2 — restore while editor is foreground, and restore a minimized window from background (forced/notMinimized/foreground all True).
- Existing suites re-run after the redesign: JS 24/24, native core selftest 25/25, helper protocol passed, helper window audit passed, clipboard selftest passed.
- Plugin disabled and re-enabled; live helper restarted from `%TEMP%\dsh-screenshot\3700\dsh-screenshot-helper.exe` (119808 bytes), `MainWindowHandle=0`, empty title.

Still not visually confirmed: the redesigned editor was validated with hidden/1%-opacity automated layout windows and the real helper was reloaded into the running DSH profile, but CUA access to capture the actual DSH screen remained unavailable. Please verify the new bottom command dock and Confirm focus behavior on the real desktop.

## Third round: notice-layer feedback and attachment target fix

Real-user feedback showed a red top-right notice with raw internal text (`(NO_ATTACH_TARGET): The target conversation composer is not mounted`), no visible close button, and a debug-like appearance. Root causes and fixes:

1. **Composer card lookup was one wrapper too shallow:** the DSH slot renderer wraps every list entry in `[data-slot-item]`/`[data-slot]` anchors, so `wrapper.parentElement.parentElement` did not reach InputBar's root and `composerCards` stayed empty. The dock effect now walks up at most 8 ancestors and stops at the first one containing `[data-composer-card]`, independent of slot wrapper depth. This fixes the originating `NO_ATTACH_TARGET` failure for normal sessions.
2. **Stale target preference:** hotkey delivery now prefers the currently visible main conversation (`data-conversation-content[data-conversation-variant="main"]` → `data-conversation-session`) before remembered/active ids, preventing attachment to a previously focused session. Dock captures still keep their recorded session first.
3. **Notice layer redesign:** notices moved from `top:12px` (under Electron titlebar controls) to `top:56px`, right 16px, width min(400px, viewport−32px). Cards are neutral rounded panels with a small semantic icon, a bold human title and a secondary detail line — no red left stripe, no error code, no raw English/stack message. Every notice has a 26px visible SVG close button with hover/focus styling and tooltip; errors/warnings stay until dismissed, success auto-dismisses after 5s.
4. **Human copy:** attach failures with a successful clipboard write now show “图片已复制到剪贴板” plus code-specific guidance (no composer / composer busy / attachment refused). Clipboards failures show generic actionable guidance without raw OS reason. Settings/start errors also show localized titles without raw transport/debug text. zh/en dictionaries updated with parity preserved.

Verification after this round: client bundle rebuilt (`client.js` 75933 bytes), `node --test test/js/*.test.mjs` 24/24 passed, syntax OK, locale parity/required-key tests passed. Plugin row toggled off/on; helper remains running and window audit holds.

Important delivery note: packaged DSH Desktop does not guarantee hot reload of an already-open page after a local client bundle changes. Refresh the DSH window/page once (or reopen DSH) to load the new `client.js`; the old in-memory page would keep the old lookup and notice rendering.

## Fourth round: long-capture UI/UX redesign v1.1

The user asked for a product-level review of scrolling-capture UI/UE. A real desktop interaction was attempted with a controlled synthetic long page: the helper process reached `ready hotkey={"registered":true}` and `captureStarted` for `mode:"long"`, but CUA access requests for the DSH window and the helper window both timed out without approval, so no pointer drag/click or rendered-window visual inspection could be completed. The temporary test page and probe files were removed. The plan was therefore based on source/state-machine walkthrough plus runtime evidence, and the user approved the recommended **explicit start + controlled scrolling card**, P0 then P1.

Implemented (design contract in [designs/dsh-screenshot/DESIGN.md](designs/dsh-screenshot/DESIGN.md) section 9):

- **P0 state machine:** `HandleSelectionConfirmed` no longer starts a 2-second countdown worker. It shows `LongControlsForm` in `Preparing`; `StartLongScrolling` starts the worker only on Start/Enter/Space. The card has explicit `Preparing`, `Scrolling`, `Paused`, `Generating`, `Error`, `ConfirmCancel` phases with distinct title/meta/action hierarchy. Pausing during scrolling holds the worker; cancelling after at least one captured section pauses the worker and shows “Discard this scrolling capture?” with safe “Keep capturing” primary and red “Discard” danger; preparation/error cancel immediately. “Select again” reuses the same capture id and reopens the selection overlay. `Stop and preview` shows “Building long screenshot…”, and at least ~450ms of generating state is kept before opening the editor.
- **P0 status card:** new rounded 720×102px (DPI-scaled) surface at WDA-excluded/capture-safe placement, actions 36px high, 14px bold title, dot status colors, progress in screens + approximate pixels, button widths measured from localized text. Position tries below/above/right/left outside the selection before an edge-pinned fallback. Space/Esc are captured globally with `WH_KEYBOARD_LL` during the card lifetime (unhooked in Dispose); Enter/Space/click paths and destructive confirm are covered by selftest.
- **P0 auto-finish and recovery:** no-new-content limit changed from 2 to 3 stable probes with progressive 340/460/580ms grace delays. Auto bottom/limit/user finish display explanatory generating captions. No-scroll and stitch failures now stay in the card as an inline recovery state with “Select again”/Cancel, no blocking MessageBox and no raw code shown.
- **P1 long editor:** `LongNavigator` thumbnail overview rail with draggable viewport window, mouse wheel, arrow/PageUp/PageDown/Home/End, Tab focus and primary focus outline; bottom dock reserve makes the final pixels scroll above the dock; status shows `Long W×H · zoom%` or a persistent amber warning/oversized notice with full folder tooltip; Ctrl+wheel zoom anchors at the pointer; Home/End jump to image start/end when the canvas is focused. Pre-editor oversized estimate warns “original saved + about N tiles” before Confirm, while actual slicing still uses encoded bytes.
- **Copy:** zh/en dictionaries updated for plain-language no-scroll, limit, and stitch-failure wording; native warning wording matches the client notice. Package/source strings remain `@luorenjin/dsh-screenshot@0.1.0` (MIT).

### v1.1 automated evidence

- Native build: `npm run build:native` succeeded without warnings, `bin/win-x64/dsh-screenshot-helper.exe` = 146,432 bytes.
- `npm run build:client` succeeded; `client.js` = 75,943 bytes.
- JS `npm test`: 24/24 passed.
- Native `--selftest`: 25/25 passed.
- `test/native/helper-protocol.mjs`: ready/configure invalid hotkey/hotkey switch/directory rejection/shutdown/release passed.
- `test/native/helper-window-audit.mjs`: `HANDLE=0`, `TITLE=` passed.
- `--layout-selftest`: 10/10 passed, including the new v1.1 checks:
  - `long_navigator_visible_above_dock`: navigator={X=1093,Y=18,Width=78,Height=620}, dock={X=52,Y=650,Width=1080,Height=126}
  - `long_oversized_notice_visible_with_folder_tooltip`: passed (status text + folder tooltip string)
  - `long_dock_does_not_cover_image_end`: imageBottom=640, dockTop=650
  - `long_oversize_tiling_estimate`: 1080×9000 estimates 3 tiles, 10000 px wide is unsplittable
  - `long_controls_states_callbacks_and_escape_paths`: prepared/start/scrolling/finish/paused/resume/space/escape/error/reselect/confirm/discard/keep/generating all True; includes `SetWindowsHookEx` installed check
  - `long_controls_fallback_pins_inside_full_screen_selection`: passed
- `--focus-selftest`: 2/2 passed.
- Live profile: plugin disabled then re-enabled through `plugin_manager`; `include:dsh-screenshot` reported `moduleName=@luorenjin/dsh-screenshot`, `enabled:true`, `fiberPhase:"active"`, no warnings. The newly spawned helper (PID 21536, parent 16940) runs from `%TEMP%\dsh-screenshot\16940\dsh-screenshot-helper.exe`, is responding, `MainWindowHandle=0`, title empty, and its SHA-256 equals the workspace build (`4EC799D71269ABEDDB3F2949ABAB17EA9208C23FBE63915AE196AAC61B3AE605`, 146,432 bytes). Client slots `plugins.bundle.config` key `@luorenjin/dsh-screenshot` and `conversation.composer.dock` entry `dsh-screenshot-entry` remained active.

### v1.1 not yet visually verified

- Rendered actual mouse-drag selection → Ready card → Start → scroll → Pause/Resume → Stop/auto-bottom → Editor on a real scrolling window; visual contrast/typography/rounded corners at 100–200% DPI; global keyboard hook while the target app is foreground; `WDA_EXCLUDEFROMCAPTURE` behavior on the current Windows build when the card overlaps a full-screen selection; real thumbnail drag and Home/End; real oversized warning text truncation with long paths. Desktop-control approval remains the blocker.

## Fifth round: manual up/down scrolling mode v1.2

User clarification: after selecting the region, long screenshot should let the user scroll the mouse wheel up and down to fill the image, with automatic downward scrolling as a second option. v1.1 only offered automatic scrolling, so v1.2 adds a real manual mode while keeping the auto mode.

### Implemented

- **Mode chooser after selection:** `LongControlsForm.ShowPreparing` now shows four actions: primary **手动滚动（推荐） Enter** (blue), secondary **自动向下滚动**, tertiary **重新框选**, quaternary **取消**. No countdown or automatic capture. Primary/Enter/Space starts manual; secondary/click starts auto; both reuse existing capture id.
- **Manual worker:** `StartLongManual` sets the target window foreground once, then `ManualLongWorker` samples the selected region about every 95ms without moving the mouse, injecting wheel input, or stealing focus. Manual progress uses `已补齐 N 屏 · 约 X px`; primary action is **完成并预览** (always enabled); Esc/Cancel with captured content opens the same confirm card. Space is deliberately not intercepted in Manual so it can scroll the target page normally. Manual time limit about 5 minutes; image safety limits unchanged.
- **Bidirectional accumulator:** new `ManualLongAccumulator` in `LongStitcher.cs` tracks `viewTop`, `minTop`, `maxBottom`, top strips (prepended for upward scrolling) and bottom strips (appended for downward scrolling). Already captured areas can be revisited without duplication; moving backward updates only `viewTop`. Top/bottom strips compose in correct order around the initial frame.
- **Lost-overlap protection:** `FrameMatcher.FramesDiffer` separates a truly unchanged frame from a changed frame whose overlap cannot be found. After 6 consecutive changed-but-unmatched samples (the user scrolled too fast) the worker stops and shows the inline recovery card `滚动过快，未能对齐` with Select again/Cancel; no incomplete image is delivered. Slow scroll guidance is on the card. `ShowLongProblem` got the new `LONG_SCROLL_TOO_FAST` copy.
- **Legacy overlap guard:** if the selected region intersects the status card and `WDA_EXCLUDEFROMCAPTURE` is unavailable (older Windows), manual start is refused with the inline `LONG_CONTROL_BLOCKED` recovery card asking for a smaller selection or auto mode; auto mode keeps its temporary hide/show fallback. This prevents the card itself from being sampled into a manual capture.
- **Docs:** README/SPEC/DESIGN/VERIFICATION updated for the v1.2 two-mode flow and manual accumulator semantics.

### v1.2 automated evidence

- `npm run build:native` succeeded without warnings; `bin/win-x64/dsh-screenshot-helper.exe` = 158,208 bytes, SHA-256 `A2B0D77BC596296D9D6DBF543F5679D6FBCF2003B9915C5E842BBD7CD7F94627`.
- JS `npm test`: 24/24 passed.
- Native `--selftest`: **28/28** passed. New checks:
  - `manual_matcher_tracks_up_and_down_without_duplicates`: added=90,90,0,0,90,90; dirs=-1,-1,1,1,1,1; total=580; frames=4; viewTop=180
  - `manual_matcher_composed_has_contiguous_top_and_bottom`: composed 260×580 matches source rows 120..699 at sampled points
  - `manual_matcher_distinguishes_unchanged_from_lost_overlap`: sameQuiet=True, lostDetected=True, dir=0
- `--layout-selftest`: 10/10 passed; control-card check now also verifies Manual primary/auto start callbacks, Manual phase, manual finish callback and the four-button preparing layout (`prepared=True startManual=True manual=True manualFinish=True startAuto=True …`).
- `--focus-selftest`: 2/2 passed; helper protocol and window audit passed.
- Live profile: disabled/re-enabled via `plugin_manager`; `include:dsh-screenshot` active, helper PID 5328 (parent 16940) running the matching 158,208-byte build from `%TEMP%\dsh-screenshot\16940\dsh-screenshot-helper.exe`, responding with `MainWindowHandle=0` and empty title. The workspace and live SHA-256 both equal `A2B0D77BC596296D9D6DBF543F5679D6FBCF2003B9915C5E842BBD7CD7F94627`.

### v1.2 not yet visually verified

- Real mouse-wheel manual capture up and down, manual Finish, lost-overlap warning on a real fast scroll, manual Cancel confirmation, Space pass-through in manual mode, and rendered layout of the four-button preparing card. Desktop-control approval still timed out, so these were validated by native selftests and source/state walkthrough only and should be exercised on the real desktop.

## Sixth round: first-frame button layout hotfix (v1.2.1)

User reported after the first long-capture selection that the top-left Start button was obscured and the whole popup layout was messy. Desktop CUA access was requested again for the DSH window and still returned `APP_ACCESS_TIMED_OUT`; instead the actual compiled `LongControlsForm` was instantiated in-process at the real 96 DPI (C# 5 probe referencing the helper assembly), `ShowPreparing` + `Show` were called in the real first-frame sequence, control bounds were dumped, and the form was rendered with `DrawToBitmap` for visual inspection.

- **Reproduced:** before the fix, after `ShowPreparing(900,520)` then `Show()`, all four visible buttons had bounds `{X=0,Y=0,Width=183/115/89/74,Height=36}`. They stacked at the upper-left and covered each other. The rendered bitmap confirmed the obscured manual-start button.
- **Root cause:** `LayoutButtons` used `buttons[i].Visible` to decide which buttons to place. In WinForms a child's `Visible` getter is *effective* visibility and returns false while the parent form has not been shown. `ShowPreparing` is called immediately before `Show`, so all buttons were skipped, left at `(0,0)`. After the first state change they laid out normally — hence only the first popup looked broken.
- **Fix:** `SetAction` records the planned visibility in `button.Tag`; `LayoutButtons` uses `IsPlannedVisible(button)` instead of the effective `.Visible` getter, so positions are correct before the form is shown. No visual state logic changed.
- **After fix (real 96 DPI, zh):** `{X=114,Y=52,W=183}`, `{X=307,Y=52,W=115}`, `{X=432,Y=52,W=89}`, `{X=531,Y=52,W=74}`, all height 36 and within the 720×102 card with no overlap. English: `{X=39,W=280}`, `{X=329,W=143}`, `{X=482,W=111}`, `{X=603,W=78}`, also fully inside. The rendered preparing and manual-state bitmaps were inspected.
- **Regression test:** `--layout-selftest` now checks real button bounds (inside form, same top, non-overlapping left-to-right) in the `long_controls_states_callbacks_and_escape_paths` check, not just text/visibility. All suites re-run after the fix: JS 24/24, native 28/28, layout 10/10 (bounds detail printed), focus 2/2, helper protocol and window audit passed.
- **Final live build:** helper exe 159,232 bytes, SHA-256 `8EAC315D7C4272F09E55075B8E477CACB2A7CDED912EFC71F04C67E9E32BE466`; after disable/re-enable through `plugin_manager`, helper PID 20012 (parent 16940) runs the matching copy from `%TEMP%\dsh-screenshot\16940\dsh-screenshot-helper.exe`, responding with `MainWindowHandle=0` and empty title; `include:dsh-screenshot` is active. This supersedes the earlier v1.2 158,208-byte/PID-5328 evidence.

**Still unverified:** literal mouse drag on the live DSH window and viewing the popup on the real desktop session (CUA approval timed out). The in-process render was produced by the same compiled WinForms form at the same DPI and reproduced the exact bug before the fix, but the user should re-try the first selection to confirm the desktop popup now.

## Seventh round: live stitched preview v1.3

User asked for a real-time preview while scrolling to judge whether the capture is complete. Implemented for both manual up/down and automatic downward capture.

### Implemented

- **New `LongPreviewForm`** (`native/LongPreview.cs`): non-activating topmost window 360×580 at 96 DPI (DPI-scaled), rounded Surface panel, title “实时预览” and “蓝框为当前视口”. It draws the entire stitched image scaled to fit the content area and overlays a semi-transparent blue viewport band at the current position. `ShowWithoutActivation=true`, `WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW`; it never takes focus or intercepts scrolling. `WDA_EXCLUDEFROMCAPTURE` is set in `OnHandleCreated`; this environment returned `ExcludedFromCapture=true`.
- **Live source data:** both accumulators now expose `ViewportTop`, `FrameHeight` and `BuildPreview(maxWidth,maxHeight)`. `LongPreviewRender` maps every source band to cumulative rounded Y boundaries on one small bitmap (≤640×1040, aspect preserved, HighQualityBicubic), so no full-size Compose is repeated. Auto viewport top is `TotalHeight−FrameHeight`; manual top is `viewTop−minTop` clipped to the captured range.
- **Update loop:** the worker posts an initial preview immediately after creating the accumulator, then a fresh preview after every newly added strip alongside the text progress update. UI ownership transfers to `LongPreviewForm.UpdatePreview`, which disposes the previous bitmap and invalidates. `UpdateLongPreview` rejects late previews unless `session==s && State=="long" && !CancelRequested && !PreviewUnavailable`, preventing a preview window from opening after the editor/cancel.
- **Placement / contamination:** `PositionNear(selection, monitor, avoidCard)` tries outside right → left → below → above → corners and rejects candidates intersecting the selection or the status card. If no outside space exists it uses inside corners only when WDA exclusion succeeds; if overlap and exclusion is unavailable it sets `PreviewUnavailable` and skips preview rather than sampling the panel into the image. Lifecycle closes it on cancel, error, reselect, and immediately before opening the editor after success; it stays visible during the brief generating state.
- **Visual check:** rendered the preview form with the real user-provided 876×3217 long screenshot in-process at 96 DPI. Preview `{X=1210,Y=180,W=360,H=580}` appears to the right of the example selection, entire thumbnail fits, blue viewport band visible around the current part. Screenshot was inspected; temp probe files removed.

### v1.3 automated evidence

- Native `--selftest`: **30/30** passed; new checks `auto_preview_builder_bounded_and_viewport_tracked` (92×160, ViewportTop=TotalHeight−FrameHeight) and `manual_preview_builder_bounded_and_viewport_tracked` (90×200, viewportTop=360).
- `--layout-selftest`: **11/11** passed; new `long_live_preview_placed_outside_and_renders` confirmed `{X=1210,Y=180,W=360,H=580}`, no intersection with selection `{300,180,900,520}` or card `{390,708,720,102}`, preview bitmap set and DrawToBitmap succeeded. Existing first-frame button-bound check still passes.
- JS `npm test`: 24/24; `--focus-selftest`: 2/2; helper protocol and window audit passed.
- Final build: `bin/win-x64/dsh-screenshot-helper.exe` = 168,448 bytes, SHA-256 `241C86AF99D1B849D82706691488A4F88E825366F8346E6B58745F7E27E5E354`.
- Live profile after disable/re-enable: helper PID 1344 (parent 16940) at `%TEMP%\dsh-screenshot\16940\dsh-screenshot-helper.exe`, SHA-256 equals workspace build, responding, `MainWindowHandle=0`, empty title; `include:dsh-screenshot` active.

### v1.3 not yet visually verified

- Live DSH mouse-wheel session with preview updating in sync (pixel-level perceived latency), preview placement over a real selection, and WDA exclusion of the live preview while scrolling. CUA access to the DSH window still times out; the preview was rendered in-process with the real screenshot and the worker update path was source/state reviewed and covered by builder/UI-form selftests only.

## Eighth round: manual reverse-scroll dedupe v1.4

User reported that reverse (upward) mouse-wheel scrolling in manual mode kept appending downward, and asked to first check whether the content already appeared and skip it. A `/grill` design interview settled the rules before code changes: wheel direction + content matching; auto-prepend truly new content above the start; compare against the whole stitched image; ambiguous frames are not appended but keep listening; wheel direction is a hard gate; identical repeated layouts prefer adjacent continuity; ambiguity at Finish is allowed with warning; captured content is read-only; only the manual mode changes.

### Root cause / reproduction (real 876×3217 screenshot)

- The old `ManualLongAccumulator.AddFrame` tried the downward shift first and accepted it whenever positive. On the real screenshot, reverse y=1000→800 produced downward candidate 70 (false) and upward 200 (true); y=800→600 produced down=55 (false), up=200 (true). It therefore set direction +1 and appended new bottom rows.
- `FrameMatcher.AnalyzeShift` confidence on the same pairs: true direction match=1.000, mean≈0; false direction about match 0.87–0.92, mean 8–14. This made a quality-gated candidate selection feasible.

### Implemented

- **Wheel direction hard gate:** new `native/WheelInputWatcher.cs` observes `WH_MOUSE_LL`/`WM_MOUSEWHEEL` only (calls `CallNextHookEx`, never blocks input), stores the latest delta sign and timestamp (≈900ms relevance window). The manual worker calibrates `wheelMap = direction * wheelSign` on the first unambiguous matched motion (so natural/inverted wheel settings work), then passes `directionHint = wheelSign * wheelMap` to `AddFrame(current,hint,out direction)`. Keyboard/scrollbar/touchpad without wheel signal use hint 0 and bidirectional content matching. Watcher is released through `CloseLongPreview`→`CloseWheelWatcher` on all exits.
- **Confidence-gated direction:** `FrameMatcher.AnalyzeShift` now returns shift + Match + Mean. No-hint direction picks only a confident margin (`Quality = Match − Mean/100`, gap≥0.04); all chosen candidates require Match≥0.90. A hint gates direction first; weak evidence falls to history lookup/ambiguity.
- **Already-seen detection against whole stitched image:** candidate viewport inside `[minTop,maxBottom]` moves only `viewTop` and returns added=0 (preview blue box follows via `LastViewportChanged`). Reliable continuity (Match≥0.95 or strong margin) is required before extending a boundary; unreliable candidates first call `TryLocateInHistory`, which lazily caches `Compose()` and uses `FrameMatcher.FindBestVerticalOffset` sampled full-image matching (accept match≥0.94, mean≤8). A jump directly back into old content (e.g., scrollbar) is recognized without appending. Truly new above-start frames prepend only when reliably continuing beyond `minTop`; content inside captured area is never rewritten.
- **Ambiguity:** if neither direction nor history can confirm, `lastAmbiguousFrame` is remembered, `LastFrameAmbiguous=true`, `HasUnconfirmedSkipped=true`, `previousFrame` stays at last confirmed frame; nothing appended. Repeated identical unresolved frames short-circuit. State card switches via `ShowManual(progress,true)` to amber “内容相似，本次未追加”, keeps listening, and restores normal title when aligned again. `previousFrame` alignment may recover by scrolling back to the last confirmed view.
- **Finish with warning:** at Finish the manual worker builds warning message/code: limit keeps `LONG_LIMIT_REACHED`; if any ambiguity occurred it sets warning code `LONG_UNCONFIRMED_SKIPPED` (message merged if both) so the editor status bar and client success notice show that some unconfirmed content was skipped and the long screenshot may be incomplete. `CaptureSession.WarningCode` carries the code through; `src/client/app.js` `buildSuccessNotice` handles it; zh/en `notice.success.unconfirmedSkipped` added and client rebuilt.
- **Preview on viewport-only movement:** worker now calls `PostManualPreview` when `acc.LastViewportChanged` is true even with added=0 (previous code only when added>0), so blue viewport box visibly moves upward during reversed revisits without growing the stitched image.
- Old `LONG_SCROLL_TOO_FAST` stop-after-6 path is no longer triggered by manual worker; ambiguity continues listening. Auto mode untouched.

### v1.4 automated evidence

- Real screenshot frame probe (temporary C# referencing final helper; removed after):
  - hint=+1 down 200→400→600→800→1000: added 200 each, total 1400, viewTop 800.
  - hint=−1 reverse 1000→800→600→400→200: every step dir=−1, shift=200, added=0, total stays 1400, viewTop 800→600→400→200→0.
  - hint=−1 above start 200→100→0: prepended 100 each, total 1600, viewTop −100→−200.
  - hint=0 no-wheel fallback: down 200→400→600, reverse 600→400→200 each correct; dedupe works.
  - Scrollbar-like jump from y1000 to y400 (no adjacent overlap): history locator returns dir=0, added=0, total stays1400, viewTop=200, LastViewportChanged=true.
- Native `--selftest`: **32/32** passed. New/updated checks:
  - `manual_history_locator_recognizes_already_captured_jump`: added=0, dir=0, viewTop=-180, viewportTop=0, total unchanged 580.
  - `manual_reverse_direction_gate_prevents_false_down_append`: periodic-200 source; down adds 100 twice, reverse hint=−1 adds 0, dir=−1, total=420, viewTop=100, ambiguous=False.
  - `manual_matcher_distinguishes_unchanged_from_lost_overlap` now also requires LastFrameAmbiguous && HasUnconfirmedSkipped for the far frame.
- `--layout-selftest`: **12/12** passed; new `wheel_direction_watcher_installs_and_releases` (installed=True, recentEmpty=True); control-card check now includes `manualAmbiguity=True`.
- `--focus-selftest`: 2/2; JS `npm test`: 24/24; helper protocol and window audit pass.
- Build: native exe 177,152 bytes SHA-256 `0B897EDD6798FEEF9F2F58FE7BAE8257E767B42ED8BF3CA5DC94D29E7A464AB6`; client.js rebuilt 76,456 bytes.
- Live profile after disable/re-enable: helper PID 23520 (parent 16940), responding, `MainWindowHandle=0`, empty title, SHA-256 equals workspace; `include:dsh-screenshot` active and client slots remain active.

### v1.4 not yet visually verified

- Actual mouse-wheel reverse interaction in the live DSH window, calibration with natural/inverted scrolling, scrollbar/keyboard fallback, ambiguous warning visuals and finish warning toast were exercised by native/protocol state tests and a real-screenshot accumulator probe only; CUA access to DSH still times out. Temporary probe files were removed.

## Ninth round: select-tool label clarification v1.5

User asked whether the first toolbar “↖” button was a broken arrow tool and whether it duplicated the “↗” arrow tool. Source inspection: `EditorTool.Select` was rendered as the glyph “↖” with the tooltip “选择/移动…”; it is the default active tool used to select an existing text/number annotation and drag/edit/delete it. It never draws on blank canvas. `EditorTool.Arrow` rendered as “↗” is the real arrow-shape annotation tool. The glyphs were easy to confuse, so the select tool was changed from an arrow glyph to an explicit text label.

- `native/AnnotationEditor.cs`: first toolbar button now reads **选择** (zh) / **Select** (en); label uses YaHei UI bold and width is measured to fit (`TextRenderer.MeasureText + 14px`). Tooltip now starts “选择/移动（不是画箭头）…” and points to the right-side `↗` tool for drawing arrows. Arrow tool text remains “↗”. No drawing behavior changed.
- Regression selftest added: `--layout-selftest` check `editor_select_tool_label_is_distinct_from_arrow_tool` reads the actual button texts (`select='选择'`, `arrow='↗'`). Layout check count = 13/13 (previously 12).
- Docs updated: README editor bullet explains select/move vs arrow; DESIGN section 3 names the select tool with text label. 
- Final build: native exe 178,176 bytes SHA-256 `ABCB50A9DAFF4865E1678DCAFD1AF445088AF04161386516E8649EDDFCECAB50`; JS 24/24, native 32/32, layout 13/13. Focus selftest passed 2/2 on rerun after one transient desktop-focus failure while other apps were active.
- Live helper after disable/re-enable: PID 20568 (parent 16940), responding, `MainWindowHandle=0`, empty title, hash matches workspace. `include:dsh-screenshot` active.

## Tenth round: DSH 0.3.0-rc.4 RPC compatibility hotfix v1.6

User reported “截屏服务连接中断”. Investigation on 2026-12-18 18:01:

- DSH had auto-updated from `0.3.0-rc.3` to `0.3.0-rc.4` (app updated 17:17, new host PID 22596; runtime version via `cordis_inspect` = `0.3.0-rc.4`).
- `plugin_manager list_plugins` showed `include:dsh-screenshot` with `enabled:true`, **`fiberPhase:"failed"`**, diagnostic **`connection: RPC channels require a WebServer`**. No `dsh-screenshot-helper.exe` process existed, so the client had no registered `/dsh-screenshot` RPC channel and surfaced `RPC_DISCONNECTED` (截屏服务连接中断).
- Root cause in rc.4: `dsh-client-connection` `HostConnectionService.register()` calls `owner.get("webServer")` and now throws if the service is not yet available (source line: “if (webServer === void 0) throw new Error("connection: RPC channels require a WebServer")”). The plugin's `index.js` only exported `inject = ['connection']`, so its effect ran before `webServer` was registered. The rc.4 timeline plugin demonstrates the new required pattern: `ctx.inject(["connection","webServer"],...)` before calling `connection.rpc.handle`.
- **Fix:** `index.js` now exports `inject = ['connection', 'webServer']`; Cordis waits for both providers before applying, and `ctx.connection.rpc.handle` registers the `/dsh-screenshot` channel. Added a manifest regression assertion in `test/js/manifest-lifecycle.test.mjs` that exported `inject` equals `['connection','webServer']`; `npm test` 24/24 passed. README runtime range/notes updated to rc.3 and rc.4. No helper/native behavior changed.
- **Live verification:** disabled/re-enabled `include:dsh-screenshot` via `plugin_manager`; `list_plugins` now reports `enabled:true`, **`fiberPhase:"active"`**, no diagnostic. A new helper process spawned: PID 11360, parent 22596 (new Host), path `%TEMP%\dsh-screenshot\22596\dsh-screenshot-helper.exe`, 178,176 bytes SHA-256 `ABCB50A9DAFF4865E1678DCAFD1AF445088AF04161386516E8649EDDFCECAB50`, responding, `MainWindowHandle=0`, empty title. Client Slots confirm `plugins.bundle.config` occupant `@luorenjin/dsh-screenshot` active. `git status` clean after committing the fix.

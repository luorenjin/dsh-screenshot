window.__ModuleLoader__.load({
  id: '@luorenjin/dsh-screenshot',
  factory(require) {
    const React = require('react');
    const h = React.createElement;
    const { useState, useEffect, useRef, useMemo, useCallback } = React;
    const NS = 'dsh-screenshot';
    const CHANNEL = '/dsh-screenshot';
    const DICT_ZH = __DICT_ZH__;
    const DICT_EN = __DICT_EN__;
    /*__ACCELERATOR__*/

    const MODE_LABELS = {
      fullscreen: 'entry.menuFullscreen',
      rectangle: 'entry.menuRectangle',
      circle: 'entry.menuCircle',
      long: 'entry.menuLong',
    };

    const CSS = `
.dsh-ss-root{position:relative;display:inline-flex;align-items:center;font-family:inherit}
.dsh-ss-split{display:inline-flex;align-items:center;background:var(--dsw-alias-bg-layer-1);border:1px solid var(--dsw-alias-border-l1);border-radius:999px;overflow:hidden}
.dsh-ss-main,.dsh-ss-arrow{appearance:none;border:0;background:transparent;color:var(--dsw-alias-label-secondary);display:inline-flex;align-items:center;justify-content:center;height:24px;cursor:pointer;padding:0;font:inherit;line-height:1;transition:background 120ms ease,color 120ms ease}
.dsh-ss-main{padding:0 8px 0 7px;gap:4px;font-size:12px}
.dsh-ss-arrow{width:22px;border-left:1px solid var(--dsw-alias-border-l1)}
.dsh-ss-main:hover,.dsh-ss-arrow:hover,.dsh-ss-arrow[aria-expanded="true"]{background:var(--dsw-alias-bg-layer-2);color:var(--dsw-alias-label-primary)}
.dsh-ss-main:focus-visible,.dsh-ss-arrow:focus-visible,.dsh-ss-menu-item:focus-visible,.dsh-ss-btn:focus-visible,.dsh-ss-input:focus-visible,.dsh-ss-record:focus-visible{outline:2px solid var(--dsw-alias-brand-primary);outline-offset:1px}
.dsh-ss-main:disabled,.dsh-ss-arrow:disabled,.dsh-ss-btn:disabled{opacity:.55;cursor:default}
.dsh-ss-warn-dot{position:absolute;top:-2px;right:-2px;width:8px;height:8px;border-radius:50%;background:var(--dsw-alias-state-warn-primary);border:1px solid var(--dsw-alias-bg-base);pointer-events:none}
.dsh-ss-warn-dot--error{background:var(--dsw-alias-state-error-primary)}
.dsh-ss-tooltip{position:absolute;bottom:calc(100% + 7px);left:50%;transform:translateX(-50%);white-space:nowrap;background:var(--dsw-alias-bg-overlay);color:var(--dsw-alias-label-primary);border:1px solid var(--dsw-alias-border-l1);border-radius:6px;padding:4px 8px;font-size:12px;line-height:18px;pointer-events:none;z-index:20}
.dsh-ss-menu{box-sizing:border-box;padding:5px;background:var(--dsw-alias-bg-overlay);color:var(--dsw-alias-label-primary);border:1px solid var(--dsw-alias-border-l1);border-radius:10px;display:flex;flex-direction:column;gap:1px;font-size:13px}
.dsh-ss-menu-item{appearance:none;border:0;background:transparent;color:var(--dsw-alias-label-primary);display:flex;align-items:center;justify-content:space-between;gap:10px;width:100%;padding:7px 9px;border-radius:6px;font:inherit;text-align:left;cursor:pointer;line-height:20px}
.dsh-ss-menu-item:hover,.dsh-ss-menu-item[data-active="true"]{background:var(--dsw-alias-bg-layer-2)}
.dsh-ss-menu-check{color:var(--dsw-alias-brand-primary);font-size:12px;min-width:12px}
.dsh-ss-menu-sep{height:1px;background:var(--dsw-alias-border-l1);margin:4px 3px}
.dsh-ss-modal-backdrop{position:fixed;inset:0;z-index:2147483100;display:flex;align-items:center;justify-content:center;padding:20px;background:var(--dsw-alias-bg-overlay);background:color-mix(in srgb,var(--dsw-alias-bg-overlay) 78%,transparent)}
.dsh-ss-dialog{width:min(520px,100%);max-height:calc(100vh - 40px);overflow:auto;background:var(--dsw-alias-bg-layer-1);color:var(--dsw-alias-label-primary);border:1px solid var(--dsw-alias-border-l2);border-radius:14px;padding:18px 20px 20px;box-sizing:border-box;font-size:13px;line-height:20px}
.dsh-ss-dialog-head{display:flex;align-items:center;justify-content:space-between;gap:12px;margin-bottom:10px}
.dsh-ss-dialog-title{margin:0;font-size:16px;line-height:24px;font-weight:600;color:var(--dsw-alias-label-primary)}
.dsh-ss-close{appearance:none;border:0;background:transparent;color:var(--dsw-alias-label-secondary);width:28px;height:28px;border-radius:6px;font-size:18px;line-height:1;cursor:pointer}
.dsh-ss-close:hover{background:var(--dsw-alias-bg-layer-2);color:var(--dsw-alias-label-primary)}
.dsh-ss-form{display:flex;flex-direction:column;gap:14px}
.dsh-ss-config{display:flex;flex-direction:column;gap:10px;padding:14px 16px;border:1px solid var(--dsw-alias-border-l1);border-radius:12px;background:var(--dsw-alias-bg-layer-1);color:var(--dsw-alias-label-primary);font-size:13px;line-height:20px;box-sizing:border-box}
.dsh-ss-config-title{margin:0;font-size:15px;line-height:22px;font-weight:600}
.dsh-ss-section{display:flex;flex-direction:column;gap:8px;padding:12px;border:1px solid var(--dsw-alias-border-l1);border-radius:10px;background:var(--dsw-alias-bg-base)}
.dsh-ss-section-title{margin:0;font-size:13px;line-height:20px;font-weight:600;color:var(--dsw-alias-label-primary)}
.dsh-ss-hint{margin:0;color:var(--dsw-alias-label-secondary);font-size:12px;line-height:18px}
.dsh-ss-status{margin:0;color:var(--dsw-alias-label-secondary);font-size:12px;line-height:18px}
.dsh-ss-status--warn{color:var(--dsw-alias-state-warn-primary)}
.dsh-ss-status--ok{color:var(--dsw-alias-state-success-primary)}
.dsh-ss-status--error{color:var(--dsw-alias-state-error-primary)}
.dsh-ss-row{display:flex;align-items:center;gap:8px;flex-wrap:wrap}
.dsh-ss-btn{appearance:none;border:1px solid var(--dsw-alias-border-l2);background:var(--dsw-alias-bg-layer-2);color:var(--dsw-alias-label-primary);min-height:28px;padding:3px 10px;border-radius:7px;font:inherit;font-size:12px;line-height:18px;cursor:pointer}
.dsh-ss-btn:hover{background:var(--dsw-alias-bg-layer-1)}
.dsh-ss-btn--primary{border-color:var(--dsw-alias-brand-primary);color:var(--dsw-alias-brand-primary)}
.dsh-ss-btn:disabled{opacity:.55;cursor:default}
.dsh-ss-input{box-sizing:border-box;flex:1;min-width:180px;min-height:28px;padding:3px 8px;border:1px solid var(--dsw-alias-border-l2);border-radius:7px;background:var(--dsw-alias-bg-base);color:var(--dsw-alias-label-primary);font:inherit;font-size:12px;line-height:18px}
.dsh-ss-record{appearance:none;min-height:30px;padding:4px 10px;border:1px dashed var(--dsw-alias-border-l2);border-radius:7px;background:var(--dsw-alias-bg-base);color:var(--dsw-alias-label-primary);font:inherit;font-size:12px;line-height:18px;text-align:left;cursor:pointer;flex:1;min-width:170px}
.dsh-ss-record[data-recording="true"]{border-color:var(--dsw-alias-brand-primary);border-style:solid;color:var(--dsw-alias-brand-primary)}
.dsh-ss-notices{position:fixed;top:56px;right:16px;z-index:2147483200;display:flex;flex-direction:column;gap:8px;width:min(400px,calc(100vw - 32px));pointer-events:none;font-family:inherit}
.dsh-ss-notice{pointer-events:auto;box-sizing:border-box;display:flex;align-items:flex-start;gap:10px;padding:12px 10px 12px 12px;border:1px solid var(--dsw-alias-border-l1);border-radius:12px;background:var(--dsw-alias-bg-overlay);color:var(--dsw-alias-label-primary);font-size:13px;line-height:19px;box-shadow:0 6px 20px color-mix(in srgb,var(--dsw-alias-label-primary) 14%,transparent)}
.dsh-ss-notice-icon{flex:none;width:20px;height:20px;border-radius:50%;display:inline-flex;align-items:center;justify-content:center;font-size:12px;font-weight:600;line-height:1;color:var(--dsw-alias-brand-primary);background:color-mix(in srgb,currentColor 14%,transparent)}
.dsh-ss-notice--success .dsh-ss-notice-icon{color:var(--dsw-alias-state-success-primary)}
.dsh-ss-notice--warning .dsh-ss-notice-icon{color:var(--dsw-alias-state-warn-primary)}
.dsh-ss-notice--error .dsh-ss-notice-icon{color:var(--dsw-alias-state-error-primary)}
.dsh-ss-notice-body{flex:1;min-width:0;display:flex;flex-direction:column;gap:2px}
.dsh-ss-notice-title{font-weight:600;color:var(--dsw-alias-label-primary);overflow-wrap:anywhere}
.dsh-ss-notice-detail{color:var(--dsw-alias-label-secondary);font-size:12px;line-height:18px;white-space:pre-wrap;overflow-wrap:anywhere}
.dsh-ss-notice-close{appearance:none;flex:none;display:inline-flex;align-items:center;justify-content:center;width:26px;height:26px;margin:-3px -2px 0 0;padding:0;border-radius:7px;border:1px solid transparent;background:transparent;color:var(--dsw-alias-label-secondary);cursor:pointer}
.dsh-ss-notice-close:hover{background:var(--dsw-alias-bg-layer-2);border-color:var(--dsw-alias-border-l1);color:var(--dsw-alias-label-primary)}
`;

    function errorDisplay(error, t) {
      const code = (error && error.code) || 'INTERNAL';
      const raw = (error && error.message) || '';
      const key = `error.${code}`;
      const localized = t(key);
      let title = localized !== key ? localized : (raw || code);
      let detail = raw;
      if (detail.startsWith(`${code}:`)) detail = detail.slice(code.length + 1).trim();
      if (detail === title || detail === code) detail = '';
      return detail ? t('error.formatDetail', { title, code, detail }) : t('error.format', { title, code });
    }

    function makeError(code, message) {
      const error = new Error(message || code);
      error.code = code;
      return error;
    }

    function useRuntime(runtime) {
      const [, setTick] = useState(0);
      useEffect(() => {
        const unsubscribe = runtime.subscribe(() => setTick(value => value + 1));
        return () => { unsubscribe(); };
      }, [runtime]);
      return runtime.getSnapshot();
    }

    function StyleTag() {
      return h('style', { 'data-dsh-screenshot-style': '' }, CSS);
    }

    function ScreenshotIcon() {
      return h('svg', { viewBox: '0 0 18 18', width: 14, height: 14, 'aria-hidden': true, fill: 'none', stroke: 'currentColor', strokeWidth: 1.7, strokeLinecap: 'round', strokeLinejoin: 'round' },
        h('path', { d: 'M2.2 6.2V3.4c0-.66.54-1.2 1.2-1.2h2.8' }),
        h('path', { d: 'M11.8 2.2h2.8c.66 0 1.2.54 1.2 1.2v2.8' }),
        h('path', { d: 'M15.8 11.8v2.8c0 .66-.54 1.2-1.2 1.2h-2.8' }),
        h('path', { d: 'M6.2 15.8H3.4c-.66 0-1.2-.54-1.2-1.2v-2.8' }),
        h('circle', { cx: 9, cy: 9, r: 2.9 }),
        h('circle', { cx: 13.4, cy: 4.7, r: 0.8, fill: 'currentColor', stroke: 'none' }),
      );
    }

    function createRuntime(ctx, t) {
      const store = {
        snapshot: { rpcState: null, rpcError: null, settingsOpen: false, notices: [], uiEpoch: 0 },
        listeners: new Set(),
        get() { return this.snapshot; },
        set(patch) {
          this.snapshot = { ...this.snapshot, ...patch };
          for (const listener of [...this.listeners]) {
            try { listener(); } catch (error) { console.error('dsh-screenshot: store listener failed', error); }
          }
        },
      };
      let noticeSeq = 0;
      let pollTimer = null;
      let pollInFlight = false;
      let disposed = false;
      const successTimers = new Set();
      const ACK_STORAGE_KEY = 'dsh-screenshot.acks.v1';
      const runtime = {
        subscribe(listener) { store.listeners.add(listener); return () => store.listeners.delete(listener); },
        getSnapshot() { return store.get(); },
        rpcState: null,
        recentMainSessionId: null,
        activeMainSessionId: null,
        lastDockSessionId: null,
        composerCards: new Map(),
        cardMeta: new WeakMap(),
        sessionStates: new Map(),
        inputStates: new Map(),
        accessStates: new Map(),
        mainSessionIds: new Set(),
        dockTargets: new Map(),
        localAcks: new Map(),
        handledIds: new Set(),
        deliveringId: null,
        hotkeyWarned: false,
        persistAcks() {
          try {
            if (runtime.localAcks.size === 0) sessionStorage.removeItem(ACK_STORAGE_KEY);
            else sessionStorage.setItem(ACK_STORAGE_KEY, JSON.stringify([...runtime.localAcks.entries()]));
          } catch {}
        },
        loadPersistedAcks() {
          try {
            const raw = sessionStorage.getItem(ACK_STORAGE_KEY);
            if (!raw) return;
            const entries = JSON.parse(raw);
            if (!Array.isArray(entries)) return;
            for (const entry of entries) {
              if (!Array.isArray(entry) || entry.length !== 2) continue;
              const [id, payload] = entry;
              if (typeof id === 'string' && payload && (payload.outcome === 'attached' || payload.outcome === 'failed')) {
                runtime.localAcks.set(id, payload);
                runtime.handledIds.add(id);
              }
            }
          } catch {}
        },
        setNoticeTimer(callback, ms) {
          const timer = setTimeout(() => { successTimers.delete(timer); callback(); }, ms);
          successTimers.add(timer);
          return timer;
        },
        notice(level, title, detail, code) {
          const id = `notice-${++noticeSeq}`;
          const notice = { id, level, title, detail: detail || '', code: code || undefined };
          store.set({ notices: [...store.get().notices, notice] });
          if (level === 'success' || level === 'info') {
            runtime.setNoticeTimer(() => runtime.dismissNotice(id), level === 'success' ? 5000 : 7000);
          }
          return id;
        },
        dismissNotice(id) {
          store.set({ notices: store.get().notices.filter(notice => notice.id !== id) });
        },
        errorNotice(error, options = {}) {
          const code = error && error.code || 'INTERNAL';
          const key = `error.${code}`;
          const localized = t(key);
          const title = localized !== key ? localized : t('error.INTERNAL');
          return runtime.notice('error', title, options.detail || '', code);
        },
        async rpc(endpoint, payload) {
          try {
            const result = await ctx.connection.rpc.call(CHANNEL, endpoint, payload || {});
            if (!result || typeof result !== 'object' || typeof result.ok !== 'boolean') {
              return { ok: false, error: { code: 'RPC_DISCONNECTED', message: 'Invalid response envelope', details: {} } };
            }
            return result;
          } catch (error) {
            return { ok: false, error: { code: 'RPC_DISCONNECTED', message: error && error.message ? error.message : String(error), details: {} } };
          }
        },
        closeTransientUi() {
          store.set({ settingsOpen: false, uiEpoch: store.get().uiEpoch + 1 });
        },
        openSettings() {
          store.set({ settingsOpen: true, uiEpoch: store.get().uiEpoch + 1 });
        },
        closeSettings() {
          store.set({ settingsOpen: false });
        },
        async startMode(mode, sessionId) {
          const ui = store.get();
          if (ui.uiEpoch >= 0) store.set({ uiEpoch: ui.uiEpoch + 1 });
          const result = await runtime.rpc('start', { mode, origin: 'dock', sessionId });
          if (!result.ok) {
            runtime.errorNotice(result.error);
            return false;
          }
          if (result.value && result.value.captureId) runtime.dockTargets.set(result.value.captureId, sessionId);
          runtime.lastDockSessionId = sessionId;
          void runtime.pollState();
          return true;
        },
        async registerHotkey(accelerator) {
          const parsed = parseAccelerator(accelerator);
          if (!parsed.ok) return { ok: false, error: { code: 'HOTKEY_INVALID', message: parsed.message, details: { field: 'accelerator' } } };
          const result = await runtime.rpc('registerHotkey', { accelerator: parsed.accelerator });
          if (result.ok) void runtime.pollState();
          return result;
        },
        async setOversizedDirectory(path) {
          const result = await runtime.rpc('setOversizedDirectory', { path });
          if (result.ok) void runtime.pollState();
          return result;
        },
        async pickOversizedDirectory(current) {
          return await runtime.rpc('pickOversizedDirectory', current ? { current } : {});
        },
        async flushAck(id) {
          const payload = runtime.localAcks.get(id);
          if (!payload) return true;
          const result = await runtime.rpc('ack', payload);
          if (result.ok) {
            runtime.localAcks.delete(id);
            runtime.persistAcks();
            void runtime.pollState();
            return true;
          }
          return false;
        },
        async pollState() {
          if (disposed || pollInFlight) return;
          pollInFlight = true;
          try {
            const result = await runtime.rpc('state', {});
            if (result.ok) {
              runtime.rpcState = result.value;
              store.set({ rpcState: result.value, rpcError: null });
              runtime.onState(result.value);
            } else {
              store.set({ rpcError: result.error });
            }
          } finally {
            pollInFlight = false;
          }
        },
        onState(state) {
          if (state.hotkeyConflict && !runtime.hotkeyWarned) {
            runtime.hotkeyWarned = true;
            const hotkey = state.settings && state.settings.hotkey ? state.settings.hotkey : state.hotkey;
            runtime.notice('warning', t('notice.hotkeyConflictTitle'), t('notice.hotkeyConflict', { hotkey }), 'HOTKEY_CONFLICT');
          }
          if (!state.hotkeyConflict && state.hotkeyRegistered) runtime.hotkeyWarned = false;
          if (!state.pending) {
            if (runtime.localAcks.size > 0) { runtime.localAcks.clear(); runtime.persistAcks(); }
            runtime.handledIds.clear();
          }
          if (state.pending) {
            const pending = state.pending;
            if (runtime.localAcks.has(pending.id)) {
              void runtime.flushAck(pending.id);
            } else if (!runtime.handledIds.has(pending.id) && runtime.deliveringId !== pending.id) {
              void runtime.deliverPending(pending);
            }
          }
        },
        activeMainFromDom() {
          const root = document.querySelector('[data-conversation-content][data-conversation-variant="main"]');
          const id = root && root.getAttribute('data-conversation-session');
          return id || null;
        },
        resolveTarget(pending) {
          if (pending.origin === 'dock') {
            return runtime.dockTargets.get(pending.id) || runtime.lastDockSessionId || runtime.activeMainFromDom() || runtime.activeMainSessionId || runtime.recentMainSessionId;
          }
          return runtime.activeMainFromDom() || runtime.activeMainSessionId || runtime.recentMainSessionId;
        },
        async waitFor(predicate, timeoutMs) {
          const deadline = Date.now() + (timeoutMs || 1200);
          while (Date.now() <= deadline) {
            const value = predicate();
            if (value) return value;
            await new Promise(resolve => setTimeout(resolve, 40));
          }
          return null;
        },
        async fetchArtifacts(pending) {
          const files = [];
          const isSliced = pending.oversized && pending.sliceCount > 0;
          const count = isSliced ? pending.sliceCount : 1;
          for (let index = 0; index < count; index += 1) {
            const payload = isSliced ? { id: pending.id, index } : { id: pending.id };
            const result = await runtime.rpc('artifact', payload);
            if (!result.ok) throw makeError(result.error && result.error.code || 'ARTIFACT_EXPIRED', result.error && result.error.message);
            const value = result.value;
            let bytes = value && value.bytes;
            if (bytes instanceof ArrayBuffer) bytes = new Uint8Array(bytes);
            if (!(bytes instanceof Uint8Array) || bytes.byteLength === 0) throw makeError('ARTIFACT_EXPIRED', 'Artifact RPC returned no PNG bytes');
            const name = value && typeof value.name === 'string' && value.name ? value.name : `DSH Screenshot ${index + 1}.png`;
            const bytesCopy = new Uint8Array(bytes.byteLength);
            bytesCopy.set(bytes);
            files.push(new File([bytesCopy], name, { type: 'image/png', lastModified: Date.now() }));
          }
          return files;
        },
        async ensureTargetReady(target, pending) {
          let card = runtime.composerCards.get(target);
          let tracked = !!card;
          if (!card) {
            const mainRoot = document.querySelector('[data-conversation-content][data-conversation-variant="main"]');
            if (mainRoot && mainRoot.getAttribute('data-conversation-session') === target) {
              card = mainRoot.querySelector('[data-composer-card]');
            }
          }
          if (!card) {
            if (pending.origin === 'dock') {
              try {
                const uiWorkspace = ctx.get && ctx.get('uiWorkspace');
                if (uiWorkspace && typeof uiWorkspace.openSession === 'function') uiWorkspace.openSession(target);
              } catch {}
            }
            card = await runtime.waitFor(() => runtime.composerCards.get(target), 1600);
            tracked = !!card;
          }
          if (!card) throw makeError('NO_ATTACH_TARGET', 'The target conversation composer is not mounted');
          const sessionState = runtime.sessionStates.get(target);
          if (sessionState && (sessionState.removed || sessionState.subagent !== null)) {
            throw makeError('NO_ATTACH_TARGET', 'The target is not an active main conversation');
          }
          let inputState = runtime.inputStates.get(target);
          if (tracked && !inputState) inputState = await runtime.waitFor(() => runtime.inputStates.get(target), 1200);
          if (tracked && !inputState) throw makeError('NO_ATTACH_TARGET', 'The target composer state is unavailable');
          if (inputState && (inputState.phase === 'adjudicating' || inputState.phase === 'submitting' || inputState.phase === 'sending')) {
            throw makeError('COMPOSER_BUSY', `The composer is currently ${inputState.phase}`);
          }
          const access = runtime.accessStates.get(target);
          if (access && access.upload === false) throw makeError('NO_ATTACH_TARGET', 'File upload access is not available for this composer');
          // Our settings dialog/menu must close before the host paste router can see the composer.
          const deadline = Date.now() + 600;
          for (;;) {
            const foreground = [...document.querySelectorAll('[role="dialog"][aria-modal="true"], [data-menu-popup], [role="menu"]')].at(-1);
            const connected = card.isConnected && card.closest('[inert], [hidden]') === null;
            if (connected && (!foreground || foreground.contains(card))) break;
            if (Date.now() > deadline) {
              if (!connected) throw makeError('NO_ATTACH_TARGET', 'The target composer is hidden or inert');
              throw makeError('COMPOSER_BUSY', 'Another dialog or menu is open over the composer');
            }
            await new Promise(resolve => setTimeout(resolve, 40));
          }
          return { card, before: runtime.inputStates.get(target) || inputState || { phase: 'plain', attachmentCount: 0 }, tracked };
        },
        async deliverPending(pending) {
          if (runtime.deliveringId || runtime.handledIds.has(pending.id)) return;
          runtime.deliveringId = pending.id;
          try {
            if (!pending.deliverable || pending.failure) {
              const code = pending.failure && pending.failure.code || 'ATTACH_FAILED';
              await runtime.failDelivery(pending, code, pending.failure && pending.failure.message);
              return;
            }
            const target = runtime.resolveTarget(pending);
            if (!target) throw makeError('NO_ATTACH_TARGET', 'No recently focused main conversation composer is available');
            const ready = await runtime.ensureTargetReady(target, pending);
            const files = await runtime.fetchArtifacts(pending);
            const editor = ready.card.querySelector('[contenteditable="true"], [contenteditable=""]');
            if (!editor) throw makeError('ATTACH_FAILED', 'The target composer editor was not found');
            try { editor.focus({ preventScroll: true }); } catch {}
            if (!ready.card.contains(document.activeElement)) throw makeError('COMPOSER_BUSY', 'The target composer cannot receive focus');
            const transfer = new DataTransfer();
            for (const file of files) transfer.items.add(file);
            let event;
            try {
              event = new ClipboardEvent('paste', { clipboardData: transfer, bubbles: true, cancelable: true, composed: true });
            } catch (error) {
              event = new Event('paste', { bubbles: true, cancelable: true, composed: true });
              Object.defineProperty(event, 'clipboardData', { value: transfer });
            }
            document.body.dispatchEvent(event);
            if (!event.defaultPrevented) {
              const after = runtime.inputStates.get(target);
              if (after && after.phase !== 'plain') throw makeError('COMPOSER_BUSY', `The composer is currently ${after.phase}`);
              throw makeError('ATTACH_FAILED', 'DSH composer paste intake did not accept the files');
            }
            if (ready.tracked) {
              const expected = ready.before.attachmentCount + files.length;
              const attached = await runtime.waitFor(() => {
                const state = runtime.inputStates.get(target);
                return state && state.attachmentCount >= expected ? state : null;
              }, 1800);
              if (!attached) throw makeError('ATTACH_FAILED', 'The files were not observed in the target composer attachment list');
            } else {
              await new Promise(resolve => setTimeout(resolve, 120));
            }
            runtime.handledIds.add(pending.id);
            runtime.localAcks.set(pending.id, { id: pending.id, outcome: 'attached', attachedCount: files.length });
            runtime.persistAcks();
            const notice = runtime.buildSuccessNotice(pending, files.length);
            runtime.notice(notice.level, notice.title, notice.detail);
            await runtime.flushAck(pending.id);
          } catch (error) {
            const code = error && error.code ? error.code : 'ATTACH_FAILED';
            await runtime.failDelivery(pending, code, error && error.message ? error.message : String(error));
          } finally {
            if (runtime.deliveringId === pending.id) runtime.deliveringId = null;
          }
        },
        buildSuccessNotice(pending, count) {
          let level = 'success';
          let title;
          let detail = '';
          if (pending.oversized && pending.sliceCount > 0) {
            title = t('notice.success.slicesTitle', { count: pending.sliceCount });
            if (pending.savedPath) detail = t('notice.success.savedPath', { path: pending.savedPath });
          } else {
            title = t(pending.clipboard === 'ok' ? 'notice.success.title' : 'notice.success.titleAttached');
          }
          const extras = [];
          if (pending.clipboard !== 'ok') {
            extras.push(t('notice.success.clipboardFailed'));
            level = 'warning';
          }
          const warnings = Array.isArray(pending.warnings) ? pending.warnings : [];
          if (warnings.some(w => w && w.code === 'LONG_LIMIT_REACHED')) {
            extras.push(t('notice.success.limit'));
            level = 'warning';
          }
          if (warnings.some(w => w && w.code === 'LONG_UNCONFIRMED_SKIPPED')) {
            extras.push(t('notice.success.unconfirmedSkipped'));
            level = 'warning';
          }
          if (warnings.some(w => w && w.code === 'FOREGROUND_RESTORE_FAILED')) {
            extras.push(t('notice.foregroundRestoreFailed'));
            level = 'warning';
          }
          if (extras.length > 0) detail = [detail, ...extras].filter(Boolean).join('\n');
          return { level, title, detail };
        },
        buildFailureNotice(pending, code) {
          const attachCodes = ['NO_ATTACH_TARGET', 'COMPOSER_BUSY', 'ATTACH_FAILED'];
          const isAttach = attachCodes.includes(code);
          const warnings = Array.isArray(pending.warnings) ? pending.warnings : [];
          const details = [];
          if (pending.clipboard === 'ok' && isAttach) {
            const detailKey = `notice.attach.detail.${code}`;
            const localized = t(detailKey);
            return {
              level: 'warning',
              title: t('notice.attach.title'),
              detail: localized !== detailKey ? localized : t('notice.attach.detail.ATTACH_FAILED'),
            };
          }
          const key = `error.${code}`;
          const localized = t(key);
          const title = localized !== key ? localized : t('error.INTERNAL');
          if (warnings.some(w => w && w.code === 'FOREGROUND_RESTORE_FAILED')) details.push(t('notice.foregroundRestoreFailed'));
          if (pending.clipboard === 'ok') details.push(t('notice.clipboardOkHint'));
          else if (isAttach) details.push(t('notice.clipboardFailedHint'));
          if (pending.savedPath) details.push(t('notice.error.savedPath', { path: pending.savedPath }));
          if (pending.temporaryPath && (code === 'SAVE_FAILED' || code === 'EXPORT_FAILED' || code === 'UNSPLITTABLE_WIDTH')) {
            details.push(t('notice.error.tempPath', { path: pending.temporaryPath }));
          }
          return { level: 'error', title, detail: details.join('\n') };
        },
        async failDelivery(pending, code, reason) {
          runtime.handledIds.add(pending.id);
          runtime.localAcks.set(pending.id, { id: pending.id, outcome: 'failed', code: code || 'ATTACH_FAILED', attachedCount: 0 });
          runtime.persistAcks();
          const notice = runtime.buildFailureNotice(pending, code || 'ATTACH_FAILED');
          runtime.notice(notice.level, notice.title, notice.detail, code);
          await runtime.flushAck(pending.id);
        },
        attach() {
          runtime.loadPersistedAcks();
          const focusIn = (event) => {
            const target = event.target;
            if (!target || typeof target.closest !== 'function') return;
            const card = target.closest('[data-composer-card]');
            if (!card) return;
            const meta = runtime.cardMeta.get(card);
            if (meta && meta.isMain) runtime.recentMainSessionId = meta.sessionId;
            else if (!meta) {
              const mainRoot = card.closest('[data-conversation-content][data-conversation-variant="main"]');
              const id = mainRoot && mainRoot.getAttribute('data-conversation-session');
              if (id) runtime.recentMainSessionId = id;
            }
          };
          const onVisibility = () => { if (!document.hidden) void runtime.pollState(); };
          const onFocus = () => { void runtime.pollState(); };
          const onReset = () => { void runtime.pollState(); };
          document.addEventListener('focusin', focusIn, true);
          document.addEventListener('visibilitychange', onVisibility);
          window.addEventListener('focus', onFocus);
          let offReset = null;
          try { if (typeof ctx.on === 'function') offReset = ctx.on('connection/reset', onReset); } catch {}
          pollTimer = setInterval(() => { if (!document.hidden) void runtime.pollState(); }, 700);
          void runtime.pollState();
          return () => {
            clearInterval(pollTimer); pollTimer = null;
            document.removeEventListener('focusin', focusIn, true);
            document.removeEventListener('visibilitychange', onVisibility);
            window.removeEventListener('focus', onFocus);
            if (typeof offReset === 'function') { try { offReset(); } catch {} }
          };
        },
        dispose() {
          disposed = true;
          if (pollTimer) { clearInterval(pollTimer); pollTimer = null; }
          for (const timer of successTimers) clearTimeout(timer);
          successTimers.clear();
          store.set({ settingsOpen: false, uiEpoch: store.get().uiEpoch + 1 });
          store.listeners.clear();
        },
      };
      return runtime;
    }

    function MenuIcon(props) {
      const name = props.name;
      const common = { viewBox: '0 0 16 16', width: 14, height: 14, 'aria-hidden': true, fill: 'none', stroke: 'currentColor', strokeWidth: 1.4, strokeLinecap: 'round', strokeLinejoin: 'round' };
      if (name === 'fullscreen') return h('svg', common, h('rect', { x: 2, y: 3, width: 12, height: 10, rx: 1.5 }), h('path', { d: 'M5 6h6M5 8h6M5 10h4' }));
      if (name === 'rectangle') return h('svg', common, h('rect', { x: 2.5, y: 3.5, width: 11, height: 9, rx: 1, strokeDasharray: '2.4 1.8' }));
      if (name === 'circle') return h('svg', common, h('circle', { cx: 8, cy: 8, r: 4.8, strokeDasharray: '2.4 1.8' }));
      if (name === 'long') return h('svg', common, h('rect', { x: 3, y: 1.8, width: 10, height: 12.4, rx: 1.5 }), h('path', { d: 'M8 4.2v6.6M5.8 8.8 8 11l2.2-2.2' }));
      return h('svg', common, h('circle', { cx: 8, cy: 8, r: 2.2 }), h('path', { d: 'M8 2.2v1.6M8 12.2v1.6M2.2 8h1.6M12.2 8h1.6M3.9 3.9l1.1 1.1M11 11l1.1 1.1M12.1 3.9 11 5M5 11l-1.1 1.1' }));
    }

    function SettingsForm(props) {
      const runtime = props.runtime;
      const t = props.t;
      const ui = useRuntime(runtime);
      const state = ui.rpcState;
      const effectiveHotkey = state ? state.settings.hotkey : 'Alt+A';
      const [candidate, setCandidate] = useState(effectiveHotkey);
      const [recording, setRecording] = useState(false);
      const [hotkeyError, setHotkeyError] = useState(null);
      const [hotkeyMessage, setHotkeyMessage] = useState(null);
      const [savingHotkey, setSavingHotkey] = useState(false);
      const [dirInput, setDirInput] = useState(state ? state.settings.oversizedDirectory : '');
      const [dirError, setDirError] = useState(null);
      const [dirMessage, setDirMessage] = useState(null);
      const [savingDir, setSavingDir] = useState(false);
      const [browsing, setBrowsing] = useState(false);
      const lastSyncedHotkey = useRef(effectiveHotkey);
      const lastSyncedDir = useRef(state ? state.settings.oversizedDirectory : '');
      const dirDirty = useRef(false);

      useEffect(() => {
        if (!state) return;
        if (state.settings.hotkey !== lastSyncedHotkey.current) {
          lastSyncedHotkey.current = state.settings.hotkey;
          if (!recording) setCandidate(state.settings.hotkey);
        }
        if (state.settings.oversizedDirectory !== lastSyncedDir.current) {
          lastSyncedDir.current = state.settings.oversizedDirectory;
          if (!dirDirty.current) setDirInput(state.settings.oversizedDirectory);
        }
      }, [state && state.settings.hotkey, state && state.settings.oversizedDirectory, recording]);

      const processKey = useCallback((event) => {
        const result = keyEventToAccelerator(event);
        if (result.kind === 'cancel') { setRecording(false); setCandidate(effectiveHotkey); setHotkeyError(null); return; }
        if (result.kind === 'modifier') {
          const pressed = [];
          if (event.ctrlKey) pressed.push('Ctrl');
          if (event.altKey) pressed.push('Alt');
          if (event.shiftKey) pressed.push('Shift');
          if (event.metaKey) pressed.push('Win');
          setCandidate(pressed.length ? `${pressed.join('+')} + …` : '…');
          return;
        }
        setRecording(false);
        setCandidate(result.accelerator || '');
        if (result.error) { setHotkeyError(result.error); setHotkeyMessage(null); }
        else { setHotkeyError(null); }
      }, [effectiveHotkey]);

      useEffect(() => {
        if (!recording) return undefined;
        const onKeyDown = (event) => {
          event.preventDefault();
          event.stopPropagation();
          processKey(event);
        };
        document.addEventListener('keydown', onKeyDown, true);
        return () => document.removeEventListener('keydown', onKeyDown, true);
      }, [recording, processKey]);

      const saveHotkey = useCallback(async (value) => {
        const parsed = parseAccelerator(value);
        if (!parsed.ok) {
          setHotkeyError(parsed);
          setHotkeyMessage(null);
          return;
        }
        setRecording(false);
        setSavingHotkey(true);
        setHotkeyError(null);
        setHotkeyMessage(null);
        const result = await runtime.registerHotkey(parsed.accelerator);
        setSavingHotkey(false);
        if (result.ok) {
          setCandidate(parsed.accelerator);
          setHotkeyMessage(t('settings.hotkey.saved', { hotkey: parsed.accelerator }));
        } else {
          setHotkeyError(result.error);
        }
      }, [runtime, t]);

      const saveDirectory = useCallback(async (value) => {
        setSavingDir(true);
        setDirError(null);
        setDirMessage(null);
        const result = await runtime.setOversizedDirectory(value);
        setSavingDir(false);
        if (result.ok) {
          dirDirty.current = false;
          setDirInput(result.value.path);
          setDirMessage(t('settings.directory.saved'));
        } else {
          setDirError(result.error);
        }
      }, [runtime, t]);

      const browseDirectory = useCallback(async () => {
        setBrowsing(true);
        setDirError(null);
        setDirMessage(null);
        const result = await runtime.pickOversizedDirectory(dirInput || effectiveDirFallback(state));
        setBrowsing(false);
        if (!result.ok) { setDirError(result.error); return; }
        if (result.value && result.value.cancelled) return;
        if (result.value && result.value.path) {
          dirDirty.current = true;
          setDirInput(result.value.path);
          await saveDirectory(result.value.path);
        }
      }, [runtime, dirInput, saveDirectory, state]);

      const helperLabel = t(`settings.helper.${state ? state.helper : 'starting'}`);
      let statusNode = null;
      if (state) {
        if (state.hotkeyConflict || (state.helper === 'ready' && !state.hotkeyRegistered)) {
          statusNode = h('p', { className: 'dsh-ss-status dsh-ss-status--warn', role: 'status' },
            t('settings.hotkey.conflict', { hotkey: state.settings.hotkey }));
        } else if (state.hotkeyRegistered) {
          statusNode = h('p', { className: 'dsh-ss-status dsh-ss-status--ok', role: 'status' }, t('settings.hotkey.current', { hotkey: state.hotkey }));
        } else {
          statusNode = h('p', { className: 'dsh-ss-status dsh-ss-status--warn', role: 'status' }, t('settings.hotkey.unavailable'));
        }
      }
      const helperDetail = state && state.helper === 'unavailable' && state.helperError
        ? h('p', { className: 'dsh-ss-status dsh-ss-status--error' }, errorDisplay({ code: 'HELPER_UNAVAILABLE', message: state.helperError }, t))
        : null;
      const recordingText = recording ? t('settings.hotkey.recording') : (candidate || t('settings.hotkey.record'));
      return h('div', { className: 'dsh-ss-form' },
        state ? h('p', { className: 'dsh-ss-status' }, t('settings.summary', { hotkey: state.hotkey, helper: helperLabel })) : null,
        helperDetail,
        h('section', { className: 'dsh-ss-section' },
          h('h3', { className: 'dsh-ss-section-title' }, t('settings.hotkey.section')),
          statusNode,
          h('div', { className: 'dsh-ss-row' },
            h('button', {
              type: 'button',
              className: 'dsh-ss-record',
              'data-recording': recording ? 'true' : 'false',
              'aria-label': t('settings.hotkey.record'),
              'aria-pressed': recording,
              onClick: () => { setRecording(true); setCandidate(''); setHotkeyError(null); setHotkeyMessage(null); },
              onKeyDown: (event) => { if (recording) processKey(event); },
              onBlur: () => { if (recording) { setRecording(false); setCandidate(effectiveHotkey); } },
            }, recordingText),
            h('button', { type: 'button', className: 'dsh-ss-btn dsh-ss-btn--primary', disabled: savingHotkey || recording, onClick: () => saveHotkey(candidate) }, savingHotkey ? t('settings.saving') : t('settings.hotkey.save')),
            h('button', { type: 'button', className: 'dsh-ss-btn', disabled: savingHotkey || recording, onClick: () => { setCandidate('Alt+A'); void saveHotkey('Alt+A'); } }, t('settings.hotkey.reset')),
          ),
          hotkeyError ? h('p', { className: 'dsh-ss-status dsh-ss-status--error', role: 'alert' }, errorDisplay(hotkeyError, t)) : null,
          hotkeyMessage ? h('p', { className: 'dsh-ss-status dsh-ss-status--ok', role: 'status' }, hotkeyMessage) : null,
        ),
        h('section', { className: 'dsh-ss-section' },
          h('h3', { className: 'dsh-ss-section-title' }, t('settings.directory.section')),
          h('p', { className: 'dsh-ss-hint' }, t('settings.directory.hint')),
          h('div', { className: 'dsh-ss-row' },
            h('input', {
              type: 'text',
              className: 'dsh-ss-input',
              'aria-label': t('settings.directory.section'),
              placeholder: t('settings.directory.placeholder'),
              spellCheck: false,
              value: dirInput,
              onChange: (event) => { dirDirty.current = true; setDirInput(event.target.value); setDirError(null); setDirMessage(null); },
            }),
            h('button', { type: 'button', className: 'dsh-ss-btn', disabled: browsing || savingDir, onClick: browseDirectory }, browsing ? t('settings.saving') : t('settings.directory.browse')),
            h('button', { type: 'button', className: 'dsh-ss-btn dsh-ss-btn--primary', disabled: savingDir || browsing, onClick: () => saveDirectory(dirInput) }, savingDir ? t('settings.saving') : t('settings.directory.save')),
          ),
          dirError ? h('p', { className: 'dsh-ss-status dsh-ss-status--error', role: 'alert' }, errorDisplay(dirError, t)) : null,
          dirMessage ? h('p', { className: 'dsh-ss-status dsh-ss-status--ok', role: 'status' }, dirMessage) : null,
        ),
      );
    }

    function effectiveDirFallback(state) {
      return state && state.settings ? state.settings.oversizedDirectory : '';
    }

    function SettingsDialog(props) {
      const { runtime, t, Portal } = props;
      const dialogRef = useRef(null);
      const restoreRef = useRef(null);
      useEffect(() => {
        if (!Portal) return undefined;
        restoreRef.current = document.activeElement;
        const dialog = dialogRef.current;
        if (dialog) {
          const focusable = dialog.querySelector('button:not(:disabled), input:not(:disabled), [tabindex="0"]');
          if (focusable) focusable.focus();
        }
        return () => {
          if (restoreRef.current && typeof restoreRef.current.focus === 'function') {
            try { restoreRef.current.focus(); } catch {}
          }
        };
      }, [Portal]);
      const onDialogKeyDown = (event) => {
        const dialog = dialogRef.current;
        if (!dialog) return;
        if (event.key === 'Escape') {
          event.preventDefault();
          event.stopPropagation();
          runtime.closeSettings();
          return;
        }
        if (event.key === 'Tab') {
          const focusable = [...dialog.querySelectorAll('button:not(:disabled), input:not(:disabled), [tabindex="0"]')]
            .filter(node => !node.closest('[hidden], [inert]'));
          if (focusable.length === 0) { event.preventDefault(); return; }
          const first = focusable[0];
          const last = focusable[focusable.length - 1];
          if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
          else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
        }
      };
      if (!Portal) return null;
      return h(Portal, { onKeyDown: onDialogKeyDown },
        h('div', {
          className: 'dsh-ss-modal-backdrop',
          onMouseDown: (event) => { if (event.target === event.currentTarget) runtime.closeSettings(); },
        },
          h('div', {
            ref: dialogRef,
            className: 'dsh-ss-dialog',
            role: 'dialog',
            'aria-modal': 'true',
            'aria-labelledby': 'dsh-ss-settings-title',
            tabIndex: -1,
          },
            h('div', { className: 'dsh-ss-dialog-head' },
              h('h2', { id: 'dsh-ss-settings-title', className: 'dsh-ss-dialog-title' }, t('settings.title')),
              h('button', { type: 'button', className: 'dsh-ss-close', 'aria-label': t('settings.close'), onClick: () => runtime.closeSettings() }, '×'),
            ),
            h(SettingsForm, { runtime, t }),
          ),
        ),
      );
    }

    function ScreenshotDock(props) {
      const { runtime, t, sessionId, useSession, useInput, useAccess, useDocumentPortal } = props;
      const ui = useRuntime(runtime);
      const state = ui.rpcState;
      const input = useInput(s => s);
      const sessionRemoved = useSession(s => s.removed);
      const sessionSubagent = useSession(s => s.subagent);
      const uploadAccess = useAccess ? useAccess('fileUploads/upload') : undefined;
      const rootRef = useRef(null);
      const arrowRef = useRef(null);
      const menuRef = useRef(null);
      const [menuOpen, setMenuOpen] = useState(false);
      const [menuPos, setMenuPos] = useState({ left: 0, bottom: 0 });
      const [activeIndex, setActiveIndex] = useState(0);
      const [tooltipOpen, setTooltipOpen] = useState(false);
      const lastEpoch = useRef(ui.uiEpoch);
      const Portal = useDocumentPortal ? useDocumentPortal() : null;
      const tipId = (React.useId ? React.useId() : `dsh-ss-tip-${sessionId}`) + '-tip';
      const menuId = (React.useId ? React.useId() : `dsh-ss-menu-${sessionId}`) + '-menu';

      useEffect(() => {
        const wrapper = rootRef.current;
        if (!wrapper) return undefined;
        // Slot entries are wrapped by [data-slot-item] / [data-slot] anchors, so walk
        // up to the closest ancestor that owns a composer card rather than assuming
        // a fixed parent depth.
        let card = null;
        let host = wrapper.parentElement;
        for (let depth = 0; host && host !== document.body && depth < 8; depth += 1) {
          const candidate = host.querySelector('[data-composer-card]');
          if (candidate) { card = candidate; break; }
          host = host.parentElement;
        }
        if (card) {
          runtime.composerCards.set(sessionId, card);
          runtime.cardMeta.set(card, { sessionId, isMain: sessionSubagent === null });
        }
        const isMain = sessionSubagent === null;
        if (isMain) {
          runtime.mainSessionIds.add(sessionId);
          runtime.activeMainSessionId = sessionId;
        }
        runtime.sessionStates.set(sessionId, { removed: sessionRemoved === true, subagent: sessionSubagent || null, hasCard: !!card });
        if (uploadAccess !== undefined) runtime.accessStates.set(sessionId, { upload: uploadAccess !== false });
        return () => {
          if (card) {
            if (runtime.composerCards.get(sessionId) === card) runtime.composerCards.delete(sessionId);
            runtime.cardMeta.delete(card);
          }
          runtime.sessionStates.delete(sessionId);
          runtime.accessStates.delete(sessionId);
          if (isMain) {
            runtime.mainSessionIds.delete(sessionId);
            if (runtime.activeMainSessionId === sessionId) {
              const remaining = [...runtime.mainSessionIds];
              runtime.activeMainSessionId = remaining.length ? remaining[remaining.length - 1] : null;
            }
          }
        };
      }, [runtime, sessionId, sessionSubagent, sessionRemoved, uploadAccess]);

      useEffect(() => {
        runtime.inputStates.set(sessionId, {
          phase: input && input.phase ? input.phase : 'plain',
          attachmentCount: input && Array.isArray(input.attachmentIds) ? input.attachmentIds.length : 0,
          draft: input && typeof input.draft === 'string' ? input.draft : '',
        });
        return () => { runtime.inputStates.delete(sessionId); };
      }, [runtime, sessionId, input && input.phase, input && input.attachmentIds, input && input.draft]);

      useEffect(() => {
        if (ui.uiEpoch !== lastEpoch.current) {
          lastEpoch.current = ui.uiEpoch;
          setMenuOpen(false);
        }
      }, [ui.uiEpoch]);

      const items = useMemo(() => ([
        { id: 'fullscreen', label: t('entry.menuFullscreen') },
        { id: 'rectangle', label: t('entry.menuRectangle') },
        { id: 'circle', label: t('entry.menuCircle') },
        { id: 'long', label: t('entry.menuLong') },
        { id: 'settings', label: t('entry.menuSettings'), separatorBefore: true },
      ]), [t]);

      const updateMenuPos = useCallback(() => {
        const button = arrowRef.current;
        if (!button) return;
        const rect = button.getBoundingClientRect();
        const width = 224;
        const left = Math.max(8, Math.min(window.innerWidth - width - 8, rect.right - width));
        const bottom = Math.max(8, window.innerHeight - rect.top + 6);
        setMenuPos({ left, bottom });
      }, []);

      useEffect(() => {
        if (!menuOpen) return undefined;
        updateMenuPos();
        const onResize = () => updateMenuPos();
        const onScroll = () => updateMenuPos();
        const onPointerDown = (event) => {
          const target = event.target;
          if (menuRef.current && menuRef.current.contains(target)) return;
          if (arrowRef.current && arrowRef.current.contains(target)) return;
          setMenuOpen(false);
        };
        window.addEventListener('resize', onResize);
        window.addEventListener('scroll', onScroll, true);
        document.addEventListener('mousedown', onPointerDown, true);
        return () => {
          window.removeEventListener('resize', onResize);
          window.removeEventListener('scroll', onScroll, true);
          document.removeEventListener('mousedown', onPointerDown, true);
        };
      }, [menuOpen, updateMenuPos]);

      useEffect(() => {
        if (!menuOpen) return;
        const node = menuRef.current && menuRef.current.querySelectorAll('[role="menuitem"]')[activeIndex];
        if (node) node.focus();
      }, [menuOpen, activeIndex]);

      const openMenu = () => {
        const current = state && state.lastMode ? state.lastMode : 'rectangle';
        const index = items.findIndex(item => item.id === current);
        setActiveIndex(index >= 0 ? index : 0);
        setMenuOpen(true);
      };
      const closeMenu = (restoreFocus) => {
        setMenuOpen(false);
        if (restoreFocus && arrowRef.current) arrowRef.current.focus();
      };
      const onMenuKeyDown = (event) => {
        if (event.key === 'Escape') { event.preventDefault(); event.stopPropagation(); closeMenu(true); }
        else if (event.key === 'ArrowDown') { event.preventDefault(); setActiveIndex(index => (index + 1) % items.length); }
        else if (event.key === 'ArrowUp') { event.preventDefault(); setActiveIndex(index => (index - 1 + items.length) % items.length); }
        else if (event.key === 'Home') { event.preventDefault(); setActiveIndex(0); }
        else if (event.key === 'End') { event.preventDefault(); setActiveIndex(items.length - 1); }
        else if (event.key === 'Tab') { event.preventDefault(); closeMenu(true); }
      };
      const chooseItem = (item) => {
        closeMenu(false);
        if (item.id === 'settings') { runtime.openSettings(); return; }
        void runtime.startMode(item.id, sessionId);
      };

      let tooltipText;
      if (state && state.helper === 'unavailable') tooltipText = t('entry.tooltipUnavailable');
      else if (state && (state.hotkeyConflict || (state.helper === 'ready' && !state.hotkeyRegistered))) tooltipText = t('entry.tooltipConflict');
      else tooltipText = t('entry.tooltip', { hotkey: state && state.settings ? state.settings.hotkey : 'Alt+A' });
      const busy = !!(state && (state.active || state.pending));
      const warningKind = state && state.helper === 'unavailable' ? 'error' : (state && (state.hotkeyConflict || !state.hotkeyRegistered) ? 'warn' : null);

      return h('div', {
        ref: rootRef,
        className: 'dsh-ss-root',
        onMouseEnter: () => setTooltipOpen(true),
        onMouseLeave: () => setTooltipOpen(false),
        onFocus: () => setTooltipOpen(true),
        onBlur: () => setTooltipOpen(false),
      },
        h(StyleTag),
        h('div', { className: 'dsh-ss-split' },
          h('button', {
            type: 'button',
            className: 'dsh-ss-main',
            'aria-label': t('entry.label'),
            'aria-describedby': tooltipOpen ? tipId : undefined,
            'aria-busy': busy,
            onClick: () => {
              setMenuOpen(false);
              const mode = state && state.lastMode ? state.lastMode : 'rectangle';
              void runtime.startMode(mode, sessionId);
            },
          }, h(ScreenshotIcon), h('span', null, t('entry.label'))),
          h('button', {
            ref: arrowRef,
            type: 'button',
            className: 'dsh-ss-arrow',
            'aria-label': t('entry.menu'),
            'aria-haspopup': 'menu',
            'aria-expanded': menuOpen,
            'aria-controls': menuOpen ? menuId : undefined,
            onClick: () => { if (menuOpen) closeMenu(false); else openMenu(); },
            onKeyDown: (event) => {
              if (event.key === 'ArrowDown') { event.preventDefault(); if (!menuOpen) openMenu(); }
              else if (event.key === 'Escape' && menuOpen) { event.preventDefault(); closeMenu(true); }
            },
          }, h('svg', { viewBox: '0 0 12 12', width: 10, height: 10, 'aria-hidden': true, fill: 'none', stroke: 'currentColor', strokeWidth: 1.6, strokeLinecap: 'round', strokeLinejoin: 'round' }, h('path', { d: 'M2.2 4.4 6 8.2l3.8-3.8' }))),
        ),
        warningKind ? h('span', { className: `dsh-ss-warn-dot${warningKind === 'error' ? ' dsh-ss-warn-dot--error' : ''}`, 'aria-hidden': true }) : null,
        tooltipOpen ? h('span', { id: tipId, role: 'tooltip', className: 'dsh-ss-tooltip' }, tooltipText) : null,
        menuOpen && Portal ? h(Portal, null,
          h('div', {
            ref: menuRef,
            id: menuId,
            className: 'dsh-ss-menu',
            role: 'menu',
            'aria-label': t('entry.menu'),
            style: { position: 'fixed', left: menuPos.left, bottom: menuPos.bottom, width: 224, zIndex: 2147483000 },
            onKeyDown: onMenuKeyDown,
          },
            items.map((item, index) => h(React.Fragment, { key: item.id },
              item.separatorBefore ? h('div', { className: 'dsh-ss-menu-sep', role: 'separator' }) : null,
              h('button', {
                type: 'button',
                role: 'menuitem',
                tabIndex: -1,
                className: 'dsh-ss-menu-item',
                'data-active': activeIndex === index ? 'true' : 'false',
                onMouseEnter: () => setActiveIndex(index),
                onClick: () => chooseItem(item),
              },
                h('span', { style: { display: 'inline-flex', alignItems: 'center', gap: 8 } }, h(MenuIcon, { name: item.id }), h('span', null, item.label)),
                item.id !== 'settings' && state && state.lastMode === item.id ? h('span', { className: 'dsh-ss-menu-check', 'aria-hidden': true }, '✓') : null,
              ),
            )),
          ),
        ) : null,
        ui.settingsOpen ? h(SettingsDialog, { runtime, t, Portal }) : null,
      );
    }

    function NoticeLayer(props) {
      const { runtime, t } = props;
      const ui = useRuntime(runtime);
      const icons = { success: '✓', info: 'i', warning: '!', error: '!' };
      return h(React.Fragment, null,
        h(StyleTag),
        h('div', { className: 'dsh-ss-notices' },
          ui.notices.map(notice => h('div', {
            key: notice.id,
            className: `dsh-ss-notice dsh-ss-notice--${notice.level}`,
            role: notice.level === 'error' ? 'alert' : 'status',
          },
            h('span', { className: 'dsh-ss-notice-icon', 'aria-hidden': true }, icons[notice.level] || 'i'),
            h('div', { className: 'dsh-ss-notice-body' },
              h('div', { className: 'dsh-ss-notice-title' }, notice.title),
              notice.detail ? h('div', { className: 'dsh-ss-notice-detail' }, notice.detail) : null,
            ),
            h('button', {
              type: 'button',
              className: 'dsh-ss-notice-close',
              'aria-label': t('notice.dismiss'),
              title: t('notice.dismiss'),
              onClick: () => runtime.dismissNotice(notice.id),
            },
              h('svg', { viewBox: '0 0 12 12', width: 12, height: 12, 'aria-hidden': true, fill: 'none', stroke: 'currentColor', strokeWidth: 1.6, strokeLinecap: 'round' },
                h('path', { d: 'M2.5 2.5l7 7M9.5 2.5l-7 7' }),
              ),
            ),
          )),
        ),
      );
    }

    function ConfigSlot(props) {
      const { runtime, t, view } = props;
      const ui = useRuntime(runtime);
      const state = ui.rpcState;
      if (view === 'summary') {
        const helperLabel = t(`settings.helper.${state ? state.helper : 'starting'}`);
        const hotkey = state ? state.hotkey : 'Alt+A';
        return h('span', null, t('settings.summary', { hotkey, helper: helperLabel }));
      }
      if (view !== 'page') return null;
      return h('section', { className: 'dsh-ss-config', 'aria-labelledby': 'dsh-ss-config-title' },
        h(StyleTag),
        h('h3', { id: 'dsh-ss-config-title', className: 'dsh-ss-config-title' }, t('settings.title')),
        h(SettingsForm, { runtime, t }),
      );
    }

    return {
      inject: ['slots', 'connection', 'locale'],
      apply(ctx) {
        ctx.effect(() => {
          const disposers = [];
          disposers.push(ctx.locale.register(NS, 'zh', DICT_ZH));
          disposers.push(ctx.locale.register(NS, 'en', DICT_EN));
          disposers.push(ctx.locale.register(NS, 'zh-CN', DICT_ZH));
          return () => {
            for (const dispose of disposers) { if (typeof dispose === 'function') { try { dispose(); } catch {} } }
          };
        }, 'dsh-screenshot: locale dictionaries');
        const t = ctx.locale.bind(NS);
        const runtime = createRuntime(ctx, t);
        ctx.effect(() => runtime.attach(), 'dsh-screenshot: state polling and target tracking');
        ctx.effect(() => () => runtime.dispose(), 'dsh-screenshot: runtime disposal');
        ctx.slots.inject('conversation.composer.dock', () => ctx.slots.register({
          name: 'conversation.composer.dock',
          id: 'dsh-screenshot-entry',
          order: 50,
          locale: NS,
          inject: () => ({ runtime }),
        }, ScreenshotDock));
        ctx.slots.inject('shell.overlay', () => ctx.slots.register({
          name: 'shell.overlay',
          id: 'dsh-screenshot-notices',
          order: 50,
          locale: NS,
          inject: () => ({ runtime }),
        }, NoticeLayer));
        ctx.slots.inject('plugins.bundle.config', () => ctx.slots.register({
          name: 'plugins.bundle.config',
          key: '@luorenjin/dsh-screenshot',
          locale: NS,
          inject: () => ({ runtime }),
        }, ConfigSlot));
      },
    };
  },
});

import { DOCUMENT } from '@angular/common';
import { DestroyRef, Injectable, inject, signal } from '@angular/core';

interface BackExitActions {
  consumeBack(): boolean;
  canExit(): boolean;
}

interface ExitCheckpoint { id: string; layer: 'base' | 'guard' }
const STATE_KEY = 'workoutBackExit';
const EXIT_DELAY_MS = 3000;

/** One same-URL checkpoint; the second Back is handled by the browser itself. */
@Injectable({ providedIn: 'root' })
export class BackExit {
  private readonly document = inject(DOCUMENT);
  private readonly browser = this.document.defaultView;
  readonly promptVisible = signal(false);
  private disconnect: (() => void) | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.disconnect?.());
  }

  connect(actions: BackExitActions): () => void {
    this.disconnect?.();
    const browser = this.browser;
    if (!browser || !(browser.matchMedia?.('(pointer: coarse)').matches
      || browser.matchMedia?.('(display-mode: standalone)').matches
      || (browser.navigator as Navigator & { standalone?: boolean }).standalone)) return () => undefined;

    const url = browser.location.href;
    const history = browser.history;
    let checkpoint: ExitCheckpoint;
    let timer: ReturnType<typeof setTimeout> | null = null;
    let connected = true;
    const marker = (): ExitCheckpoint | undefined => history.state?.[STATE_KEY];
    const clearPrompt = () => {
      if (timer !== null) clearTimeout(timer);
      timer = null;
      this.promptVisible.set(false);
    };
    const arm = (reuseForward = false) => {
      if (!connected || browser.location.href !== url) return;
      const current = marker();
      checkpoint = current?.id && (current.layer === 'base' || current.layer === 'guard')
        ? current : { id: browser.crypto.randomUUID(), layer: 'base' };
      if (current?.layer === 'guard') return;
      if (current?.layer === 'base' && reuseForward) {
        // Reuse the forward entry after timeout. A timer-created pushState can
        // be skipped by Chrome's history manipulation intervention.
        history.forward();
        return;
      }
      history.replaceState({ ...history.state, [STATE_KEY]: { ...checkpoint, layer: 'base' } }, '', url);
      history.pushState({ ...history.state, [STATE_KEY]: { ...checkpoint, layer: 'guard' } }, '', url);
    };
    const onPopState = (event: PopStateEvent) => {
      const destination = event.state?.[STATE_KEY] as ExitCheckpoint | undefined;
      if (destination?.id === checkpoint?.id && destination?.layer === 'guard' && browser.location.href === url) {
        event.stopImmediatePropagation();
        clearPrompt();
        return;
      }
      if (destination?.id !== checkpoint?.id || destination?.layer !== 'base' || browser.location.href !== url) {
        // A second Back traverses the real history. Do not let a timeout pull it back.
        clearPrompt();
        return;
      }
      event.stopImmediatePropagation();
      clearPrompt();
      const dialogs = this.document.querySelectorAll<HTMLDialogElement>('dialog[open]');
      const dialog = dialogs.item(dialogs.length - 1);
      if (dialog) {
        arm(true);
        // Reuse each dialog's cancellation, busy and unsaved-draft protections.
        if (dialog.dispatchEvent(new Event('cancel', { cancelable: true })) && dialog.open) dialog.close();
        return;
      }
      const menu = this.document.querySelector<HTMLDetailsElement>('details[data-back-dismiss][open]');
      if (menu) {
        arm(true); menu.open = false; menu.querySelector('summary')?.focus();
        return;
      }
      if (actions.consumeBack() || !actions.canExit()) { arm(true); return; }
      this.promptVisible.set(true);
      // Stay on the base entry: another physical Back can leave even at the
      // beginning of the PWA's history. No window.close() or scripted exit.
      timer = setTimeout(() => { clearPrompt(); arm(true); }, EXIT_DELAY_MS);
    };
    const onInteraction = (event: Event) => {
      if (event instanceof KeyboardEvent && (['Escape', 'BrowserBack', 'GoBack'].includes(event.key)
        || (event.altKey && event.key === 'ArrowLeft'))) return;
      if (this.promptVisible()) { clearPrompt(); arm(); }
    };
    const onPageShow = () => { clearPrompt(); arm(true); };
    browser.addEventListener('popstate', onPopState, true);
    browser.addEventListener('pagehide', clearPrompt);
    browser.addEventListener('pageshow', onPageShow);
    this.document.addEventListener('pointerdown', onInteraction, true);
    this.document.addEventListener('input', onInteraction, true);
    this.document.addEventListener('keydown', onInteraction, true);
    arm();

    const disconnect = () => {
      if (!connected) return;
      connected = false;
      clearPrompt();
      browser.removeEventListener('popstate', onPopState, true);
      browser.removeEventListener('pagehide', clearPrompt);
      browser.removeEventListener('pageshow', onPageShow);
      this.document.removeEventListener('pointerdown', onInteraction, true);
      this.document.removeEventListener('input', onInteraction, true);
      this.document.removeEventListener('keydown', onInteraction, true);
      if (marker()?.id === checkpoint?.id) {
        const state = { ...history.state };
        delete state[STATE_KEY];
        history.replaceState(state, '', browser.location.href);
      }
      if (this.disconnect === disconnect) this.disconnect = null;
    };
    this.disconnect = disconnect;
    return disconnect;
  }
}

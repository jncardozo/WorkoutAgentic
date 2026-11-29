import { DOCUMENT } from '@angular/common';
import { TestBed } from '@angular/core/testing';
import { BackExit } from './back-exit';

describe('Doble Atrás para salir', () => {
  let service: BackExit;
  let browser: EventTarget & { location: { href: string } };
  let entries: Record<string, unknown>[];
  let index: number;
  let mobile: boolean;
  let installed: boolean;
  let canExit = vi.fn(() => true);
  let consumeBack = vi.fn(() => false);
  let routerListener = vi.fn<() => void>();
  const routerState = { navigationId: 7, 'ɵrouterPageId': 2, custom: 'conservar' };

  beforeEach(() => {
    vi.useFakeTimers();
    mobile = true; installed = false;
    entries = [{ navigationId: 6 }, { ...routerState }]; index = 1;
    const history = {
      get state() { return entries[index]; },
      replaceState: (state: Record<string, unknown>) => { entries[index] = structuredClone(state); },
      pushState: (state: Record<string, unknown>) => { entries.splice(index + 1); entries.push(structuredClone(state)); index++; },
      forward: () => {
        if (index + 1 >= entries.length) return;
        index++;
        browser.dispatchEvent(new PopStateEvent('popstate', { state: entries[index] }));
      },
    };
    browser = Object.assign(new EventTarget(), {
      history, location: { href: 'https://workout.example.test/' }, navigator: {}, crypto: window.crypto,
      matchMedia: (query: string) => ({ matches: query === '(pointer: coarse)' ? mobile : installed }),
    });
    TestBed.configureTestingModule({ providers: [{ provide: DOCUMENT, useValue: {
      defaultView: browser,
      querySelector: document.querySelector.bind(document),
      querySelectorAll: document.querySelectorAll.bind(document),
      addEventListener: document.addEventListener.bind(document),
      removeEventListener: document.removeEventListener.bind(document),
    } }] });
    service = TestBed.inject(BackExit);
    canExit = vi.fn(() => true); consumeBack = vi.fn(() => false);
    routerListener = vi.fn();
    // EventTarget's capture phase differs from Window in JSDOM: register the
    // router after connect below, mirroring the handler's priority in a browser.
  });

  afterEach(() => {
    TestBed.resetTestingModule();
    document.querySelectorAll('[data-back-test]').forEach(element => element.remove());
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  function connect() {
    const disconnect = service.connect({ canExit, consumeBack });
    browser.addEventListener('popstate', routerListener);
    return disconnect;
  }

  function back() {
    if (index === 0) return;
    index--;
    browser.dispatchEvent(new PopStateEvent('popstate', { state: entries[index] }));
  }

  it('avisa al primer intento, conserva el estado del router y deja pasar el segundo', () => {
    connect();
    expect(entries[index]).toMatchObject(routerState);
    back();
    expect(service.promptVisible()).toBe(true);
    expect(index).toBe(1);
    expect(routerListener).not.toHaveBeenCalled();
    back();
    expect(index).toBe(0);
    expect(routerListener).toHaveBeenCalledOnce();
    expect(service.promptVisible()).toBe(false);
    vi.advanceTimersByTime(4000);
    expect(index).toBe(0);
  });

  it('vence a los tres segundos y rearma sin acumular entradas', () => {
    connect();
    for (let attempt = 0; attempt < 10; attempt++) {
      back();
      vi.advanceTimersByTime(2999);
      expect(service.promptVisible()).toBe(true);
      vi.advanceTimersByTime(1);
      expect(service.promptVisible()).toBe(false);
      expect(index).toBe(2);
      expect(entries).toHaveLength(3);
    }
  });

  it.each(['pointerdown', 'input', 'keydown'])('interactuar con %s cancela la salida y rearma', type => {
    connect(); back();
    document.dispatchEvent(type === 'keydown' ? new KeyboardEvent(type, { key: 'a' }) : new Event(type));
    expect(service.promptVisible()).toBe(false);
    expect(index).toBe(2);
    back();
    expect(service.promptVisible()).toBe(true);
  });

  it('no consume otra pulsación de Atrás como interacción nueva', () => {
    connect(); back();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'BrowserBack' }));
    expect(service.promptVisible()).toBe(true);
    expect(index).toBe(1);
  });

  it('los borradores y operaciones pendientes impiden ofrecer salida', () => {
    canExit.mockReturnValue(false);
    connect(); back(); back();
    expect(service.promptVisible()).toBe(false);
    expect(index).toBe(2);
    expect(canExit).toHaveBeenCalledTimes(2);
    expect(routerListener).not.toHaveBeenCalled();
  });

  it('volver de una vista interna consume Atrás antes de armar la salida', () => {
    consumeBack.mockReturnValue(true);
    connect(); back();
    expect(service.promptVisible()).toBe(false);
    expect(index).toBe(2);
    expect(canExit).not.toHaveBeenCalled();
  });

  it('respeta la cancelación de un diálogo con borrador o una operación en curso', () => {
    const dialog = document.createElement('dialog'); dialog.dataset['backTest'] = ''; dialog.open = true;
    const cancel = vi.fn((event: Event) => event.preventDefault()); dialog.addEventListener('cancel', cancel);
    document.body.append(dialog);
    connect(); back();
    expect(cancel).toHaveBeenCalledOnce();
    expect(dialog.open).toBe(true);
    expect(service.promptVisible()).toBe(false);
    expect(index).toBe(2);
    expect(consumeBack).not.toHaveBeenCalled();
  });

  it('cierra Mi cuenta antes de ofrecer salir', () => {
    const menu = document.createElement('details'); menu.dataset['backTest'] = ''; menu.dataset['backDismiss'] = '';
    menu.open = true; menu.innerHTML = '<summary>Mi cuenta</summary>'; document.body.append(menu);
    connect(); back();
    expect(menu.open).toBe(false);
    expect(service.promptVisible()).toBe(false);
    expect(index).toBe(2);
  });

  it('suspende el temporizador al salir y restaura el punto de retorno al volver', () => {
    connect(); back(); browser.dispatchEvent(new Event('pagehide'));
    vi.advanceTimersByTime(5000);
    expect(index).toBe(1);
    browser.dispatchEvent(new Event('pageshow'));
    expect(index).toBe(2);
    expect(entries).toHaveLength(3);
  });

  it('recargar sobre el punto de retorno conserva una sola entrada adicional', () => {
    connect();
    // Simulate a fresh document adopting the existing guard, without invoking
    // destruction cleanup from the old document (as with a reload).
    const fresh = TestBed.runInInjectionContext(() => new BackExit());
    fresh.connect({ canExit, consumeBack });
    expect(entries).toHaveLength(3);
  });

  it('desactivar elimina eventos y temporizadores y no interfiere con logout', () => {
    const disconnect = connect(); back(); disconnect();
    vi.advanceTimersByTime(4000);
    expect(index).toBe(1);
    back();
    expect(routerListener).toHaveBeenCalledOnce();
    expect(service.promptVisible()).toBe(false);
  });

  it('no altera el historial en un navegador de escritorio', () => {
    mobile = false; connect();
    expect(entries).toHaveLength(2);
  });

  it('también funciona en modo instalado sin detección táctil', () => {
    mobile = false; installed = true; connect(); back();
    expect(service.promptVisible()).toBe(true);
  });
});

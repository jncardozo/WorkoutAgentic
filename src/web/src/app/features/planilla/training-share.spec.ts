import { ComponentFixture, TestBed } from '@angular/core/testing';
import { PlanillaConfirmadaVista } from '../../core/planilla-api';
import { SHARE_PNG_RENDERER, TrainingShare } from './training-share';

const renderSharePng = vi.fn<(svg: string) => Promise<Blob>>();

const plan: PlanillaConfirmadaVista = {
  id: 23, alumnoId: 1, sesionId: 9, confirmadaUtc: '2026-12-02T18:00:00Z',
  name: 'Piernas', filas: [{ orden: 1, ejercicioCanonical: 'Sentadilla', nroSerie: 1, reps: 8, pesoKg: 50, unidad: 'Kg', tiempoSeg: null, incompleta: false }],
};

describe('Compartir entrenamiento', () => {
  let fixture: ComponentFixture<TrainingShare>;
  let component: TrainingShare;
  let dialog: HTMLDialogElement;

  beforeEach(async () => {
    renderSharePng.mockReset().mockResolvedValue(new Blob(['png'], { type: 'image/png' }));
    TestBed.configureTestingModule({ providers: [{ provide: SHARE_PNG_RENDERER, useValue: renderSharePng }] });
    fixture = TestBed.createComponent(TrainingShare);
    component = fixture.componentInstance;
    fixture.componentRef.setInput('plan', plan);
    await fixture.whenStable();
    dialog = fixture.nativeElement.querySelector('dialog');
    dialog.showModal = vi.fn(() => dialog.setAttribute('open', ''));
    dialog.close = vi.fn(() => { dialog.removeAttribute('open'); dialog.dispatchEvent(new Event('close')); });
  });

  afterEach(() => {
    fixture.destroy();
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it('genera solo al abrir, acepta zonas explícitas y omite la duración por defecto', async () => {
    expect(renderSharePng).not.toHaveBeenCalled();
    fixture.nativeElement.querySelector('.share-launch').click();
    await fixture.whenStable();
    expect(dialog.open).toBe(true);
    expect(component.file()?.name).toBe('workout-agentic-23.png');
    expect(component.file()?.type).toBe('image/png');
    expect(component.svg()).not.toContain('DURACIÓN');
    const button = [...dialog.querySelectorAll<HTMLButtonElement>('.zone-options button')].find(button => button.textContent?.trim() === 'Piernas')!;
    button.click();
    await fixture.whenStable();
    expect(button.getAttribute('aria-pressed')).toBe('true');
    expect(component.svg()).toContain('PIERNAS');
    expect(component.plan()).toEqual(plan);
    const cancel = new Event('cancel', { cancelable: true });
    dialog.dispatchEvent(cancel);
    await fixture.whenStable();
    expect(cancel.defaultPrevented).toBe(true);
    expect(dialog.open).toBe(false);
    expect(document.activeElement).toBe(fixture.nativeElement.querySelector('.share-launch'));
  });

  it('bloquea una duración inválida y omite el tiempo al borrar el campo', async () => {
    component.open();
    await fixture.whenStable();
    const input = dialog.querySelector<HTMLInputElement>('input')!;
    input.value = '-1';
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    expect(input.getAttribute('aria-invalid')).toBe('true');
    expect(component.file()).toBeNull();
    expect(dialog.querySelector<HTMLButtonElement>('.primary')!.disabled).toBe(true);
    input.value = '75'; input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    expect(component.svg()).toContain('1 h 15 min');
    input.value = ''; input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    expect(component.durationError()).toBeNull();
    expect(component.svg()).not.toContain('DURACIÓN');
    expect(component.file()).not.toBeNull();
  });

  it('ignora generaciones anteriores y limpia la personalización al cambiar de planilla', async () => {
    let finish!: (blob: Blob) => void;
    vi.mocked(renderSharePng).mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    component.open();
    await fixture.whenStable();
    component.toggleZone('legs'); component.duration.set('60');
    await fixture.whenStable();
    const current = component.file();
    finish(new Blob(['anterior']));
    await fixture.whenStable();
    expect(component.file()).toBe(current);
    fixture.componentRef.setInput('plan', { ...plan, id: 24 });
    await fixture.whenStable();
    expect(component.selectedZones()).toEqual([]);
    expect(component.duration()).toBe('');
    expect(component.isOpen()).toBe(false);
    expect(component.file()).toBeNull();
    component.open();
    await fixture.whenStable();
    expect(component.file()?.name).toBe('workout-agentic-24.png');
  });

  it('comparte el archivo ya preparado, evita duplicados y trata cancelar como cancelación', async () => {
    let cancel!: (error: Error) => void;
    const share = vi.fn(() => new Promise<void>((_resolve, reject) => { cancel = reject; }));
    vi.stubGlobal('navigator', { share, canShare: () => true });
    component.open();
    await fixture.whenStable();
    const pending = component.share();
    await component.share();
    expect(share).toHaveBeenCalledExactlyOnceWith({ files: [component.file()] });
    component.close();
    expect(dialog.open).toBe(true);
    cancel(new DOMException('Cancelado', 'AbortError'));
    await pending;
    expect(component.error()).toBeNull();
    expect(component.message()).toBeNull();
    expect(component.sharing()).toBe(false);
  });

  it('informa un error de generación y ofrece descarga cuando compartir no está disponible', async () => {
    vi.stubGlobal('navigator', {});
    vi.mocked(renderSharePng).mockRejectedValueOnce(new Error('falló'));
    component.open();
    await fixture.whenStable();
    expect(component.error()).toContain('No pudimos generar');
    expect(component.file()).toBeNull();
    component.close(); component.open();
    await fixture.whenStable();
    expect(component.error()).toBeNull();
    expect(component.file()).not.toBeNull();
    expect(dialog.querySelector('.native-share')).toBeNull();
    expect(dialog.querySelector('.primary')?.textContent).toContain('Descargar PNG sin fondo');
  });
});

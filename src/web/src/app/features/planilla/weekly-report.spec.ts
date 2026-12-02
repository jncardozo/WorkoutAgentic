import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { of, Subject, throwError } from 'rxjs';
import { PlanillaApi, WeeklyReportView } from '../../core/planilla-api';
import { WeeklyReport } from './weekly-report';

const report: WeeklyReportView = {
  weekStart: '2026-11-23', weekEnd: '2026-11-29', trainings: [
    { id: 7, name: 'Piernas', confirmedUtc: '2026-11-26T15:00:00Z', exercises: [{ name: 'Sentadilla', muscleGroup: null,
      rows: [{ orden: 1, ejercicioCanonical: 'Sentadilla', nroSerie: 1, reps: 10, pesoKg: 40, unidad: 'Kg', tiempoSeg: null, incompleta: false, comments: 'efectiva' }] }] },
    { id: 8, name: 'Otra sesión', confirmedUtc: '2026-11-27T15:00:00Z', exercises: [{ name: 'Sentadilla', muscleGroup: null,
      rows: [{ orden: 1, ejercicioCanonical: 'Sentadilla', nroSerie: 1, reps: 8, pesoKg: 45, unidad: 'Kg', tiempoSeg: null, incompleta: false }] }] },
  ],
};

describe('WeeklyReport', () => {
  const showModal = Object.getOwnPropertyDescriptor(HTMLDialogElement.prototype, 'showModal');
  const close = Object.getOwnPropertyDescriptor(HTMLDialogElement.prototype, 'close');
  beforeEach(() => {
    Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', ''); } });
    Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.removeAttribute('open'); } });
  });
  afterEach(() => {
    TestBed.resetTestingModule();
    if (showModal) Object.defineProperty(HTMLDialogElement.prototype, 'showModal', showModal); else Reflect.deleteProperty(HTMLDialogElement.prototype, 'showModal');
    if (close) Object.defineProperty(HTMLDialogElement.prototype, 'close', close); else Reflect.deleteProperty(HTMLDialogElement.prototype, 'close');
  });

  async function mount(configured = true) {
    const api = { weeklyReport: vi.fn(() => of(report)), saveExerciseGroup: vi.fn(() => of({ exercise: 'Sentadilla', muscleGroup: 'Piernas' as string | null })),
      emailConfigurationStatus: vi.fn(() => of({ configured })), emailWeeklyReport: vi.fn(() => of({ mensaje: 'Reporte enviado.' })) };
    TestBed.configureTestingModule({ providers: [{ provide: PlanillaApi, useValue: api }] });
    const fixture = TestBed.createComponent(WeeklyReport);
    fixture.componentRef.setInput('studentId', 1); fixture.componentRef.setInput('weekStart', '2026-11-23');
    await fixture.whenStable();
    return { fixture, component: fixture.componentInstance, api, host: fixture.nativeElement as HTMLElement };
  }

  it('consulta la semana completa y muestra totales reales, notas y grupos sin inventar', async () => {
    const { api, host, component } = await mount();
    expect(api.weeklyReport).toHaveBeenCalledExactlyOnceWith(1, '2026-11-23');
    expect(component.exerciseCount()).toBe(1); expect(component.series()).toBe(2);
    expect(host.querySelector('dialog')?.open).toBe(true);
    expect([...host.querySelectorAll('details')].map(detail => detail.open)).toEqual([true, false]);
    expect(host.textContent).toContain('Sin especificar'); expect(host.textContent).toContain('efectiva');
    expect(host.textContent).toContain('semana completa');
  });

  it('guarda una etiqueta explícita para las apariciones del ejercicio y protege el borrador', async () => {
    const { api, host, component, fixture } = await mount();
    const pending = new Subject<{ exercise: string; muscleGroup: string | null }>();
    api.saveExerciseGroup.mockReturnValue(pending);
    component.editGroup('Sentadilla', null); component.updateGroup('Piernas');
    await fixture.whenStable();
    expect(document.activeElement).toBe(host.querySelector('#weekly-muscle-group'));
    const closed = vi.fn(); component.closed.subscribe(closed); component.close();
    expect(closed).not.toHaveBeenCalled();
    component.saveGroup(new Event('submit')); component.saveGroup(new Event('submit'));
    expect(api.saveExerciseGroup).toHaveBeenCalledExactlyOnceWith(1, 'Sentadilla', 'Piernas');
    pending.next({ exercise: 'Sentadilla', muscleGroup: 'Piernas' });
    await fixture.whenStable();
    expect(component.report()?.trainings.every(training => training.exercises[0].muscleGroup === 'Piernas')).toBe(true);
    expect(report.trainings[0].exercises[0].muscleGroup).toBeNull();
  });

  it('asocia cada serie con reps, carga, RM y sus dos notas en columnas independientes', async () => {
    const { component, fixture, host } = await mount();
    component.report.set({ ...report, trainings: [{ ...report.trainings[0], exercises: [{
      name: 'Press de banca', muscleGroup: 'Pecho', rows: [
        { orden: 1, ejercicioCanonical: 'Press de banca', nroSerie: 3, reps: 1, pesoKg: 60, unidad: 'Kg', tiempoSeg: null,
          incompleta: false, isOneRepMax: true, comments: 'efectiva', observations: 'Tirón en el hombro derecho' },
        { orden: 2, ejercicioCanonical: 'Press de banca', nroSerie: 4, reps: null, pesoKg: null, unidad: null, tiempoSeg: null, incompleta: true },
      ],
    }] }] });
    await fixture.whenStable();
    const table = host.querySelector('table')!;
    expect([...table.querySelectorAll('thead th')].map(cell => cell.textContent)).toEqual(['Serie', 'Reps', 'Carga', 'RM', 'Comentarios', 'Observaciones']);
    const rows = table.querySelectorAll('tbody tr');
    expect(rows[0].querySelector('th[scope="row"]')?.textContent).toBe('3');
    expect([...rows[0].querySelectorAll('td')].map(cell => cell.textContent?.trim())).toEqual(['1', '60 kg', 'RM', 'efectiva', 'Tirón en el hombro derecho']);
    expect(rows[1].textContent).toContain('Incompleta');
    expect(rows[1].textContent).toContain('Sin dato');
    expect(rows[1].textContent).not.toContain('Tirón');
    expect(table.querySelector('caption')?.textContent).toContain('Press de banca');
    expect(host.querySelector('.series-table-region')?.getAttribute('aria-labelledby')).toBe(host.querySelector('h3')?.id);
  });

  it('conserva la etiqueta escrita cuando el guardado falla y permite cancelarla', async () => {
    const { api, component, fixture } = await mount();
    api.saveExerciseGroup.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 503, error: { title: 'No pudimos guardar' } })));
    component.editGroup('Sentadilla', null); component.updateGroup('Piernas'); component.saveGroup(new Event('submit'));
    await fixture.whenStable();
    expect(component.editor()?.draft).toBe('Piernas'); expect(component.error()).toBe('No pudimos guardar');
    component.cancelGroup(); expect(component.editor()).toBeNull();
  });

  it('sin correo configurado informa disponibilidad antes de pedir un destinatario', async () => {
    const { host, component, fixture, api } = await mount(false);
    component.openEmail(); await fixture.whenStable();
    expect(host.querySelector('#weekly-recipient')).toBeNull();
    expect(host.textContent).toContain('El envío por email no está disponible');
    component.send(new Event('submit')); expect(api.emailWeeklyReport).not.toHaveBeenCalled();
  });

  it('envía la semana indicada una sola vez y conserva destinatario ante error', async () => {
    const { api, component, fixture } = await mount();
    const pending = new Subject<{ mensaje: string }>(); api.emailWeeklyReport.mockReturnValue(pending);
    component.openEmail(); await fixture.whenStable();
    component.recipient.set('qa@example.test'); component.send(new Event('submit')); component.send(new Event('submit'));
    expect(api.emailWeeklyReport).toHaveBeenCalledExactlyOnceWith(1, '2026-11-23', 'qa@example.test');
    pending.error(new HttpErrorResponse({ status: 502, error: { title: 'No pudimos enviar el email' } }));
    await fixture.whenStable();
    expect(component.recipient()).toBe('qa@example.test'); expect(component.sending()).toBe(false);
  });
});

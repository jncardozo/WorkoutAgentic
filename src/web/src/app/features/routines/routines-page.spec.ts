import { TestBed, ComponentFixture } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter, Router } from '@angular/router';
import { AuthApi } from '../../core/auth-api';
import { RoutineView } from '../../core/routines-api';
import { FABRICA_RECONOCEDOR } from '../planilla/dictado-voz';
import { currentTrainingWeek, mondayOf, RoutinesPage } from './routines-page';

function routine(confirmed = true): RoutineView {
  return { id: 1, name: 'Rutina de prueba', fileName: 'rutina.xlsx', confirmed, exerciseIds: confirmed ? ['press', 'press-again'] : [],
    layout: { warnings: ['Revisá la vista previa'], sheets: [{ id: 'sheet', name: 'Día 1', columnWidths: [120, 240], rowHeights: [28, 28, 28], cells: [
      { id: 'day', row: 0, column: 0, rowSpan: 3, columnSpan: 1, text: 'Día 1', style: { background: '#000000', color: '#FFFFFF', bold: true, italic: false, align: 'left', fontSize: 14 } },
      { id: 'press', row: 0, column: 1, rowSpan: 1, columnSpan: 1, text: 'Press inclinado', style: { background: '#FFFFFF', color: '#222222', bold: false, italic: false, align: 'left', fontSize: 14 } },
      { id: 'press-again', row: 1, column: 1, rowSpan: 1, columnSpan: 1, text: 'Press inclinado', style: { background: '#FFFFFF', color: '#222222', bold: false, italic: false, align: 'left', fontSize: 14 } },
    ] }] } };
}

describe('Rutinas importadas', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<RoutinesPage>;
  let page: RoutinesPage;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({ imports: [RoutinesPage], providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
      { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ routineId: '1' }) } } },
      { provide: FABRICA_RECONOCEDOR, useValue: () => null },
    ] });
    TestBed.inject(AuthApi).account.set({ studentId: 7, name: 'Alumno', email: 'test@example.test', agreementAccepted: true });
    http = TestBed.inject(HttpTestingController);
    Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.open = true; } });
    Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, value: function (this: HTMLDialogElement) { this.open = false; } });
    fixture = TestBed.createComponent(RoutinesPage); page = fixture.componentInstance;
    fixture.detectChanges();
  });
  afterEach(() => { http.verify(); vi.useRealTimers(); sessionStorage.clear(); });

  async function load(confirmed = true) {
    http.expectOne('/api/rutinas/7/1').flush(routine(confirmed));
    await Promise.resolve();
    if (confirmed) {
      http.expectOne(`/api/rutinas/7/1/semanas/${page.week()}`).flush([]);
      http.expectOne('/api/rutinas/7/1/semanas').flush([]);
    }
    await fixture.whenStable(); fixture.detectChanges();
  }

  it('conserva combinaciones de celdas y distingue ejercicios con el mismo nombre', async () => {
    await load();
    expect(fixture.nativeElement.querySelector('.source-cell').style.gridRow).toBe('2 / span 3');
    expect(fixture.nativeElement.querySelectorAll('.note-cell button').length).toBe(2);
    page.openById('press-again');
    expect(page.editing()?.id).toBe('press-again');
    expect(page.draft()).toBe('');
  });

  it('exige marcar ejercicios antes de confirmar y conserva la selección al fallar', async () => {
    await load(false);
    expect(page.selectedIds()).toEqual([]);
    page.toggleExercise('press');
    const confirm = page.confirmImport();
    const request = http.expectOne('/api/rutinas/7/1/confirmar');
    expect(request.request.body.exerciseIds).toEqual(['press']);
    request.flush({ title: 'Error de red' }, { status: 503, statusText: 'Unavailable' });
    await confirm;
    expect(page.selectedIds()).toEqual(['press']);
    expect(page.routine()?.confirmed).toBe(false);
  });

  it('permite navegar a la rutina después de confirmar sin bloquearse por el guardado', async () => {
    await load(false); page.toggleExercise('press');
    const navigation = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockImplementation(async () => {
      expect(await page.canLeave()).toBe(true); return true;
    });
    const confirm = page.confirmImport();
    http.expectOne('/api/rutinas/7/1/confirmar').flush(routine(true));
    await confirm;
    expect(navigation).toHaveBeenCalledWith('/rutinas/1', { replaceUrl: true });
  });

  it('conserva el borrador tras un fallo y bloquea salir hasta guardarlo', async () => {
    await load(); page.openById('press'); page.updateDraft('24 kg, RIR 2; sin back off');
    const leaving = page.canLeave();
    const request = http.expectOne(`/api/rutinas/7/1/semanas/${page.week()}/press`);
    expect(request.request.body.text).toBe('24 kg, RIR 2; sin back off');
    request.flush({ title: 'Sin conexión' }, { status: 503, statusText: 'Unavailable' });
    expect(await leaving).toBe(false);
    expect(page.draft()).toContain('RIR 2');
    expect(page.editing()?.id).toBe('press');
    expect(sessionStorage.length).toBe(1);
  });

  it('guarda texto libre sin interpretar cifras y reutiliza la revisión del servidor', async () => {
    await load(); page.openById('press'); page.updateDraft('No hice el 80%; 24 kg, RIR 2');
    const save = page.saveNote();
    const request = http.expectOne(`/api/rutinas/7/1/semanas/${page.week()}/press`);
    expect(request.request.body).toEqual({ text: 'No hice el 80%; 24 kg, RIR 2', revision: null });
    request.flush({ exerciseId: 'press', weekStart: page.week(), text: request.request.body.text, revision: 'r1', updatedUtc: '2026-12-06T12:00:00Z' });
    expect(await save).toBe(true);
    page.updateDraft('');
    const clear = page.saveNote();
    const clearRequest = http.expectOne(`/api/rutinas/7/1/semanas/${page.week()}/press`);
    expect(clearRequest.request.body).toEqual({ text: '', revision: 'r1' });
    clearRequest.flush({ exerciseId: 'press', weekStart: page.week(), text: '', revision: 'r2', updatedUtc: '2026-12-06T12:01:00Z' });
    expect(await clear).toBe(true);
    expect(page.dirty()).toBe(false);
  });

  it('no guarda el dictado antes de la revisión explícita del alumno', async () => {
    await load(); page.openById('press');
    vi.useFakeTimers();
    vi.spyOn(page.voice, 'escuchar').mockImplementation(callback => callback('24 kilos, tres series, RIR dos'));
    page.toggleVoice();
    await vi.advanceTimersByTimeAsync(3000);
    expect(page.reviewingVoice()).toBe(true);
    expect(page.draft()).toBe('24 kilos, tres series, RIR dos');
    http.expectNone(request => request.method === 'PUT');
  });

  it('consulta semanas independientes y no habilita edición si falla su carga', async () => {
    await load();
    const change = page.changeWeek('2026-12-09');
    await Promise.resolve();
    http.expectOne('/api/rutinas/7/1/semanas/2026-12-07').flush({ title: 'No disponible' }, { status: 503, statusText: 'Unavailable' });
    http.expectOne('/api/rutinas/7/1/semanas').flush([]);
    await change;
    expect(page.week()).toBe('2026-12-07');
    expect(page.notesReady()).toBe(false);
    page.openById('press'); expect(page.editing()).toBeNull();
  });

  it('ante conflicto muestra ambas versiones y no sobrescribe automáticamente', async () => {
    await load(); page.openById('press'); page.updateDraft('Mi borrador');
    const save = page.saveNote();
    http.expectOne(`/api/rutinas/7/1/semanas/${page.week()}/press`).flush({ title: 'Cambió en otro dispositivo' }, { status: 409, statusText: 'Conflict' });
    await Promise.resolve();
    http.expectOne(`/api/rutinas/7/1/semanas/${page.week()}`).flush([
      { exerciseId: 'press', weekStart: page.week(), text: 'Versión remota', revision: 'remote', updatedUtc: '2026-12-06T12:00:00Z' },
    ]);
    expect(await save).toBe(false);
    expect(page.draft()).toBe('Mi borrador');
    expect(page.conflict()?.text).toBe('Versión remota');
    const again = await page.saveNote(); expect(again).toBe(false);
    http.expectNone(request => request.method === 'PUT');
    page.useStoredVersion(); expect(page.draft()).toBe('Versión remota');
  });

  it('autosave no elimina un texto nuevo escrito durante el envío anterior', async () => {
    await load(); page.openById('press'); page.updateDraft('Primer texto');
    const save = page.saveNote();
    const request = http.expectOne(`/api/rutinas/7/1/semanas/${page.week()}/press`);
    page.updateDraft('Texto nuevo');
    request.flush({ exerciseId: 'press', weekStart: page.week(), text: 'Primer texto', revision: 'r1', updatedUtc: '2026-12-06T12:00:00Z' });
    expect(await save).toBe(false);
    expect(page.draft()).toBe('Texto nuevo');
    expect(page.baseline()).toBe('Primer texto');
    expect(page.dirty()).toBe(true);
    fixture.destroy();
  });
});

describe('Semanas de rutinas', () => {
  it('resuelve lunes a domingo incluso al cambiar de año', () => {
    expect(mondayOf('2027-01-03')).toBe('2026-12-28');
    expect(mondayOf('2026-12-06')).toBe('2026-11-30');
    expect(mondayOf('2026-12-07')).toBe('2026-12-07');
    expect(mondayOf('2026-02-30')).toBe('');
  });
  it('usa la fecha argentina cuando UTC ya cambió de día', () => {
    vi.useFakeTimers(); vi.setSystemTime(new Date('2026-12-07T01:30:00Z'));
    expect(currentTrainingWeek()).toBe('2026-11-30'); vi.useRealTimers();
  });
});

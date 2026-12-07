import { TestBed, ComponentFixture } from '@angular/core/testing';
import { HttpEventType, provideHttpClient } from '@angular/common/http';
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
    expect(fixture.nativeElement.querySelectorAll('.source-cell .dictate-observation').length).toBe(2);
    expect(fixture.nativeElement.querySelectorAll('.record-input').length).toBe(2);
    const source = fixture.nativeElement.querySelectorAll('.exercise-cell')[1] as HTMLElement;
    const record = fixture.nativeElement.querySelector('#record-press-again').closest('.note-cell') as HTMLElement;
    expect(source.style.gridRow).toBe(record.style.gridRow);
    expect(record.style.gridColumn).toBe('3');
    expect(fixture.nativeElement.querySelector('.selection-mark')).toBeNull();
    page.openById('press-again');
    expect(page.editing()?.id).toBe('press-again');
    expect(page.draft()).toBe('');
  });

  it('permite aclarar la columna cuando no hay encabezado y la conserva al fallar', async () => {
    await load(false);
    expect(page.selectedIds()).toEqual([]);
    page.chooseExerciseColumn('sheet', '1');
    const confirm = page.confirmImport();
    const request = http.expectOne('/api/rutinas/7/1/confirmar');
    expect(request.request.body.exerciseIds).toEqual(['press', 'press-again']);
    request.flush({ title: 'Error de red' }, { status: 503, statusText: 'Unavailable' });
    await confirm;
    expect(page.selectedIds()).toEqual(['press', 'press-again']);
    expect(page.routine()?.confirmed).toBe(false);
  });

  it('permite navegar a la rutina después de confirmar sin bloquearse por el guardado', async () => {
    await load(false); page.chooseExerciseColumn('sheet', '1');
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
    const change = page.changeWeek('2027-01-06');
    await Promise.resolve();
    http.expectOne('/api/rutinas/7/1/semanas/2027-01-04').flush({ title: 'No disponible' }, { status: 503, statusText: 'Unavailable' });
    http.expectOne('/api/rutinas/7/1/semanas').flush([]);
    await change;
    expect(page.week()).toBe('2027-01-04');
    expect(page.notesReady()).toBe(false);
    page.openById('press'); expect(page.editing()).toBeNull();
  });

  it('exige guardar explícitamente el dictado antes de cambiar semana o salir', async () => {
    await load(); page.openById('press');
    vi.spyOn(page.voice, 'escuchar').mockImplementation(callback => callback('Me dolió el hombro derecho'));
    page.toggleVoice();
    expect(await page.canLeave()).toBe(false);
    const week = page.week();
    await page.changeWeek('2027-01-06');
    expect(page.week()).toBe(week);
    http.expectNone(request => request.method === 'PUT');
  });

  it('habilita filas omitidas de rutinas existentes sin reemplazar las notas guardadas', async () => {
    const data = routine(); data.exerciseIds = ['press'];
    const sheet = data.layout.sheets[0];
    sheet.cells[1].row = 1; sheet.cells[2].row = 2;
    sheet.cells.push({ ...sheet.cells[1], id: 'heading', row: 0, text: 'Ejercicio' });
    http.expectOne('/api/rutinas/7/1').flush(data); await Promise.resolve();
    const enabling = http.expectOne('/api/rutinas/7/1/ejercicios');
    expect(enabling.request.body).toEqual({ exerciseIds: ['press', 'press-again'] });
    enabling.flush({ ...data, exerciseIds: ['press', 'press-again'] }); await Promise.resolve();
    http.expectOne(`/api/rutinas/7/1/semanas/${page.week()}`).flush([
      { exerciseId: 'press', weekStart: page.week(), text: 'Mi nota anterior', revision: 'r1', updatedUtc: '2026-12-06T12:00:00Z' },
    ]);
    http.expectOne('/api/rutinas/7/1/semanas').flush([]);
    await fixture.whenStable(); fixture.detectChanges();
    expect(page.selectedIds()).toEqual(['press', 'press-again']);
    expect((fixture.nativeElement.querySelector('#record-press') as HTMLTextAreaElement).value).toBe('Mi nota anterior');
    expect((fixture.nativeElement.querySelector('#record-press-again') as HTMLTextAreaElement).value).toBe('');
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

  it('muestra el porcentaje real de subida y mantiene la lectura activa hasta recibir la grilla', async () => {
    await load(false);
    page.routine.set(null);
    page.selectedFile = new File(['fixture'], 'rutina.pdf', { type: 'application/pdf' });
    const importing = page.importRoutine('file');
    const request = http.expectOne('/api/rutinas/7/archivo');
    expect(request.request.reportProgress).toBe(true);
    request.event({ type: HttpEventType.UploadProgress, loaded: 25, total: 100 });
    fixture.detectChanges();
    expect(page.uploadPercent()).toBe(25);
    expect(fixture.nativeElement.querySelector('[role=progressbar]').getAttribute('aria-valuenow')).toBe('25');
    request.event({ type: HttpEventType.UploadProgress, loaded: 100, total: 100 });
    fixture.detectChanges();
    expect(page.importStage()).toBe('reading');
    expect(page.busy()).toBe(true);
    expect(fixture.nativeElement.querySelector('[role=progressbar]').getAttribute('aria-valuenow')).toBeNull();
    request.flush(routine(false)); await importing; fixture.detectChanges();
    expect(page.importStage()).toBe('ready');
    expect(fixture.nativeElement.querySelector('[role=progressbar]').getAttribute('aria-valuenow')).toBe('100');
  });

  it('conserva el archivo y muestra el fallo sin anunciar 100% cuando falla la importación', async () => {
    await load(false); page.routine.set(null);
    const file = new File(['fixture'], 'rutina.pdf'); page.selectedFile = file;
    const importing = page.importRoutine('file');
    http.expectOne('/api/rutinas/7/archivo').flush({ title: 'No pudimos leer el PDF' }, { status: 503, statusText: 'Unavailable' });
    await importing; fixture.detectChanges();
    expect(page.importStage()).toBe('failed'); expect(page.selectedFile).toBe(file);
    expect(page.busy()).toBe(false); expect(page.routine()).toBeNull();
    expect(fixture.nativeElement.querySelector('[role=progressbar]').getAttribute('aria-valuenow')).toBeNull();
  });

  it('no permite redirigir un dictado pendiente a otro ejercicio con el mismo nombre', async () => {
    await load();
    const first = page.routine()!.layout.sheets[0].cells.find(c => c.id === 'press')!;
    const second = page.routine()!.layout.sheets[0].cells.find(c => c.id === 'press-again')!;
    Object.defineProperty(page.voice, 'soportado', { value: true });
    vi.spyOn(page.voice, 'escuchar').mockImplementation(callback => callback('Me dolió el hombro derecho en esta sesión'));
    page.dictateExercise(first);
    fixture.detectChanges();
    expect(page.editing()?.id).toBe('press');
    expect((fixture.nativeElement.querySelector('#record-press') as HTMLTextAreaElement).value).toContain('hombro derecho');
    page.dictateExercise(second);
    expect(page.editing()?.id).toBe('press');
    expect(page.draft()).toContain('hombro derecho');
    http.expectNone(request => request.method === 'PUT');
  });

  it('prepara las celdas automáticamente al importar una tabla con encabezado de ejercicio', async () => {
    await load(false); page.routine.set(null); page.driveUrl = 'https://docs.google.com/spreadsheets/d/12345678901/edit';
    const importing = page.importRoutine('drive');
    const data = routine(false);
    const sheet = data.layout.sheets[0];
    sheet.rowHeights.push(28);
    sheet.cells[1].row = 1; sheet.cells[2].row = 2;
    sheet.cells.push({ ...sheet.cells[1], id: 'exercise-heading', row: 0, text: 'Ejercicio' });
    http.expectOne('/api/rutinas/7/drive').flush(data); await importing; fixture.detectChanges();
    expect(page.selectedIds()).toEqual(['press', 'press-again']);
    expect(fixture.nativeElement.querySelectorAll('.dictate-observation').length).toBe(2);
    expect(fixture.nativeElement.querySelectorAll('.record-input').length).toBe(2);
    expect(fixture.nativeElement.querySelectorAll('.select-cell').length).toBe(0);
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

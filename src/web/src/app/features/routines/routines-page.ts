import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal, viewChild } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse, HttpEventType, HttpResponse } from '@angular/common/http';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { filter, firstValueFrom, map, tap } from 'rxjs';
import { AuthApi } from '../../core/auth-api';
import { RoutineCell, RoutineNote, RoutinesApi, RoutineSummary, RoutineView } from '../../core/routines-api';
import { DictadoVoz } from '../planilla/dictado-voz';
import { RoutineGrid } from './routine-grid';
import { columnOptions, detectExerciseIds, exerciseIdsInColumn } from './routine-exercises';

export function mondayOf(value: string): string {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return '';
  const date = new Date(value + 'T12:00:00Z');
  if (!Number.isFinite(date.getTime()) || date.toISOString().slice(0, 10) !== value) return '';
  date.setUTCDate(date.getUTCDate() - (date.getUTCDay() + 6) % 7);
  return date.toISOString().slice(0, 10);
}

export function currentTrainingWeek(): string {
  const parts = new Intl.DateTimeFormat('en-US', { timeZone: 'America/Argentina/Buenos_Aires', year: 'numeric', month: '2-digit', day: '2-digit' }).formatToParts(new Date());
  const part = (key: string) => parts.find(p => p.type === key)!.value;
  return mondayOf(`${part('year')}-${part('month')}-${part('day')}`);
}

@Component({
  selector: 'app-routines-page', imports: [FormsModule, RouterLink, DatePipe, RoutineGrid], providers: [DictadoVoz],
  templateUrl: './routines-page.html', styleUrl: './routines-page.scss', changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(window:beforeunload)': 'beforeUnload($event)' },
})
export class RoutinesPage {
  readonly auth = inject(AuthApi);
  readonly api = inject(RoutinesApi);
  readonly voice = inject(DictadoVoz);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly grid = viewChild(RoutineGrid);
  readonly routines = signal<RoutineSummary[]>([]);
  readonly routine = signal<RoutineView | null>(null);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly noteError = signal('');
  readonly activeSheet = signal('');
  readonly selectedIds = signal<string[]>([]);
  readonly week = signal(currentTrainingWeek());
  readonly savedWeeks = signal<string[]>([]);
  readonly notes = signal<RoutineNote[]>([]);
  readonly notesLoading = signal(false);
  readonly notesReady = signal(false);
  readonly editing = signal<RoutineCell | null>(null);
  readonly draft = signal('');
  readonly baseline = signal('');
  readonly revision = signal<string | null>(null);
  readonly saving = signal(false);
  readonly reviewingVoice = signal(false);
  readonly saved = signal(false);
  readonly importStage = signal<'uploading' | 'reading' | 'preparing' | 'ready' | 'failed' | null>(null);
  readonly uploadPercent = signal<number | null>(null);
  readonly importSeconds = signal(0);
  readonly importName = signal('');
  readonly importLabel = computed(() => ({ uploading: 'Subiendo archivo', reading: 'Leyendo la rutina', preparing: 'Preparando las celdas', ready: 'Rutina lista para revisar', failed: 'La importación no se completó' })[this.importStage() ?? 'uploading']);
  readonly noteState = computed(() => this.voice.escuchando() ? `Escuchando · ${this.voice.remainingSeconds()} s` : this.saving() ? 'Guardando…'
    : this.reviewingVoice() ? 'Revisá el dictado y guardá tu observación.' : this.saved() ? 'Observación guardada' : this.dirty() ? 'Cambios pendientes' : '');
  readonly conflict = signal<RoutineNote | null>(null);
  readonly dirty = computed(() => this.draft() !== this.baseline());
  readonly sheet = computed(() => this.routine()?.layout.sheets.find(s => s.id === this.activeSheet()) ?? null);
  readonly exercises = computed(() => this.routine()?.layout.sheets.flatMap(s => s.cells.filter(c => this.selectedIds().includes(c.id)).map(c => ({ cell: c, sheet: s.name }))) ?? []);
  readonly weekOptions = computed(() => [...new Set([this.week(), currentTrainingWeek(), ...this.savedWeeks()])].sort().reverse());
  readonly columnOptions = columnOptions;
  name = '';
  driveUrl = '';
  selectedFile: File | null = null;
  private saveTimer: ReturnType<typeof setTimeout> | null = null;
  private savingTask: Promise<boolean> | null = null;
  private alive = true;
  private noteRequest = 0;
  private importTimer: ReturnType<typeof setInterval> | null = null;

  constructor() {
    this.destroyRef.onDestroy(() => {
      this.alive = false; this.voice.cancelar(); this.clearTimer(); this.stopImportTimer();
    });
    const id = Number(this.route.snapshot.paramMap.get('routineId'));
    if (id) void this.loadRoutine(id); else void this.loadList();
  }

  private message(error: unknown): string {
    return error instanceof HttpErrorResponse && typeof error.error?.title === 'string' ? error.error.title
      : 'No pudimos completar la operación. Revisá la conexión e intentá nuevamente.';
  }

  async loadList(): Promise<void> {
    this.busy.set(true); this.error.set('');
    try { const list = await firstValueFrom(this.api.list()); if (this.alive) this.routines.set(list); }
    catch (e) { if (this.alive) this.error.set(this.message(e)); }
    finally { if (this.alive) this.busy.set(false); }
  }

  async loadRoutine(id: number): Promise<void> {
    this.busy.set(true); this.error.set('');
    try {
      const routine = await firstValueFrom(this.api.get(id));
      if (!this.alive) return;
      this.installRoutine(routine);
      if (routine.confirmed) {
        const detected = this.detectedIds(routine);
        if (detected.some(id => !routine.exerciseIds.includes(id))) {
          const updated = await firstValueFrom(this.api.enableExercises(routine.id, detected));
          if (!this.alive) return;
          this.installRoutine(updated);
        }
        await this.loadNotes();
      }
    } catch (e) { if (this.alive) this.error.set(this.message(e)); }
    finally { if (this.alive) this.busy.set(false); }
  }

  private installRoutine(routine: RoutineView): void {
    this.routine.set(routine); this.name = routine.name;
    this.selectedIds.set(routine.confirmed ? routine.exerciseIds : [...new Set([...routine.exerciseIds, ...this.detectedIds(routine)])]);
    this.activeSheet.set(routine.layout.sheets[0]?.id ?? '');
  }

  private detectedIds(routine: RoutineView): string[] { return routine.layout.sheets.flatMap(detectExerciseIds); }

  chooseExerciseColumn(sheetId: string, value: string): void {
    const sheet = this.routine()?.layout.sheets.find(s => s.id === sheetId);
    if (!sheet || !value || this.routine()?.confirmed) return;
    const ids = exerciseIdsInColumn(sheet, Number(value));
    this.selectedIds.update(previous => [...previous.filter(id => !sheet.cells.some(c => c.id === id)), ...ids]);
  }

  chooseFile(event: Event): void {
    this.selectedFile = (event.target as HTMLInputElement).files?.[0] ?? null;
  }

  async importRoutine(source: 'file' | 'drive'): Promise<void> {
    if (this.busy()) return;
    this.error.set('');
    if (source === 'file' && (!this.selectedFile || this.selectedFile.size > 10 * 1024 * 1024)) {
      this.error.set('Elegí un archivo de hasta 10 MB.'); return;
    }
    if (source === 'drive' && !this.driveUrl.trim()) { this.error.set('Pegá el enlace de Google Drive.'); return; }
    this.busy.set(true);
    this.importName.set(source === 'file' ? this.selectedFile!.name : 'Enlace de Google Drive');
    this.importStage.set(source === 'file' ? 'uploading' : 'reading'); this.uploadPercent.set(null); this.importSeconds.set(0);
    this.stopImportTimer(); this.importTimer = setInterval(() => this.importSeconds.update(seconds => seconds + 1), 1000);
    try {
      const operation = source === 'file' ? this.api.upload(this.selectedFile!).pipe(
        tap(event => {
          if (!this.alive) return;
          if (event.type === HttpEventType.UploadProgress && event.total && event.total > 0) {
            this.uploadPercent.set(Math.min(100, Math.floor(event.loaded * 100 / event.total)));
            if (event.loaded >= event.total) this.importStage.set('reading');
          }
          if (event.type === HttpEventType.ResponseHeader) this.importStage.set('reading');
        }),
        filter((event): event is HttpResponse<RoutineView> => event.type === HttpEventType.Response),
        map(event => { if (!event.body) throw new Error('Respuesta vacía'); return event.body; }),
      ) : this.api.drive(this.driveUrl.trim());
      const routine = await firstValueFrom(operation);
      if (this.alive) { this.importStage.set('preparing'); this.installRoutine(routine); this.importStage.set('ready'); }
    } catch (e) { if (this.alive) { this.error.set(this.message(e)); this.importStage.set('failed'); } }
    finally { this.stopImportTimer(); if (this.alive) this.busy.set(false); }
  }

  async confirmImport(): Promise<void> {
    const routine = this.routine();
    if (!routine || this.busy() || !this.selectedIds().length) return;
    this.busy.set(true); this.error.set('');
    try {
      const result = await firstValueFrom(this.api.confirm(routine.id, this.name, this.selectedIds()));
      if (!this.alive) return;
      this.installRoutine(result);
      this.importStage.set(null);
      this.busy.set(false);
      await this.router.navigateByUrl(`/rutinas/${result.id}`, { replaceUrl: true });
    } catch (e) { if (this.alive) this.error.set(this.message(e)); }
    finally { if (this.alive) this.busy.set(false); }
  }

  async cancelImport(): Promise<void> {
    const routine = this.routine();
    if (!routine || routine.confirmed || this.busy()) return;
    this.busy.set(true); this.error.set('');
    try {
      await firstValueFrom(this.api.discard(routine.id));
      if (this.alive) { this.routine.set(null); this.importStage.set(null); await this.loadList(); }
    } catch (e) { if (this.alive) this.error.set(this.message(e)); }
    finally { if (this.alive) this.busy.set(false); }
  }

  async loadNotes(): Promise<void> {
    const routine = this.routine();
    if (!routine?.confirmed) return;
    const request = ++this.noteRequest;
    this.notesLoading.set(true); this.notesReady.set(false); this.error.set('');
    try {
      const [notes, weeks] = await Promise.all([firstValueFrom(this.api.notes(routine.id, this.week())), firstValueFrom(this.api.weeks(routine.id))]);
      if (!this.alive || request !== this.noteRequest) return;
      this.notes.set(notes); this.savedWeeks.set(weeks); this.notesReady.set(true);
    } catch (e) { if (this.alive && request === this.noteRequest) this.error.set(this.message(e)); }
    finally { if (this.alive && request === this.noteRequest) this.notesLoading.set(false); }
  }

  async changeWeek(value: string): Promise<void> {
    const week = mondayOf(value);
    if (!week || week === this.week() || !await this.closeEditor()) return;
    this.week.set(week); this.notes.set([]); await this.loadNotes();
  }

  moveWeek(direction: number): void {
    const date = new Date(this.week() + 'T12:00:00Z'); date.setUTCDate(date.getUTCDate() + direction * 7);
    void this.changeWeek(date.toISOString().slice(0, 10));
  }

  async changeSheet(id: string): Promise<void> {
    if (id !== this.activeSheet() && await this.closeEditor()) this.activeSheet.set(id);
  }

  openById(id: string): void {
    const cell = this.exercises().find(e => e.cell.id === id)?.cell;
    if (cell) this.openEditor(cell);
  }

  openEditor(cell: RoutineCell): boolean {
    if (!this.notesReady() || !this.selectedIds().includes(cell.id)) return false;
    if (this.editing()?.id === cell.id) return true;
    if (this.saving() || this.dirty() || this.reviewingVoice() || this.voice.escuchando()) {
      this.noteError.set('Guardá la observación actual antes de pasar a otro ejercicio.');
      this.grid()?.focusRecord(this.editing()!.id); return false;
    }
    const note = this.notes().find(n => n.exerciseId === cell.id);
    this.editing.set(cell); this.baseline.set(note?.text ?? ''); this.revision.set(note?.revision ?? null);
    this.draft.set(note?.text ?? ''); this.noteError.set(''); this.conflict.set(null); this.saved.set(false); this.reviewingVoice.set(false);
    try {
      const restored = sessionStorage.getItem(this.draftKey());
      if (restored !== null && restored !== this.baseline()) {
        this.draft.set(restored); this.reviewingVoice.set(true);
        this.noteError.set('Recuperamos un borrador pendiente. Revisalo antes de guardarlo.');
      }
    } catch { /* Draft recovery is optional. */ }
    return true;
  }

  editCell(event: { cell: RoutineCell; text: string }): void {
    if (this.openEditor(event.cell)) this.updateDraft(event.text);
  }

  dictateExercise(cell: RoutineCell): void {
    if (!this.voice.soportado || !this.openEditor(cell)) return;
    this.toggleVoice(); this.grid()?.focusRecord(cell.id, false);
  }

  updateDraft(value: string): void {
    this.draft.set(value); this.saved.set(false); this.persistDraft(); this.clearTimer();
    if (!this.reviewingVoice() && !this.conflict()) this.saveTimer = setTimeout(() => { void this.saveNote(); }, 1500);
  }

  toggleVoice(): void {
    const cellId = this.editing()?.id, week = this.week();
    if (!cellId || this.saving() || this.conflict()) return;
    this.clearTimer();
    if (this.voice.escuchando()) { this.voice.detener(); return; }
    this.voice.escuchar(text => {
      if (this.editing()?.id !== cellId || this.week() !== week) return;
      this.reviewingVoice.set(true);
      this.draft.update(current => current ? `${current}\n${text}` : text);
      this.saved.set(false); this.persistDraft();
    });
  }

  saveNote(): Promise<boolean> {
    if (this.savingTask) return this.savingTask;
    this.savingTask = this.saveCurrent().finally(() => { this.savingTask = null; });
    return this.savingTask;
  }

  private async saveCurrent(): Promise<boolean> {
    this.clearTimer();
    const routine = this.routine(), cell = this.editing();
    if (!routine || !cell || !this.dirty()) return true;
    if (this.voice.escuchando()) { this.noteError.set('Detené el dictado y revisá el texto antes de guardar.'); return false; }
    if (this.conflict()) return false;
    const text = this.draft(), week = this.week(), key = this.draftKey();
    this.saving.set(true); this.noteError.set('');
    try {
      const note = await firstValueFrom(this.api.save(routine.id, week, cell.id, text, this.revision()));
      if (!this.alive) return false;
      this.notes.update(notes => [...notes.filter(n => n.exerciseId !== cell.id), note]);
      this.revision.set(note.revision); this.baseline.set(text); this.saved.set(!this.dirty());
      if (this.draft() === text) {
        this.reviewingVoice.set(false);
        try { sessionStorage.removeItem(key); } catch { /* No storage. */ }
      } else if (!this.reviewingVoice()) this.saveTimer = setTimeout(() => { void this.saveNote(); }, 1500);
      this.savedWeeks.update(weeks => [...new Set([...weeks, week])]);
      return !this.dirty();
    } catch (e) {
      if (!this.alive) return false;
      this.noteError.set(this.message(e)); this.persistDraft();
      if (e instanceof HttpErrorResponse && e.status === 409) {
        try {
          const notes = await firstValueFrom(this.api.notes(routine.id, week));
          if (this.alive) this.conflict.set(notes.find(n => n.exerciseId === cell.id) ?? null);
        } catch { /* The pending draft and revision remain unchanged. */ }
      }
      return false;
    } finally { if (this.alive) this.saving.set(false); }
  }

  useStoredVersion(): void {
    const note = this.conflict();
    if (!note) return;
    this.notes.update(notes => [...notes.filter(n => n.exerciseId !== note.exerciseId), note]);
    this.draft.set(note.text); this.baseline.set(note.text); this.revision.set(note.revision);
    this.conflict.set(null); this.noteError.set(''); this.reviewingVoice.set(false); this.persistDraft();
  }

  async overwriteStoredVersion(): Promise<void> {
    const note = this.conflict();
    if (!note) return;
    this.revision.set(note.revision); this.conflict.set(null); await this.saveNote();
  }

  async closeEditor(): Promise<boolean> {
    if (!this.editing()) return true;
    if (this.voice.escuchando()) { this.voice.detener(); this.noteError.set('Revisá el dictado y volvé a guardar y cerrar.'); return false; }
    if (this.reviewingVoice() && this.dirty()) { this.noteError.set('Revisá el dictado y elegí Guardar observación antes de continuar.'); return false; }
    if (!await this.saveNote() || this.dirty()) return false;
    this.editing.set(null); return true;
  }

  async canLeave(): Promise<boolean> { return !this.busy() && await this.closeEditor(); }

  beforeUnload(event: BeforeUnloadEvent): void {
    if (this.dirty() || this.saving() || this.voice.escuchando()) { this.persistDraft(); event.preventDefault(); }
  }

  private draftKey(): string { return `routine-draft:${this.auth.account()?.studentId}:${this.routine()?.id}:${this.week()}:${this.editing()?.id}`; }
  private persistDraft(): void {
    try { if (this.editing()) sessionStorage.setItem(this.draftKey(), this.draft()); } catch { /* Network error still keeps the in-memory draft. */ }
  }
  private clearTimer(): void { if (this.saveTimer !== null) { clearTimeout(this.saveTimer); this.saveTimer = null; } }
  private stopImportTimer(): void { if (this.importTimer !== null) { clearInterval(this.importTimer); this.importTimer = null; } }
}

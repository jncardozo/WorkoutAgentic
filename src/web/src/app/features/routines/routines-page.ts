import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthApi } from '../../core/auth-api';
import { RoutineCell, RoutineNote, RoutinesApi, RoutineSummary, RoutineView } from '../../core/routines-api';
import { DictadoVoz } from '../planilla/dictado-voz';
import { RoutineGrid } from './routine-grid';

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
  private readonly editor = viewChild<ElementRef<HTMLDialogElement>>('noteEditor');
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
  readonly conflict = signal<RoutineNote | null>(null);
  readonly dirty = computed(() => this.draft() !== this.baseline());
  readonly sheet = computed(() => this.routine()?.layout.sheets.find(s => s.id === this.activeSheet()) ?? null);
  readonly exercises = computed(() => this.routine()?.layout.sheets.flatMap(s => s.cells.filter(c => this.selectedIds().includes(c.id)).map(c => ({ cell: c, sheet: s.name }))) ?? []);
  readonly weekOptions = computed(() => [...new Set([this.week(), currentTrainingWeek(), ...this.savedWeeks()])].sort().reverse());
  name = '';
  driveUrl = '';
  selectedFile: File | null = null;
  private saveTimer: ReturnType<typeof setTimeout> | null = null;
  private savingTask: Promise<boolean> | null = null;
  private alive = true;
  private noteRequest = 0;

  constructor() {
    this.destroyRef.onDestroy(() => {
      this.alive = false; this.voice.cancelar(); this.clearTimer();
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
      if (routine.confirmed) await this.loadNotes();
    } catch (e) { if (this.alive) this.error.set(this.message(e)); }
    finally { if (this.alive) this.busy.set(false); }
  }

  private installRoutine(routine: RoutineView): void {
    this.routine.set(routine); this.name = routine.name;
    this.selectedIds.set(routine.exerciseIds);
    this.activeSheet.set(routine.layout.sheets[0]?.id ?? '');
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
    try {
      const operation = source === 'file' ? this.api.upload(this.selectedFile!) : this.api.drive(this.driveUrl.trim());
      const routine = await firstValueFrom(operation);
      if (this.alive) this.installRoutine(routine);
    } catch (e) { if (this.alive) this.error.set(this.message(e)); }
    finally { if (this.alive) this.busy.set(false); }
  }

  toggleExercise(id: string): void {
    this.selectedIds.update(ids => ids.includes(id) ? ids.filter(x => x !== id) : [...ids, id]);
  }

  async confirmImport(): Promise<void> {
    const routine = this.routine();
    if (!routine || this.busy() || !this.selectedIds().length) return;
    this.busy.set(true); this.error.set('');
    try {
      const result = await firstValueFrom(this.api.confirm(routine.id, this.name, this.selectedIds()));
      if (!this.alive) return;
      this.installRoutine(result);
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
      if (this.alive) { this.routine.set(null); await this.loadList(); }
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

  openById(id: string): void {
    const cell = this.exercises().find(e => e.cell.id === id)?.cell;
    if (cell) this.openEditor(cell);
  }

  openEditor(cell: RoutineCell): void {
    if (!this.notesReady() || this.saving()) return;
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
    this.editor()?.nativeElement.showModal();
  }

  updateDraft(value: string): void {
    this.draft.set(value); this.saved.set(false); this.persistDraft(); this.clearTimer();
    if (!this.reviewingVoice() && !this.conflict()) this.saveTimer = setTimeout(() => { void this.saveNote(); }, 1500);
  }

  toggleVoice(): void {
    this.clearTimer();
    if (this.voice.escuchando()) { this.voice.detener(); return; }
    this.voice.escuchar(text => {
      if (!this.editing()) return;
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
    if (!await this.saveNote() || this.dirty()) return false;
    this.editor()?.nativeElement.close(); this.editing.set(null); return true;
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
}

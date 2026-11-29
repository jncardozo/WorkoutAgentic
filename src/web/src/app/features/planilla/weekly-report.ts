import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, computed, effect, inject, input, output, signal, viewChild } from '@angular/core';
import { Subscription } from 'rxjs';
import { FilaConfirmadaVista, PlanillaApi, WeeklyReportView, WeeklyTrainingView, fallaDe } from '../../core/planilla-api';
import { HISTORY_TIME_ZONE } from './training-history-weeks';

const exerciseKey = (value: string) => value.trim().replace(/\s+/g, ' ').toLocaleUpperCase('es-AR');

@Component({
  selector: 'app-weekly-report',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './weekly-report.html',
  styleUrl: './weekly-report.scss',
})
export class WeeklyReport {
  private readonly api = inject(PlanillaApi);
  private readonly requests = new Subscription();
  private readonly dialog = viewChild<ElementRef<HTMLDialogElement>>('reportDialog');
  private readonly groupInput = viewChild<ElementRef<HTMLInputElement>>('groupInput');
  private readonly emailInput = viewChild<ElementRef<HTMLInputElement>>('emailInput');
  readonly studentId = input.required<number>();
  readonly weekStart = input.required<string>();
  readonly closed = output<void>();
  readonly report = signal<WeeklyReportView | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly downloading = signal(false);
  readonly sending = signal(false);
  readonly savingGroup = signal(false);
  readonly editor = signal<{ exercise: string; draft: string } | null>(null);
  readonly emailOpen = signal(false);
  readonly configured = signal<boolean | null>(null);
  readonly checkingEmail = signal(false);
  readonly emailCheckError = signal(false);
  readonly recipient = signal('');
  readonly actionsLocked = computed(() => this.loading() || this.downloading() || this.sending() || this.savingGroup() || this.editor() !== null);
  readonly series = computed(() => this.report()?.trainings.reduce((total, training) => total + training.exercises.reduce((count, exercise) => count + exercise.rows.length, 0), 0) ?? 0);
  readonly exerciseCount = computed(() => new Set(this.report()?.trainings.flatMap(training => training.exercises.map(exercise => exerciseKey(exercise.name))) ?? []).size);
  readonly rangeLabel = computed(() => {
    const report = this.report();
    if (!report) return '';
    return new Intl.DateTimeFormat('es-AR', { timeZone: 'UTC', day: 'numeric', month: 'long', year: 'numeric' })
      .formatRange(new Date(`${report.weekStart}T00:00:00Z`), new Date(`${report.weekEnd}T00:00:00Z`));
  });

  constructor() {
    effect(() => { this.studentId(); this.weekStart(); this.load(); });
    effect(() => { const dialog = this.dialog()?.nativeElement; if (dialog && !dialog.open) dialog.showModal(); });
    effect(() => this.groupInput()?.nativeElement.focus());
    effect(() => this.emailInput()?.nativeElement.focus());
    inject(DestroyRef).onDestroy(() => { this.requests.unsubscribe(); this.dialog()?.nativeElement.close(); });
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.requests.add(this.api.weeklyReport(this.studentId(), this.weekStart()).subscribe({
      next: report => { this.report.set(report); this.loading.set(false); },
      error: error => { this.loading.set(false); this.failed(error); },
    }));
  }

  close(event?: Event): void {
    event?.preventDefault();
    if (this.sending() || this.savingGroup() || this.downloading()) return;
    if (this.editor()) { this.error.set('Guardá o cancelá el grupo muscular antes de volver.'); return; }
    this.closed.emit();
  }

  download(): void {
    if (this.actionsLocked() || !this.report()?.trainings.length) return;
    this.downloading.set(true); this.error.set(null); this.message.set(null);
    this.requests.add(this.api.downloadWeeklyReport(this.studentId(), this.weekStart()).subscribe({
      next: file => {
        const url = URL.createObjectURL(file);
        const link = document.createElement('a'); link.href = url; link.download = `reporte-semanal-${this.weekStart()}.pdf`; link.click();
        URL.revokeObjectURL(url); this.downloading.set(false); this.message.set('Descargaste el reporte semanal en PDF.');
      },
      error: error => { this.downloading.set(false); this.failed(error); },
    }));
  }

  openEmail(): void {
    if (this.actionsLocked()) return;
    this.emailOpen.set(true); this.checkingEmail.set(true); this.emailCheckError.set(false);
    this.requests.add(this.api.emailConfigurationStatus().subscribe({
      next: status => { this.configured.set(status.configured); this.checkingEmail.set(false); },
      error: () => { this.checkingEmail.set(false); this.emailCheckError.set(true); },
    }));
  }

  send(event: Event): void {
    event.preventDefault();
    if (this.actionsLocked() || this.configured() !== true || !this.emailOpen()) return;
    const email = this.recipient().trim();
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) { this.error.set('Escribí una dirección de correo válida.'); return; }
    this.sending.set(true); this.error.set(null); this.message.set(null);
    this.requests.add(this.api.emailWeeklyReport(this.studentId(), this.weekStart(), email).subscribe({
      next: response => { this.sending.set(false); this.message.set(response.mensaje); },
      error: error => { this.sending.set(false); this.failed(error); },
    }));
  }

  editGroup(exercise: string, muscleGroup: string | null): void {
    if (this.actionsLocked()) return;
    this.error.set(null); this.editor.set({ exercise, draft: muscleGroup ?? '' });
  }

  updateGroup(value: string): void { this.editor.update(editor => editor ? { ...editor, draft: value } : editor); }
  cancelGroup(): void { if (!this.savingGroup()) { this.editor.set(null); this.error.set(null); } }

  saveGroup(event: Event): void {
    event.preventDefault();
    const editor = this.editor();
    if (!editor || this.savingGroup() || this.sending() || this.downloading()) return;
    this.savingGroup.set(true); this.error.set(null);
    this.requests.add(this.api.saveExerciseGroup(this.studentId(), editor.exercise, editor.draft.trim() || null).subscribe({
      next: saved => {
        this.report.update(report => report ? { ...report, trainings: report.trainings.map(training => ({ ...training,
          exercises: training.exercises.map(exercise => exerciseKey(exercise.name) === exerciseKey(saved.exercise) ? { ...exercise, muscleGroup: saved.muscleGroup } : exercise),
        })) } : report);
        this.savingGroup.set(false); this.editor.set(null);
      },
      error: error => { this.savingGroup.set(false); this.failed(error); },
    }));
  }

  date(value: string): string { return new Intl.DateTimeFormat('es-AR', { timeZone: HISTORY_TIME_ZONE, dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value)); }
  muscleGroups(training: WeeklyTrainingView): string { return [...new Set(training.exercises.map(exercise => exercise.muscleGroup ?? 'Sin especificar'))].join(' · '); }
  loadLabel(row: FilaConfirmadaVista): string {
    if (row.unidad === 'PesoCorporal') return 'Al cuerpo';
    if (row.unidad === 'Tiempo') return row.tiempoSeg === null ? 'Sin tiempo registrado' : `${row.tiempoSeg} s`;
    return row.pesoKg === null ? 'Sin carga registrada' : `${new Intl.NumberFormat('es-AR').format(row.pesoKg)} kg`;
  }
  private failed(error: unknown): void { const failure = fallaDe(error); this.error.set(failure.detalle ?? failure.titulo); }
}

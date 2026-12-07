import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, input, output } from '@angular/core';
import { RoutineCell, RoutineNote, RoutineSheet } from '../../core/routines-api';
import { exerciseContext } from './routine-exercises';

@Component({
  selector: 'app-routine-grid',
  templateUrl: './routine-grid.html', styleUrl: './routine-grid.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RoutineGrid {
  private readonly element = inject<ElementRef<HTMLElement>>(ElementRef);
  readonly sheet = input.required<RoutineSheet>();
  readonly exerciseIds = input<string[]>([]);
  readonly notes = input<RoutineNote[]>([]);
  readonly preview = input(false);
  readonly locked = input(false);
  readonly activeId = input<string | null>(null);
  readonly draft = input('');
  readonly dirty = input(false);
  readonly saving = input(false);
  readonly listening = input(false);
  readonly voiceSupported = input(false);
  readonly reviewPending = input(false);
  readonly partial = input('');
  readonly status = input('');
  readonly error = input('');
  readonly conflictText = input<string | null>(null);
  readonly editRequested = output<RoutineCell>();
  readonly dictationRequested = output<RoutineCell>();
  readonly textChanged = output<{ cell: RoutineCell; text: string }>();
  readonly saveRequested = output<void>();
  readonly closeRequested = output<void>();
  readonly storedVersionRequested = output<void>();
  readonly overwriteRequested = output<void>();
  readonly columns = computed(() => {
    const widths = [...this.sheet().columnWidths];
    for (const cell of this.sheet().cells.filter(c => this.selected().has(c.id))) {
      const total = widths.slice(cell.column, cell.column + cell.columnSpan).reduce((a, b) => a + b, 0);
      if (total < 420) for (let c = cell.column; c < cell.column + cell.columnSpan; c++) widths[c] += (420 - total) / cell.columnSpan;
    }
    return widths.map(w => `${w}px`).join(' ') + ' 340px';
  });
  readonly rows = computed(() => '36px ' + this.sheet().rowHeights.map(h => `minmax(${h}px, auto)`).join(' '));
  readonly selected = computed(() => new Set(this.exerciseIds()));
  readonly noteMap = computed(() => new Map(this.notes().map(n => [n.exerciseId, n.text])));
  readonly rowExercises = computed(() => {
    const groups = this.sheet().rowHeights.map((_, row) => ({ row, cells: this.sheet().cells.filter(c => c.row === row && this.selected().has(c.id)) }));
    let coveredUntil = 0;
    return groups.flatMap((group, index) => {
      if (index < coveredUntil) return [];
      const next = groups.slice(index + 1).find(g => g.cells.length)?.row ?? groups.length;
      const span = group.cells.length ? Math.min(Math.max(...group.cells.map(c => c.rowSpan)), next - index) : 1;
      coveredUntil = index + span;
      return [{ ...group, span }];
    });
  });

  context(cell: RoutineCell): string { return exerciseContext(this.sheet(), cell); }
  value(cell: RoutineCell): string { return this.activeId() === cell.id ? this.draft() : this.noteMap().get(cell.id) ?? ''; }
  otherPending(cell: RoutineCell): boolean {
    return this.activeId() !== cell.id && (this.dirty() || this.saving() || this.listening() || this.reviewPending());
  }
  readOnly(cell: RoutineCell): boolean { return this.preview() || this.locked() || this.listening() || this.otherPending(cell); }
  inputText(cell: RoutineCell, event: Event): void {
    const field = event.target as HTMLTextAreaElement;
    if (this.readOnly(cell)) { field.value = this.value(cell); return; }
    this.textChanged.emit({ cell, text: field.value });
  }
  focusRecord(id: string, focus = true): void {
    const field = [...this.element.nativeElement.querySelectorAll<HTMLTextAreaElement>('textarea[data-exercise-id]')].find(e => e.dataset['exerciseId'] === id);
    if (field) { if (focus) field.focus({ preventScroll: true }); field.scrollIntoView?.({ block: 'nearest', inline: 'nearest', behavior: 'auto' }); }
  }

  cellStyle(cell: RoutineCell): Record<string, string | number> {
    const s = cell.style;
    return {
      'grid-row': `${cell.row + 2} / span ${cell.rowSpan}`, 'grid-column': `${cell.column + 1} / span ${cell.columnSpan}`,
      'background-color': s.background ?? '#ffffff', color: s.color ?? '#222222',
      'font-weight': s.bold ? '700' : '400', 'font-style': s.italic ? 'italic' : 'normal',
      'font-size': `${this.selected().has(cell.id) ? Math.max(14, s.fontSize) : s.fontSize}px`, 'text-align': s.align, 'font-family': s.fontFamily ?? 'Arial, sans-serif',
      'border-top-color': s.borderTop ?? '#d5d5d5', 'border-right-color': s.borderRight ?? '#d5d5d5',
      'border-bottom-color': s.borderBottom ?? '#d5d5d5', 'border-left-color': s.borderLeft ?? '#d5d5d5',
    };
  }
}

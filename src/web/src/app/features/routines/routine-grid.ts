import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RoutineCell, RoutineNote, RoutineSheet } from '../../core/routines-api';

@Component({
  selector: 'app-routine-grid',
  templateUrl: './routine-grid.html', styleUrl: './routine-grid.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RoutineGrid {
  readonly sheet = input.required<RoutineSheet>();
  readonly exerciseIds = input<string[]>([]);
  readonly notes = input<RoutineNote[]>([]);
  readonly preview = input(false);
  readonly locked = input(false);
  readonly exerciseSelected = output<string>();
  readonly editRequested = output<RoutineCell>();
  readonly columns = computed(() => this.sheet().columnWidths.map(w => `${w}px`).join(' ') + ' 240px');
  readonly rows = computed(() => '36px ' + this.sheet().rowHeights.map(h => `minmax(${h}px, auto)`).join(' '));
  readonly selected = computed(() => new Set(this.exerciseIds()));
  readonly noteMap = computed(() => new Map(this.notes().map(n => [n.exerciseId, n.text])));
  readonly rowExercises = computed(() => this.sheet().rowHeights.map((_, row) => ({ row,
    cells: this.sheet().cells.filter(c => c.row === row && this.selected().has(c.id)),
  })).filter(r => r.cells.length > 0));

  cellStyle(cell: RoutineCell): Record<string, string | number> {
    const s = cell.style;
    return {
      'grid-row': `${cell.row + 2} / span ${cell.rowSpan}`, 'grid-column': `${cell.column + 1} / span ${cell.columnSpan}`,
      'background-color': s.background ?? '#ffffff', color: s.color ?? '#222222',
      'font-weight': s.bold ? '700' : '400', 'font-style': s.italic ? 'italic' : 'normal',
      'font-size': `${s.fontSize}px`, 'text-align': s.align, 'font-family': s.fontFamily ?? 'Arial, sans-serif',
      'border-top-color': s.borderTop ?? '#d5d5d5', 'border-right-color': s.borderRight ?? '#d5d5d5',
      'border-bottom-color': s.borderBottom ?? '#d5d5d5', 'border-left-color': s.borderLeft ?? '#d5d5d5',
    };
  }
}

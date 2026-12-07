import { RoutineCell, RoutineSheet } from '../../core/routines-api';

const clean = (text: string) => text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/[:.]/g, '').trim();
const heading = (text: string) => /^(ejercicios?|nombre (?:del )?ejercicio|exercises?|exercise name)$/.test(clean(text));
const contextLabel = (text: string) => /^(dia|sesion|session|day)\s+\d+\b/.test(clean(text));
const excluded = (text: string) => !/[\p{L}]/u.test(text) || heading(text)
  || /^(descanso|indicacion|indicaciones|semana|sesion|session|dia|day|series?|repeticiones|comentarios|observaciones|notas|total)\b/.test(clean(text))
  || /^\d[\d\s.,:/x%+-]*(min|minutos|seg|segundos|s|kg|reps?)?$/.test(clean(text));

/** Select only literal exercise cells identified by document headings or a prescription row. */
export function detectExerciseIds(sheet: RoutineSheet): string[] {
  const headers = sheet.cells.filter(c => heading(c.text));
  const ids = new Set<string>();
  for (const cell of sheet.cells) {
    if (excluded(cell.text)) continue;
    if (headers.some(h => h.column === cell.column && h.row < cell.row && cell.columnSpan <= h.columnSpan)) ids.add(cell.id);
  }
  // Coach templates can use a session title over the exercise column, with
  // "Indicación:" in a separate column on the first row of each exercise.
  for (const marker of sheet.cells.filter(c => /^(indicacion|prescripcion)$/.test(clean(c.text)))) {
    const candidates = sheet.cells.filter(c => c.column < marker.column && c.row <= marker.row && c.row + c.rowSpan > marker.row && !excluded(c.text));
    if (candidates.length === 1) ids.add(candidates[0].id);
  }
  return sheet.cells.filter(c => ids.has(c.id)).sort((a, b) => a.row - b.row || a.column - b.column).map(c => c.id);
}

export function exerciseIdsInColumn(sheet: RoutineSheet, column: number): string[] {
  return sheet.cells.filter(c => c.column === column && !excluded(c.text)).map(c => c.id);
}

export function exerciseContext(sheet: RoutineSheet, exercise: RoutineCell): string {
  const labels = sheet.cells.filter(c => contextLabel(c.text) && c.row <= exercise.row && c.column <= exercise.column);
  const day = labels.filter(c => /^(dia|day)\b/.test(clean(c.text)) && c.row + c.rowSpan > exercise.row).sort((a, b) => b.row - a.row)[0];
  const session = labels.filter(c => /^(sesion|session)\b/.test(clean(c.text))).sort((a, b) => b.row - a.row)[0];
  return [...new Set([sheet.name, day?.text, session?.text].filter((v): v is string => !!v))].join(' · ');
}

export function columnOptions(sheet: RoutineSheet): { column: number; label: string }[] {
  return sheet.columnWidths.map((_, column) => ({ column, label: `Columna ${column + 1} · ${sheet.cells.filter(c => c.column === column && !excluded(c.text)).slice(0, 2).map(c => c.text).join(' / ')}` }))
    .filter(option => exerciseIdsInColumn(sheet, option.column).length > 0);
}

import { RoutineCell, RoutineSheet } from '../../core/routines-api';
import { detectExerciseIds, exerciseContext, exerciseIdsInColumn } from './routine-exercises';

const cell = (id: string, row: number, column: number, text: string, rowSpan = 1, columnSpan = 1): RoutineCell => ({
  id, row, column, text, rowSpan, columnSpan, style: { background: '#fff', color: '#000', fontSize: 14, bold: false, italic: false, align: 'left' },
});
const sheet = (cells: RoutineCell[]): RoutineSheet => ({ id: 'sheet', name: 'Rutina', columnWidths: [80, 180, 180, 180, 180], rowHeights: Array(15).fill(24), cells });

describe('Identificación de filas de rutina', () => {
  it('identifica ejercicios por encabezado sin confundir días, descanso y prescripciones', () => {
    const data = sheet([cell('h', 0, 2, 'Ejercicio'), cell('d', 1, 0, 'Día 1', 3), cell('e1', 1, 2, 'Press banca inclinado'),
      cell('p1', 1, 3, '3 x 8'), cell('e2', 2, 2, 'Remo'), cell('rest', 3, 2, '-'), cell('rest-title', 4, 2, 'Descanso')]);
    expect(detectExerciseIds(data)).toEqual(['e1', 'e2']);
  });
  it('identifica la estructura de sesiones con Indicación y conserva ejercicios repetidos', () => {
    const data = sheet([cell('s1', 0, 0, 'SESIÓN 1', 1, 2), cell('e1', 1, 0, 'Press con mancuernas', 2, 2),
      cell('r1', 1, 2, '2 min', 4), cell('i1', 1, 3, 'Indicación:'), cell('p1', 1, 4, '3 series x 8'),
      cell('note', 3, 0, 'Bajada controlada', 1, 2), cell('s2', 5, 0, 'SESIÓN 2', 1, 2),
      cell('e2', 6, 0, 'Press con mancuernas', 2, 2), cell('r2', 6, 2, '1.30 min'), cell('i2', 6, 3, 'Indicación:')]);
    expect(detectExerciseIds(data)).toEqual(['e1', 'e2']);
    expect(exerciseContext(data, data.cells.find(c => c.id === 'e1')!)).toBe('Rutina · SESIÓN 1');
    expect(exerciseContext(data, data.cells.find(c => c.id === 'e2')!)).toBe('Rutina · SESIÓN 2');
  });
  it('no adivina una columna cuando el documento no la identifica', () => {
    const data = sheet([cell('a', 1, 1, 'Press'), cell('b', 2, 1, 'Remo'), cell('c', 3, 1, 'Descanso')]);
    expect(detectExerciseIds(data)).toEqual([]);
    expect(exerciseIdsInColumn(data, 1)).toEqual(['a', 'b']);
  });
  it('no elige un ejercicio por semejanza cuando dos celdas compiten por la indicación', () => {
    expect(detectExerciseIds(sheet([cell('a', 1, 0, 'Pecho'), cell('b', 1, 1, 'Press'), cell('m', 1, 3, 'Indicación:')]))).toEqual([]);
  });
});

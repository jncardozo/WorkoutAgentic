import { PlanillaConfirmadaVista } from '../../core/planilla-api';
import { groupTrainingWeeks, historyDateKey } from './training-history-weeks';

const entry = (id: number, confirmadaUtc: string): PlanillaConfirmadaVista => ({
  id, confirmadaUtc, alumnoId: 1, sesionId: id, filas: [],
});

describe('Semanas del historial', () => {
  it('identifica el día argentino sin usar el día UTC ni inventar fechas inválidas', () => {
    expect(historyDateKey('2026-11-20T02:59:59Z')).toBe('2026-11-19');
    expect(historyDateKey('2026-11-20T03:00:00Z')).toBe('2026-11-20');
    expect(historyDateKey('invalid')).toBeNull();
  });

  it('separa domingo y lunes según Argentina, aunque ambas confirmaciones sean lunes UTC', () => {
    const sunday = entry(1, '2026-11-30T02:59:59Z');
    const monday = entry(2, '2026-11-30T03:00:00Z');
    const input = [sunday, monday];
    const weeks = groupTrainingWeeks(input);
    expect(weeks.map(week => [week.key, week.entries.map(item => item.id)])).toEqual([
      ['2026-11-30', [2]], ['2026-11-23', [1]],
    ]);
    expect(weeks[1].label).toContain('23');
    expect(weeks[1].label).toContain('29');
    expect(input).toEqual([sunday, monday]);
  });

  it('agrupa una semana que cruza el año y ordena empates por número de planilla', () => {
    const weeks = groupTrainingWeeks([entry(1, '2026-12-28T12:00:00Z'),
      entry(2, '2027-01-03T12:00:00Z'), entry(3, '2027-01-03T12:00:00Z')]);
    expect(weeks).toHaveLength(1);
    expect(weeks[0].key).toBe('2026-12-28');
    expect(weeks[0].label).toContain('2026');
    expect(weeks[0].label).toContain('2027');
    expect(weeks[0].entries.map(item => item.id)).toEqual([3, 2, 1]);
  });

  it('conserva fechas inválidas en un grupo identificable sin inventar una semana', () => {
    expect(groupTrainingWeeks([entry(1, 'invalid')])[0]).toMatchObject({ key: 'unknown', label: 'Fecha no disponible' });
  });
});

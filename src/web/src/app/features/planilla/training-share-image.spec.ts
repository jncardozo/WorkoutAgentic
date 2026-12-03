import { FilaConfirmadaVista, PlanillaConfirmadaVista } from '../../core/planilla-api';
import { buildShareSvg, getShareStats, parseDurationMinutes } from './training-share-image';

export function shareRow(values: Partial<FilaConfirmadaVista> = {}): FilaConfirmadaVista {
  return { orden: 1, ejercicioCanonical: 'Sentadilla', nroSerie: 1, reps: 10, pesoKg: 50, unidad: 'Kg', tiempoSeg: null, incompleta: false, ...values };
}

export const SHARE_PLAN: PlanillaConfirmadaVista = {
  id: 23, alumnoId: 1, sesionId: 9, confirmadaUtc: '2026-12-02T18:00:00Z',
  name: 'Día de piernas', filas: [shareRow()],
};

describe('estadísticas de la imagen compartible', () => {
  it('usa los kg registrados una vez, sin multiplicar mancuernas ni lados, y distingue máxima de RM', () => {
    expect(getShareStats([
      shareRow({ ejercicioCanonical: 'Estocadas con mancuernas', pesoKg: 12, reps: 12 }),
      shareRow({ pesoKg: 60, reps: 8, isOneRepMax: false }),
    ])).toEqual({ sets: 2, volume: 624, partialVolume: false, maxLoad: 60, maxExercise: 'Sentadilla' });
  });

  it('no transforma tiempo, peso corporal, reps faltantes ni unidades desconocidas en volumen completo', () => {
    const stats = getShareStats([
      shareRow(), shareRow({ reps: null, pesoKg: 70, incompleta: true }),
      shareRow({ unidad: 'PesoCorporal', pesoKg: 80 }),
      shareRow({ unidad: 'Tiempo', pesoKg: 90, tiempoSeg: 60 }),
      shareRow({ unidad: 'Lb', pesoKg: 100 }), shareRow({ pesoKg: null }),
    ]);
    expect(stats).toEqual({ sets: 6, volume: 500, partialVolume: true, maxLoad: 70, maxExercise: 'Sentadilla' });
  });

  it('conserva el cero declarado y deja sin datos las métricas no calculables', () => {
    expect(getShareStats([shareRow({ pesoKg: 0 })]).volume).toBe(0);
    expect(getShareStats([shareRow({ unidad: 'PesoCorporal', pesoKg: null })])).toMatchObject({ sets: 1, volume: null, maxLoad: null, maxExercise: null });
    expect(getShareStats([])).toMatchObject({ sets: 0, volume: null, maxLoad: null });
  });

  it.each(['', '0', '-5', '12.5', '60abc', '1e2', '1441', 'Infinity'])('no inventa una duración a partir de %s', value => {
    expect(parseDurationMinutes(value)).toBeNull();
  });

  it('acepta minutos enteros explícitos dentro de un día', () => {
    expect(parseDurationMinutes('75')).toBe(75);
    expect(parseDurationMinutes('1440')).toBe(1440);
  });
});

describe('composición transparente', () => {
  it('resalta solo las zonas elegidas y omite la duración no declarada', () => {
    const document = new DOMParser().parseFromString(buildShareSvg(SHARE_PLAN, ['legs', 'glutes'], null), 'image/svg+xml');
    expect(document.querySelector('parsererror')).toBeNull();
    expect(document.documentElement.getAttribute('width')).toBe('1080');
    expect(document.documentElement.getAttribute('height')).toBe('1920');
    expect(document.querySelector('rect, image, foreignObject')).toBeNull();
    expect(document.querySelector('path[data-zone="legs"]')?.getAttribute('fill')).toBe('#ff6a00');
    expect(document.querySelector('path[data-zone="chest"]')?.getAttribute('fill')).toBe('#627181');
    expect(document.documentElement.textContent).not.toContain('DURACIÓN');
    expect(document.documentElement.textContent).toContain('PIERNAS');
  });

  it('escapa texto de usuario, omite notas privadas y muestra duración y volumen parcial con contexto', () => {
    const svg = buildShareSvg({ ...SHARE_PLAN, name: '<script>&"', filas: [shareRow({ observations: 'Dato privado', reps: null })] }, [], 75);
    const document = new DOMParser().parseFromString(svg, 'image/svg+xml');
    expect(document.querySelector('script, parsererror')).toBeNull();
    expect(document.documentElement.textContent).toContain('<script>&"');
    expect(svg).not.toContain('Dato privado');
    expect(document.documentElement.textContent).toContain('1 h 15 min');
    expect(document.documentElement.textContent).not.toContain('VOLUMEN TOTAL');
    expect(document.documentElement.textContent).toContain('Sentadilla');
    const partial = buildShareSvg({ ...SHARE_PLAN, filas: [shareRow(), shareRow({ reps: null })] }, [], null);
    expect(partial).toContain('VOLUMEN REGISTRADO');
  });
});

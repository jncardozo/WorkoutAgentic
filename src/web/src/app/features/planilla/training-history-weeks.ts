import { PlanillaConfirmadaVista } from '../../core/planilla-api';

export const HISTORY_TIME_ZONE = 'America/Argentina/Buenos_Aires';

export interface TrainingWeek {
  key: string;
  label: string;
  entries: PlanillaConfirmadaVista[];
}

const localDay = new Intl.DateTimeFormat('en', {
  timeZone: HISTORY_TIME_ZONE, year: 'numeric', month: '2-digit', day: '2-digit',
});
const weekRange = new Intl.DateTimeFormat('es-AR', {
  timeZone: 'UTC', day: 'numeric', month: 'long', year: 'numeric',
});

export function historyDateKey(value: string): string | null {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return null;
  const parts = localDay.formatToParts(date);
  const part = (type: Intl.DateTimeFormatPartTypes) => parts.find(item => item.type === type)!.value;
  return `${part('year')}-${part('month')}-${part('day')}`;
}

function weekOf(value: string): Omit<TrainingWeek, 'entries'> {
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return { key: 'unknown', label: 'Fecha no disponible' };
  const parts = localDay.formatToParts(date);
  const part = (type: Intl.DateTimeFormatPartTypes) => Number(parts.find(item => item.type === type)!.value);
  const monday = new Date(Date.UTC(part('year'), part('month') - 1, part('day')));
  monday.setUTCDate(monday.getUTCDate() - (monday.getUTCDay() + 6) % 7);
  const sunday = new Date(monday);
  sunday.setUTCDate(sunday.getUTCDate() + 6);
  return { key: monday.toISOString().slice(0, 10), label: `Semana del ${weekRange.formatRange(monday, sunday)}` };
}

export function groupTrainingWeeks(entries: PlanillaConfirmadaVista[]): TrainingWeek[] {
  const timestamp = (value: string) => {
    const time = Date.parse(value);
    return Number.isNaN(time) ? Number.NEGATIVE_INFINITY : time;
  };
  const ordered = [...entries].sort((a, b) => timestamp(b.confirmadaUtc) - timestamp(a.confirmadaUtc) || b.id - a.id);
  const weeks = new Map<string, TrainingWeek>();
  for (const entry of ordered) {
    const week = weekOf(entry.confirmadaUtc);
    const group = weeks.get(week.key) ?? { ...week, entries: [] };
    group.entries.push(entry);
    weeks.set(week.key, group);
  }
  return [...weeks.values()];
}

export function normalizeHistorySearch(value: string): string {
  return value.normalize('NFD').replace(/\p{M}/gu, '').toLocaleLowerCase('es-AR').trim();
}

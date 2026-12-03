import { FilaConfirmadaVista, PlanillaConfirmadaVista } from '../../core/planilla-api';

export const MUSCLE_ZONES = [
  { id: 'chest', label: 'Pecho' },
  { id: 'back', label: 'Espalda' },
  { id: 'shoulders', label: 'Hombros' },
  { id: 'arms', label: 'Brazos' },
  { id: 'core', label: 'Abdomen' },
  { id: 'glutes', label: 'Glúteos' },
  { id: 'legs', label: 'Piernas' },
  { id: 'calves', label: 'Pantorrillas' },
] as const;
export type MuscleZone = typeof MUSCLE_ZONES[number]['id'];

export interface ShareStats {
  sets: number;
  volume: number | null;
  partialVolume: boolean;
  maxLoad: number | null;
  maxExercise: string | null;
}

function hasExternalLoad(row: FilaConfirmadaVista): boolean {
  return (row.unidad === 'Kg' || row.unidad === null)
    && row.pesoKg !== null && Number.isFinite(row.pesoKg) && row.pesoKg >= 0;
}

/** Use the stored kg exactly once: never double dumbbells/sides or estimate body weight. */
export function getShareStats(rows: readonly FilaConfirmadaVista[]): ShareStats {
  const weighted = rows.filter(hasExternalLoad);
  const calculable = weighted.filter(row => row.reps !== null && Number.isFinite(row.reps) && row.reps > 0);
  const maxRow = weighted.reduce<FilaConfirmadaVista | null>((max, row) =>
    max === null || row.pesoKg! > max.pesoKg! ? row : max, null);
  return {
    sets: rows.length,
    volume: calculable.length ? calculable.reduce((sum, row) => sum + row.pesoKg! * row.reps!, 0) : null,
    partialVolume: calculable.length !== rows.length,
    maxLoad: maxRow?.pesoKg ?? null,
    maxExercise: maxRow?.ejercicioCanonical ?? null,
  };
}

export function parseDurationMinutes(value: string): number | null {
  if (!/^\d{1,4}$/.test(value.trim())) return null;
  const minutes = Number(value);
  return minutes > 0 && minutes <= 1440 ? minutes : null;
}

function xml(value: string): string {
  return Array.from(value).filter(character => character.charCodeAt(0) >= 32 || ['\t', '\n', '\r'].includes(character)).join('')
    .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;').replace(/'/g, '&apos;');
}

function shorten(value: string, length: number): string {
  const characters = Array.from(value.replace(/\s+/g, ' ').trim());
  return characters.length > length ? characters.slice(0, length - 1).join('') + '…' : characters.join('');
}

const number = (value: number) => new Intl.NumberFormat('es-AR', { maximumFractionDigits: 1 }).format(value);

/** Original schematic artwork, deliberately broad zones rather than an activation heatmap. */
function body(back: boolean, selected: readonly MuscleZone[]): string {
  const muscle = (zone: MuscleZone, path: string) => `<path data-zone="${zone}" fill="${selected.includes(zone) ? '#ff6a00' : '#627181'}" d="${path}"/>`;
  const pair = (zone: MuscleZone, path: string) => muscle(zone, path)
    + `<g transform="translate(200 0) scale(-1 1)">${muscle(zone, path)}</g>`;
  return `<g stroke="#17212c" stroke-width="2.5" stroke-linejoin="round">
    <path fill="#17212c" fill-opacity=".94" stroke="#b9c6d3" stroke-width="1.5" d="M100 7 C70 7 72 40 80 57 L82 71 C69 79 47 77 37 95 C29 112 28 137 24 159 L12 217 L6 248 Q5 264 15 265 L26 244 L29 222 L46 174 L53 146 L58 177 L53 218 L56 250 C48 280 51 314 60 342 L64 367 C59 395 67 427 69 450 L62 475 Q62 484 88 482 L93 463 L91 427 L96 386 L95 347 L100 292 L105 347 L104 386 L109 427 L107 463 L112 482 Q138 484 138 475 L131 450 C133 427 141 395 136 367 L140 342 C149 314 152 280 144 250 L147 218 L142 177 L147 146 L154 174 L171 222 L174 244 L185 265 Q195 264 194 248 L188 217 L176 159 C172 137 171 112 163 95 C153 77 131 79 118 71 L120 57 C128 40 130 7 100 7 Z"/>
    ${pair('shoulders', 'M58 86 Q38 88 35 119 L52 122 Q55 102 72 98 Z')}
    ${pair('arms', back
      ? 'M34 126 L49 128 L43 163 L29 185 L26 173 Z M26 188 L36 180 L25 222 L15 242 L15 221 Z'
      : 'M35 126 L50 128 L44 160 Q38 177 30 176 L28 163 Z M28 184 L38 178 L26 222 L16 242 L16 221 Z')}
    ${back ? pair('back', 'M78 79 L98 75 L98 155 L88 182 L64 164 L56 115 Z M66 173 L88 190 L98 167 L98 224 L60 217 Z')
      : pair('chest', 'M75 101 Q93 96 98 108 L98 145 Q76 157 57 137 L57 117 Z')
        + pair('core', 'M79 157 L97 155 L97 180 L80 181 Z M79 186 L97 186 L97 208 L80 208 Z M80 214 L97 214 L97 241 L88 250 Z M61 151 L73 159 L74 212 L61 200 Z M62 208 L75 224 L83 251 L61 237 Z')}
    ${back ? pair('glutes', 'M61 228 Q80 220 98 235 L98 272 Q75 288 58 269 Z') : ''}
    ${pair('legs', back
      ? 'M58 281 Q78 291 95 282 L90 333 L81 363 L68 354 Q54 312 58 281 Z'
      : 'M59 252 L79 261 L94 255 L91 310 L84 350 L74 363 Q56 325 59 252 Z')}
    ${pair('calves', back
      ? 'M70 372 Q80 368 89 376 L87 410 L78 448 L73 437 Q64 400 70 372 Z'
      : 'M69 377 L78 374 L83 391 L77 443 L72 435 Z')}
  </g>`;
}

/** Fully self-contained SVG: no external fonts, images, background rectangle or private notes. */
export function buildShareSvg(plan: PlanillaConfirmadaVista, zones: readonly MuscleZone[], minutes: number | null): string {
  const stats = getShareStats(plan.filas);
  const metrics: { label: string; value: string; note?: string }[] = [
    { label: 'SERIES REALIZADAS', value: number(stats.sets) },
  ];
  if (stats.volume !== null) metrics.push({ label: stats.partialVolume ? 'VOLUMEN REGISTRADO' : 'VOLUMEN TOTAL', value: `${number(stats.volume)} kg·reps` });
  if (stats.maxLoad !== null) metrics.push({ label: 'CARGA MÁXIMA', value: `${number(stats.maxLoad)} kg`, note: stats.maxExercise ?? undefined });
  if (minutes !== null) metrics.push({ label: 'DURACIÓN', value: minutes >= 60 ? `${Math.floor(minutes / 60)} h${minutes % 60 ? ` ${minutes % 60} min` : ''}` : `${minutes} min` });
  const date = new Date(plan.confirmadaUtc);
  const confirmation = Number.isNaN(date.getTime()) ? 'ENTRENAMIENTO CONFIRMADO'
    : `CONFIRMADO EL ${new Intl.DateTimeFormat('es-AR', { day: '2-digit', month: '2-digit', year: 'numeric' }).format(date)}`;
  const selectedLabels = MUSCLE_ZONES.filter(zone => zones.includes(zone.id)).map(zone => zone.label.toUpperCase());
  const zoneLines = [selectedLabels.slice(0, 4).join(' · '), selectedLabels.slice(4).join(' · ')].filter(Boolean);
  return `<svg xmlns="http://www.w3.org/2000/svg" width="1080" height="1920" viewBox="0 0 1080 1920">
    <g font-family="Arial, Helvetica, sans-serif" fill="#ffffff" stroke="#080c10" stroke-width="4" paint-order="stroke" stroke-linejoin="round">
      <g transform="translate(82 116)" fill="none" stroke="#ff6a00" stroke-linecap="round">
        <path stroke-width="6" d="M0 30 H98 M10 20 V40 M22 10 V50 M76 10 V50 M88 20 V40 M37 21 V39 M49 6 V54 M61 18 V42"/>
      </g>
      <text x="206" y="146" font-size="32" font-weight="800" letter-spacing="2">WORKOUT <tspan fill="#ff6a00">AGENTIC</tspan></text>
      <text x="82" y="232" font-size="20" letter-spacing="3" fill="#d7e0e8">${xml(confirmation)}</text>
      <text x="82" y="300" font-size="48" font-weight="800">${xml(shorten(plan.name || 'Entrenamiento completado', 32))}</text>
      <path d="M82 338 H998" stroke="#ff6a00" stroke-width="3"/>
      ${metrics.map((metric, index) => {
        const x = 82 + index % 2 * 480;
        const y = 398 + Math.floor(index / 2) * 142;
        return `<text x="${x}" y="${y}" font-size="19" letter-spacing="1.5" fill="#d7e0e8">${metric.label}</text>
          <text x="${x}" y="${y + 54}" font-size="${metric.value.length > 16 ? 30 : 40}" font-weight="800">${xml(metric.value)}</text>
          ${metric.note ? `<text x="${x}" y="${y + 84}" font-size="18" fill="#d7e0e8">${xml(shorten(metric.note, 39))}</text>` : ''}`;
      }).join('')}
      <g transform="translate(168 756) scale(1.45)">${body(false, zones)}</g>
      <g transform="translate(622 756) scale(1.45)">${body(true, zones)}</g>
      <text x="313" y="1505" text-anchor="middle" font-size="18" letter-spacing="4" fill="#d7e0e8">FRENTE</text>
      <text x="767" y="1505" text-anchor="middle" font-size="18" letter-spacing="4" fill="#d7e0e8">ESPALDA</text>
      ${zoneLines.length ? `<text x="540" y="1585" text-anchor="middle" font-size="18" letter-spacing="3" fill="#d7e0e8">GRUPOS TRABAJADOS</text>
        ${zoneLines.map((line, i) => `<text x="540" y="${1631 + i * 40}" text-anchor="middle" font-size="24" font-weight="700" fill="#ff8d3b">${xml(line)}</text>`).join('')}` : ''}
      <path d="M450 1740 H630" stroke="#ff6a00" stroke-width="3"/>
      <text x="540" y="1790" text-anchor="middle" font-size="22" font-weight="700" letter-spacing="2">CADA SERIE CUENTA.</text>
      <text x="540" y="1830" text-anchor="middle" font-size="19" fill="#d7e0e8">WORKOUT AGENTIC</text>
    </g>
  </svg>`;
}

export async function renderSharePng(svg: string): Promise<Blob> {
  const url = URL.createObjectURL(new Blob([svg], { type: 'image/svg+xml;charset=utf-8' }));
  try {
    const image = new Image();
    await new Promise<void>((resolve, reject) => {
      image.onload = () => resolve();
      image.onerror = () => reject(new Error('No pudimos preparar la ilustración.'));
      image.src = url;
    });
    const canvas = document.createElement('canvas');
    canvas.width = 1080;
    canvas.height = 1920;
    const context = canvas.getContext('2d');
    if (!context) throw new Error('No pudimos crear la imagen en este navegador.');
    context.drawImage(image, 0, 0);
    return await new Promise<Blob>((resolve, reject) => canvas.toBlob(blob =>
      blob ? resolve(blob) : reject(new Error('No pudimos generar el PNG.')), 'image/png'));
  } finally {
    URL.revokeObjectURL(url);
  }
}

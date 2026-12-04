import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

// ─── DTOs del contrato (workoutagentic api, en camelCase por JSON) ────────────
// Espejan los records de Features/PlanillaApi del backend. Los faltantes reales
// viajan como null (regla madre del dominio: nunca inventar datos).

export interface AlumnoVista {
  id: number;
  nombre: string;
}

export interface AclaracionVista {
  campo: string;
  reintento: number;
}

export interface FilaParcialVista {
  id: number;
  ejercicioId: number | null;
  ejercicioCanonico: string | null;
  ejercicioCrudo: string | null;
  descripcionPendiente: boolean;
  nroSerie: number;
  reps: number | null;
  pesoKg: number | null;
  unidad: string | null;
  tiempoSeg: number | null;
  comments?: string | null;
  observations?: string | null;
  isOneRepMax?: boolean;
  pendienteAclaracion: boolean;
  creadoUtc: string;
}

export interface SesionActualVista {
  id: number;
  estado: string;
  ejercicioActivoId: number | null;
  ejercicioActivoNombre: string | null;
  ordenSerieSiguiente: number;
  aclaracion: AclaracionVista | null;
  ultimaActividadUtc: string;
  resumeRequired?: boolean;
  inactivityExpiresUtc?: string | null;
  filas: FilaParcialVista[];
}

export interface RespuestaSesionActual {
  alumno: AlumnoVista;
  sesion: SesionActualVista | null;
}

/** Captura por texto (ADR-0009): sesión refrescada + respuesta del bot para el banner. */
export interface RespuestaCapturaTexto {
  respuesta: RespuestaSesionActual;
  mensajeAlumno: string;
  preserveDraft?: boolean;
}

export interface ComandoNuevaFila {
  alumnoId: number;
  ejercicioId: number | null;
  ejercicioNombre: string;
  nroSerie: number;
  reps: number | null;
  pesoKg: number | null;
  unidad: string | null;
  tiempoSeg: number | null;
  comments?: string | null;
  observations?: string | null;
  isOneRepMax?: boolean;
}

/** Edición = reemplazo completo de los campos (ADR-0007 S2). */
export interface ComandoEdicionFila {
  ejercicioId: number | null;
  ejercicioCrudo: string | null;
  nroSerie: number;
  reps: number | null;
  pesoKg: number | null;
  unidad: string | null;
  tiempoSeg: number | null;
  comments?: string | null;
  observations?: string | null;
  isOneRepMax?: boolean;
}

export interface BulkRowEdit {
  id: number;
  original: ComandoEdicionFila;
  values: ComandoEdicionFila;
}

export interface ComandoConfirmar {
  alumnoId: number;
  acceptIncomplete?: boolean;
}

export interface FilaConfirmadaVista {
  orden: number;
  ejercicioCanonical: string;
  nroSerie: number;
  reps: number | null;
  pesoKg: number | null;
  unidad: string | null;
  tiempoSeg: number | null;
  comments?: string | null;
  observations?: string | null;
  isOneRepMax?: boolean;
  incompleta: boolean;
}

export interface PlanillaConfirmadaVista {
  id: number;
  alumnoId: number;
  sesionId: number;
  confirmadaUtc: string;
  filas: FilaConfirmadaVista[];
  name?: string | null;
  oneRepMaxProgress?: OneRepMaxProgressView[];
}

export interface OneRepMaxProgressView {
  exercise: string;
  sessionMaxKg: number | null;
  referenceKg: number | null;
  referenceConfirmedUtc: string | null;
  referencePlanillaId: number | null;
  referenceRowOrder: number | null;
  percentage: number | null;
  description: string;
}

export interface WeeklyExerciseView { name: string; muscleGroup: string | null; rows: FilaConfirmadaVista[] }
export interface WeeklyTrainingView { id: number; name: string; confirmedUtc: string; exercises: WeeklyExerciseView[] }
export interface WeeklyReportView { weekStart: string; weekEnd: string; trainings: WeeklyTrainingView[] }

export type FormatoPlanillaExportable = 'excel' | 'pdf';

export interface RespuestaEnviarPlanillaCorreo {
  mensaje: string;
}

// ─── Fallas HTTP (ProblemDetails del borde) ──────────────────────────────────

export interface FallaApi {
  estadoHttp: number;
  titulo: string;
  detalle: string | null;
}

/** Convierte cualquier error HTTP a FallaApi (título/detalle del ProblemDetails). */
export function fallaDe(error: unknown): FallaApi {
  if (error instanceof HttpErrorResponse) {
    const problema = (error.error ?? null) as { title?: unknown; detail?: unknown } | null;
    const tituloDelProblema = typeof problema?.title === 'string' && problema.title.length
      ? problema.title
      : null;
    const detalleDelProblema = typeof problema?.detail === 'string' && problema.detail.length
      ? problema.detail
      : null;

    const titulo = tituloDelProblema
      ?? (error.status === 0 ? 'Sin conexión con el servidor' : `Error ${error.status}`);

    return { estadoHttp: error.status, titulo, detalle: detalleDelProblema };
  }

  return { estadoHttp: 0, titulo: 'Error inesperado', detalle: null };
}

// ─── Servicio ────────────────────────────────────────────────────────────────

/**
 * CRUD de parciales + confirmación de la planilla (PlanillaApi del backend).
 * Devuelve la sesión refrescada en cada mutación (la cuadrícula se repinta con
 * una sola respuesta) y el snapshot congelado al confirmar (ADR-0007).
 */
@Injectable({ providedIn: 'root' })
export class PlanillaApi {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/planillas';
  private readonly baseUrlCaptura = '/api/capturas';

  sesionActual(alumnoId: number): Observable<RespuestaSesionActual> {
    return this.http.get<RespuestaSesionActual>(`${this.baseUrl}/sesion-actual/${alumnoId}`);
  }

  historial(alumnoId: number): Observable<PlanillaConfirmadaVista[]> {
    return this.http.get<PlanillaConfirmadaVista[]>(`${this.baseUrl}/historial/${alumnoId}`);
  }

  renameTraining(planillaId: number, name: string | null): Observable<PlanillaConfirmadaVista> {
    return this.http.put<PlanillaConfirmadaVista>(`${this.baseUrl}/confirmadas/${planillaId}/nombre`, { name });
  }

  deleteTraining(planillaId: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/confirmadas/${planillaId}`);
  }

  weeklyReport(studentId: number, weekStart: string): Observable<WeeklyReportView> {
    return this.http.get<WeeklyReportView>(`${this.baseUrl}/semanal/${studentId}/${weekStart}`);
  }

  downloadWeeklyReport(studentId: number, weekStart: string): Observable<Blob> {
    return this.http.get(`${this.baseUrl}/semanal/${studentId}/${weekStart}/pdf`, { responseType: 'blob' });
  }

  emailWeeklyReport(studentId: number, weekStart: string, correo: string): Observable<RespuestaEnviarPlanillaCorreo> {
    return this.http.post<RespuestaEnviarPlanillaCorreo>(`${this.baseUrl}/semanal/${studentId}/${weekStart}/correo`, { correo });
  }

  saveExerciseGroup(studentId: number, exercise: string, muscleGroup: string | null): Observable<{ exercise: string; muscleGroup: string | null }> {
    return this.http.put<{ exercise: string; muscleGroup: string | null }>(`${this.baseUrl}/grupos-musculares/${studentId}`, { exercise, muscleGroup });
  }

  /** Texto escrito o reconocido por voz en el navegador. */
  capturarTexto(alumnoId: number, texto: string): Observable<RespuestaCapturaTexto> {
    return this.http.post<RespuestaCapturaTexto>(
      `${this.baseUrlCaptura}/${alumnoId}/texto`,
      { texto },
    );
  }

  agregarFila(comando: ComandoNuevaFila): Observable<RespuestaSesionActual> {
    return this.http.post<RespuestaSesionActual>(`${this.baseUrl}/filas`, comando);
  }

  editarFila(filaId: number, comando: ComandoEdicionFila): Observable<RespuestaSesionActual> {
    return this.http.put<RespuestaSesionActual>(`${this.baseUrl}/filas/${filaId}`, comando);
  }

  bulkEdit(alumnoId: number, sessionId: number, rows: BulkRowEdit[]): Observable<RespuestaSesionActual> {
    return this.http.put<RespuestaSesionActual>(
      `${this.baseUrl}/sesion-actual/${alumnoId}/filas`, { sessionId, rows },
    );
  }

  eliminarFila(filaId: number): Observable<RespuestaSesionActual> {
    return this.http.delete<RespuestaSesionActual>(`${this.baseUrl}/filas/${filaId}`);
  }

  eliminarTodasLasFilas(alumnoId: number): Observable<RespuestaSesionActual> {
    return this.http.delete<RespuestaSesionActual>(`${this.baseUrl}/sesion-actual/${alumnoId}/filas`);
  }

  confirmar(alumnoId: number, acceptIncomplete = false): Observable<PlanillaConfirmadaVista> {
    const comando: ComandoConfirmar = acceptIncomplete ? { alumnoId, acceptIncomplete: true } : { alumnoId };
    return this.http.post<PlanillaConfirmadaVista>(`${this.baseUrl}/confirmar`, comando);
  }

  descargarPlanilla(
    planillaId: number,
    alumnoId: number,
    formato: FormatoPlanillaExportable,
  ): Observable<Blob> {
    return this.http.get(
      `${this.baseUrl}/confirmadas/${planillaId}/${formato}?alumnoId=${alumnoId}`,
      { responseType: 'blob' },
    );
  }

  emailConfigurationStatus(): Observable<{ configured: boolean }> {
    return this.http.get<{ configured: boolean }>(`${this.baseUrl}/correo/estado`);
  }

  enviarPlanillaPorCorreo(
    planillaId: number,
    comando: { alumnoId: number; correo: string; formato: FormatoPlanillaExportable },
  ): Observable<RespuestaEnviarPlanillaCorreo> {
    return this.http.post<RespuestaEnviarPlanillaCorreo>(
      `${this.baseUrl}/confirmadas/${planillaId}/correo`,
      comando,
    );
  }
}

import { ComponentFixture, TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { of, Subject } from 'rxjs';
import { vi } from 'vitest';

import {
  FilaParcialVista,
  PlanillaApi,
  PlanillaConfirmadaVista,
  RespuestaCapturaTexto,
  RespuestaSesionActual,
  SesionActualVista,
} from '../../core/planilla-api';
import { DictadoVoz, FABRICA_RECONOCEDOR } from './dictado-voz';
import { PlanillaPage } from './planilla-page';
import { BackExit } from '../../core/back-exit';

const CATALOGO = [
  { id: 11, nombreCanonico: 'Press banca', grupoMuscular: 'Pecho', usaPeso: true, usaTiempo: false },
  { id: 22, nombreCanonico: 'Plancha', grupoMuscular: 'Core', usaPeso: false, usaTiempo: true },
  { id: 33, nombreCanonico: 'Dominadas', grupoMuscular: 'Espalda', usaPeso: false, usaTiempo: false },
];

function fila(sobre: Partial<FilaParcialVista> = {}): FilaParcialVista {
  return {
    id: 5,
    ejercicioId: 11,
    ejercicioCanonico: 'Press banca',
    ejercicioCrudo: null,
    descripcionPendiente: false,
    nroSerie: 1,
    reps: 8,
    pesoKg: 45,
    unidad: 'Kg',
    tiempoSeg: null,
    pendienteAclaracion: false,
    creadoUtc: '2026-10-21T15:00:00Z',
    ...sobre,
  };
}

function sesion(sobre: Partial<SesionActualVista> = {}): SesionActualVista {
  return {
    id: 3,
    estado: 'EnCurso',
    ejercicioActivoId: null,
    ejercicioActivoNombre: null,
    ordenSerieSiguiente: 2,
    aclaracion: null,
    ultimaActividadUtc: '2026-10-21T15:00:00Z',
    filas: [fila()],
    ...sobre,
  };
}

function respuesta(sesionActual: SesionActualVista | null): RespuestaSesionActual {
  return {
    alumno: { id: 1, nombre: 'Lucía Elliott' },
    sesion: sesionActual,
  };
}

const PLANILLA_CONFIRMADA: PlanillaConfirmadaVista = {
  id: 9,
  alumnoId: 1,
  sesionId: 3,
  confirmadaUtc: '2026-10-21T16:00:00Z',
  filas: [
    {
      orden: 1,
      ejercicioCanonical: 'Press banca',
      nroSerie: 1,
      reps: 8,
      pesoKg: 45,
      unidad: 'Kg',
      tiempoSeg: null,
      incompleta: false,
    },
    {
      orden: 2,
      ejercicioCanonical: 'hice quedadas',
      nroSerie: 2,
      reps: null,
      pesoKg: null,
      unidad: null,
      tiempoSeg: null,
      incompleta: true,
    },
  ],
};

interface StubPlanilla {
  sesionActual: ReturnType<typeof vi.fn>;
  historial: ReturnType<typeof vi.fn>;
  catalogo: ReturnType<typeof vi.fn>;
  capturarTexto: ReturnType<typeof vi.fn>;
  agregarFila: ReturnType<typeof vi.fn>;
  editarFila: ReturnType<typeof vi.fn>;
  bulkEdit: ReturnType<typeof vi.fn>;
  eliminarFila: ReturnType<typeof vi.fn>;
  confirmar: ReturnType<typeof vi.fn>;
  enviarPlanillaPorCorreo: ReturnType<typeof vi.fn>;
  emailConfigurationStatus: ReturnType<typeof vi.fn>;
}

const RESPUESTA_CAPTURA: RespuestaCapturaTexto = {
  respuesta: respuesta(sesion()),
  mensajeAlumno: 'Serie 1 de Press banca anotada: 8 reps con 45 kg. "terminé" cuando cierres.',
};

function stubPlanilla(
  respuestaInicial: RespuestaSesionActual,
  sobres: Partial<StubPlanilla> = {},
): StubPlanilla {
  return {
    sesionActual: vi.fn(() => of(respuestaInicial)),
    historial: vi.fn(() => of([])),
    catalogo: vi.fn(() => of(CATALOGO)),
    capturarTexto: vi.fn(() => of(RESPUESTA_CAPTURA)),
    agregarFila: vi.fn(() => of(respuestaInicial)),
    editarFila: vi.fn(() => of(respuestaInicial)),
    bulkEdit: vi.fn(() => of(respuestaInicial)),
    eliminarFila: vi.fn(() => of(respuestaInicial)),
    confirmar: vi.fn(() => of(PLANILLA_CONFIRMADA)),
    enviarPlanillaPorCorreo: vi.fn(() => of({ mensaje: 'Planilla enviada.' })),
    emailConfigurationStatus: vi.fn(() => of({ configured: true })),
    ...sobres,
  };
}

/**
 * Monta la página. `dictado` (cuando va) reemplaza el servicio real por un
 * falso con el mismo shape; sin él, la fábrica nula deja el voto sin soporte
 * (jsdom no tiene Web Speech API), igual que un Firefox.
 */
async function montar(
  stub: StubPlanilla,
  dictado: object | null = null,
): Promise<ComponentFixture<PlanillaPage>> {
  TestBed.configureTestingModule({
    imports: [PlanillaPage],
    providers: [
      provideRouter([]),
      { provide: PlanillaApi, useValue: stub },
      { provide: FABRICA_RECONOCEDOR, useValue: () => null },
      ...(dictado ? [{ provide: DictadoVoz, useValue: dictado }] : []),
    ],
  });
  const fixture = TestBed.createComponent(PlanillaPage);
  fixture.componentRef.setInput('alumnoId', 1);
  await fixture.whenStable();
  fixture.detectChanges();
  return fixture;
}

function texto(fixture: ComponentFixture<PlanillaPage>): string {
  return (fixture.nativeElement as HTMLElement).textContent ?? '';
}

function boton(fixture: ComponentFixture<PlanillaPage>, buscado: string): HTMLButtonElement {
  const encontrado = [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')].find(
    (botonActual) => (botonActual.textContent ?? '').includes(buscado),
  );
  if (!encontrado) {
    throw new Error(`No está el botón: ${buscado}`);
  }
  return encontrado;
}

function escribir(fixture: ComponentFixture<PlanillaPage>, selector: string, valor: string): void {
  const entrada = (fixture.nativeElement as HTMLElement).querySelector(selector) as HTMLInputElement;
  entrada.value = valor;
  entrada.dispatchEvent(new Event('input'));
}

describe('PlanillaPage', () => {
  it('conserva el campo y el foco al pasar de escribir a revisar, sin enviar automáticamente', async () => {
    const dictado = {
      soportado: true, escuchando: signal(false), remainingSeconds: signal(60),
      parcial: signal(''), fallo: signal(null), escuchar: vi.fn(), detener: vi.fn(), cancelar: vi.fn(),
    };
    const stub = stubPlanilla(respuesta(sesion()));
    const fixture = await montar(stub, dictado);
    const root = fixture.nativeElement as HTMLElement;
    const input = root.querySelector<HTMLTextAreaElement>('.entrada-captura')!;
    const submit = root.querySelector<HTMLElement>('.acciones-captura')!;
    document.body.appendChild(root);
    try {
      expect(submit.hidden).toBe(true);
      expect(boton(fixture, 'Dictar ejercicio').disabled).toBe(false);
      input.focus();
      escribir(fixture, '.entrada-captura', 'Press de banca 3 series de 10 con 20 kg');
      await fixture.whenStable();
      expect(root.querySelector('.entrada-captura')).toBe(input);
      expect(document.activeElement).toBe(input);
      expect(submit.hidden).toBe(false);
      expect(texto(fixture)).toContain('Revisá tu dictado');
      expect(boton(fixture, 'Volver a dictar').disabled).toBe(false);
      expect(stub.capturarTexto).not.toHaveBeenCalled();
      boton(fixture, 'Borrar texto').click();
      await fixture.whenStable();
      expect(root.querySelector('.entrada-captura')).toBe(input);
      expect(input.value).toBe('');
      expect(submit.hidden).toBe(true);
      expect(stub.capturarTexto).not.toHaveBeenCalled();
    } finally {
      root.remove();
    }
  });

  it('muestra prono y supino en bloques separados con numeración propia', async () => {
    const supinated = 'Jalón al pecho con agarre supino';
    const pronated = 'Jalón al pecho con agarre prono';
    const rows = [
      ...[1, 2, 3, 4].map(n => fila({ id: n, nroSerie: n, ejercicioId: null, ejercicioCanonico: supinated, ejercicioCrudo: supinated })),
      ...[1, 2].map(n => fila({ id: n + 4, nroSerie: n, ejercicioId: null, ejercicioCanonico: pronated, ejercicioCrudo: pronated })),
    ];
    const fixture = await montar(stubPlanilla(respuesta(sesion({ filas: rows }))));
    const cards = [...fixture.nativeElement.querySelectorAll('.exercise-card')] as HTMLElement[];
    expect(cards).toHaveLength(2);
    expect(cards.map(card => card.querySelector('h3')?.textContent?.trim())).toEqual([supinated, pronated]);
    expect(cards.map(card => card.querySelectorAll('tbody tr').length)).toEqual([4, 2]);
    expect(fixture.componentInstance.exerciseGroups().map(group => group.rows.map(row => row.nroSerie)))
      .toEqual([[1, 2, 3, 4], [1, 2]]);
  });

  it('avisa antes de dictar y retoma con seguir sin enviar ni perder el borrador', async () => {
    const paused = sesion({ resumeRequired: true, inactivityExpiresUtc: new Date(Date.now() - 1000).toISOString() });
    const pending = new Subject<RespuestaCapturaTexto>();
    const stub = stubPlanilla(respuesta(paused), { capturarTexto: vi.fn(() => pending) });
    const fixture = await montar(stub);
    const page = fixture.componentInstance;
    const listen = vi.spyOn(page.dictado, 'escuchar');
    page.borradorCaptura.set('Prensa 3 series de 8 con 50 kg');
    await fixture.whenStable();
    expect(texto(fixture)).toContain('Tu sesión está pausada por inactividad');
    const modal = fixture.nativeElement.querySelector('#capture-session-paused') as HTMLDialogElement;
    expect(modal.open).toBe(true);
    expect(modal.querySelector('.cancel')).toBeNull();
    const escape = new Event('cancel', { cancelable: true });
    modal.dispatchEvent(escape);
    expect(escape.defaultPrevented).toBe(true);
    expect(page.pauseDialogOpen()).toBe(true);
    expect(boton(fixture, 'Agregar a la planilla').disabled).toBe(true);
    expect(fixture.nativeElement.querySelector('textarea').readOnly).toBe(true);
    page.alternarDictado(); page.enviarCaptura();
    expect(listen).not.toHaveBeenCalled();
    expect(stub.capturarTexto).not.toHaveBeenCalled();
    boton(fixture, 'Retomar sesión').click(); page.resumeCapture();
    expect(stub.capturarTexto).toHaveBeenCalledExactlyOnceWith(1, 'seguir');
    await fixture.whenStable();
    expect(modal.open).toBe(true);
    expect(boton(fixture, 'Retomando sesión').disabled).toBe(true);
    pending.next({ respuesta: respuesta(sesion({ estado: 'EsperandoAclaracion', resumeRequired: false,
      inactivityExpiresUtc: new Date(Date.now() + 7200000).toISOString(), aclaracion: { campo: 'ejercicio', reintento: 0 } })), mensajeAlumno: 'Seguimos, queda pendiente aclarar el ejercicio.' });
    pending.complete(); await fixture.whenStable();
    expect(page.capturePaused()).toBe(false);
    expect(modal.open).toBe(false);
    expect(page.borradorCaptura()).toBe('Prensa 3 series de 8 con 50 kg');
    expect(page.sesionViva()?.aclaracion?.campo).toBe('ejercicio');
    expect(page.ultimoMensajeBot()).toContain('pendiente');
    expect(boton(fixture, 'Agregar a la planilla').disabled).toBe(false);
  });

  it('la pausa se detecta sin enviar nada y detiene el dictado conservando texto', async () => {
    const fixture = await montar(stubPlanilla(respuesta(sesion())));
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'Date'] });
    try {
      const page = fixture.componentInstance;
      page.sesion.set(respuesta(sesion({ resumeRequired: false, inactivityExpiresUtc: new Date(Date.now() + 1000).toISOString() })));
      fixture.detectChanges();
      const stop = vi.spyOn(page.dictado, 'detener');
      page.dictado.escuchando.set(true); page.borradorCaptura.set('Texto ya reconocido');
      vi.advanceTimersByTime(1001); fixture.detectChanges();
      expect(page.capturePaused()).toBe(true);
      expect(stop).toHaveBeenCalled();
      expect(page.borradorCaptura()).toBe('Texto ya reconocido');
      expect(texto(fixture)).toContain('Retomar sesión');
    } finally { fixture.destroy(); vi.useRealTimers(); }
  });

  it('comprueba la sesión al volver a la app y conserva los borradores del editor', async () => {
    const stub = stubPlanilla(respuesta(sesion())); const fixture = await montar(stub);
    const page = fixture.componentInstance;
    page.abrirEdicion(page.filas()[0]);
    page.borradorCaptura.set('Mi entrenamiento pendiente'); page.actualizarBorradorEdicion('peso', '65');
    await fixture.whenStable();
    const rows = page.sesion();
    const pending = new Subject<RespuestaSesionActual>(); stub.sesionActual.mockReturnValueOnce(pending);
    window.dispatchEvent(new Event('focus'));
    expect(page.checkingCapture()).toBe(true);
    page.enviarCaptura(); expect(stub.capturarTexto).not.toHaveBeenCalled();
    pending.next(respuesta(sesion({ estado: 'Expirada', resumeRequired: true, filas: [] }))); pending.complete();
    await fixture.whenStable();
    expect(page.capturePaused()).toBe(true);
    expect(page.sesion()).toBe(rows);
    expect(page.borradorEdicion()?.peso).toBe('65');
    expect(page.borradorCaptura()).toBe('Mi entrenamiento pendiente');
    // El modal debe permitir retomar aun con un borrador de fila abierto.
    expect(boton(fixture, 'Retomar sesión').disabled).toBe(false);
    boton(fixture, 'Retomar sesión').click(); await fixture.whenStable();
    expect(page.pauseDialogOpen()).toBe(false);
    expect(page.borradorEdicion()?.peso).toBe('65');
    expect(page.borradorCaptura()).toBe('Mi entrenamiento pendiente');
    expect(stub.editarFila).not.toHaveBeenCalled();
  });

  it('permite reintentar la comprobación sin habilitar captura si falla la conexión', async () => {
    const stub = stubPlanilla(respuesta(sesion())); const fixture = await montar(stub);
    const page = fixture.componentInstance;
    const pending = new Subject<RespuestaSesionActual>(); stub.sesionActual.mockReturnValueOnce(pending);
    document.dispatchEvent(new Event('visibilitychange'));
    pending.error(new HttpErrorResponse({ status: 0 })); await fixture.whenStable();
    expect(texto(fixture)).toContain('No pudimos comprobar la sesión');
    expect(boton(fixture, 'Agregar a la planilla').disabled).toBe(true);
    boton(fixture, 'Volver a comprobar').click(); await fixture.whenStable();
    expect(page.captureCheckError()).toBeNull();
    expect(boton(fixture, 'Agregar a la planilla').disabled).toBe(false);
  });

  it('un fallo al retomar conserva la sesión pausada, el texto y la opción de reintentar', async () => {
    const pending = new Subject<RespuestaCapturaTexto>();
    const stub = stubPlanilla(respuesta(sesion({ estado: 'Expirada' })), { capturarTexto: vi.fn(() => pending) });
    const fixture = await montar(stub); const page = fixture.componentInstance;
    page.borradorCaptura.set('Texto pendiente'); page.resumeCapture();
    pending.error(new HttpErrorResponse({ status: 503, error: { title: 'Intentá nuevamente.' } })); await fixture.whenStable();
    expect(page.capturePaused()).toBe(true);
    expect(page.borradorCaptura()).toBe('Texto pendiente');
    expect(texto(fixture)).toContain('Intentá nuevamente.');
    expect(boton(fixture, 'Retomar sesión').disabled).toBe(false);
  });
  it('al agotar la cuota conserva el dictado y las series sin aplicar ni confirmar cambios', async () => {
    const pending = new Subject<RespuestaCapturaTexto>();
    const stub = stubPlanilla(respuesta(sesion()), { capturarTexto: vi.fn(() => pending) });
    const fixture = await montar(stub); const page = fixture.componentInstance;
    const previous = page.sesion();
    page.borradorCaptura.set('Prensa 3 series de 10 con 50 kilos');
    page.enviarCaptura();
    pending.error(new HttpErrorResponse({ status: 429,
      error: { title: 'Se alcanzó el límite diario de interpretación.' } }));
    await fixture.whenStable();
    expect(page.borradorCaptura()).toBe('Prensa 3 series de 10 con 50 kilos');
    expect(page.sesion()).toBe(previous);
    expect(page.capturaEnCurso()).toBe(false);
    expect(texto(fixture)).toContain('Se alcanzó el límite diario');
    expect(stub.confirmar).not.toHaveBeenCalled();
  });

  it('si la pausa se detecta en la respuesta de captura no borra el texto enviado', async () => {
    const capture = { respuesta: respuesta(sesion({ estado: 'Expirada', resumeRequired: true })), mensajeAlumno: 'Carga pausada, escribí seguir.' };
    const stub = stubPlanilla(respuesta(sesion()), { capturarTexto: vi.fn(() => of(capture)) });
    const fixture = await montar(stub); const page = fixture.componentInstance;
    page.borradorCaptura.set('Prensa 8 con 50'); page.enviarCaptura(); await fixture.whenStable();
    expect(page.borradorCaptura()).toBe('Prensa 8 con 50');
    expect(texto(fixture)).toContain('Retomar sesión');
  });

  it('conserva el dictado completo y permite reenviarlo cuando falla la interpretación', async () => {
    const dictated = 'jalón al pecho con agarre supino cuatro series primera serie aproximación 12 repeticiones con 75 kg estimación y es repeticiones con 90 kg tercera serie efectiva 10 repeticiones con 110 kg cuarta serie efectiva bendiciones con 115 kg observaciones utilicé otra máquina para completar el ejercicio';
    const pending = new Subject<RespuestaCapturaTexto>();
    const stub = stubPlanilla(respuesta(sesion()), { capturarTexto: vi.fn(() => pending) });
    const fixture = await montar(stub); const page = fixture.componentInstance;
    const previous = page.sesion();
    page.borradorCaptura.set(dictated); page.enviarCaptura();
    pending.error(new HttpErrorResponse({ status: 503, error: {
      title: 'No pudimos interpretar la captura', code: 'capture_analysis_unavailable',
    } }));
    await fixture.whenStable();
    expect(page.borradorCaptura()).toBe(dictated);
    expect(page.sesion()).toBe(previous);
    expect(page.capturaEnCurso()).toBe(false);
    expect(boton(fixture, 'Agregar a la planilla').disabled).toBe(false);
    stub.capturarTexto.mockReturnValueOnce(of(RESPUESTA_CAPTURA));
    boton(fixture, 'Agregar a la planilla').click();
    expect(stub.capturarTexto).toHaveBeenLastCalledWith(1, dictated);
  });

  it('exige retomar explícitamente aunque otra comprobación ya vea una sesión activa', async () => {
    const stub = stubPlanilla(respuesta(sesion({ resumeRequired: true })));
    const fixture = await montar(stub); const page = fixture.componentInstance;
    stub.sesionActual.mockReturnValueOnce(of(respuesta(sesion({ resumeRequired: false }))));
    page.refreshCaptureAvailability(); await fixture.whenStable();
    expect(page.capturePaused()).toBe(false);
    expect(page.pauseDialogOpen()).toBe(true);
    expect(boton(fixture, 'Agregar a la planilla').disabled).toBe(true);
    boton(fixture, 'Retomar sesión').click(); await fixture.whenStable();
    expect(page.pauseDialogOpen()).toBe(false);
    expect(stub.capturarTexto).toHaveBeenCalledExactlyOnceWith(1, 'seguir');
  });

  it('una aclaración de datos ambiguos conserva el texto para corregirlo sin crear filas', async () => {
    const current = respuesta(sesion());
    const stub = stubPlanilla(current, { capturarTexto: vi.fn(() => of({
      respuesta: current, mensajeAlumno: '¿Cuántas repeticiones hiciste en la cuarta serie?', preserveDraft: true,
    })) });
    const fixture = await montar(stub); const page = fixture.componentInstance;
    const draft = 'Jalón cuatro series cuarta efectiva bendiciones con 115 kg';
    page.borradorCaptura.set(draft); page.enviarCaptura(); await fixture.whenStable();
    expect(page.borradorCaptura()).toBe(draft);
    expect(page.filas()).toBe(current.sesion!.filas);
    expect(texto(fixture)).toContain('¿Cuántas repeticiones');
  });

  it('conserva el dictado cuando la serie solicitada ya tiene una observación', async () => {
    const current = respuesta(sesion({ filas: [fila({ observations: 'Observación anterior' })] }));
    const stub = stubPlanilla(current, { capturarTexto: vi.fn(() => of({
      respuesta: current, mensajeAlumno: 'Las series indicadas ya tienen observaciones. Conservé las existentes.', preserveDraft: true,
    })) });
    const fixture = await montar(stub); const page = fixture.componentInstance;
    const draft = 'Observaciones de la primera serie: hice un drop set';
    page.borradorCaptura.set(draft); page.enviarCaptura(); await fixture.whenStable();
    expect(page.borradorCaptura()).toBe(draft);
    expect(page.filas()[0].observations).toBe('Observación anterior');
    expect(texto(fixture)).toContain('Conservé las existentes');
  });

  it('una consulta anterior a retomar no puede volver a pausar la sesión', async () => {
    const paused = respuesta(sesion({ estado: 'Expirada', resumeRequired: true }));
    const stub = stubPlanilla(paused); const fixture = await montar(stub); const page = fixture.componentInstance;
    const oldRead = new Subject<RespuestaSesionActual>(); stub.sesionActual.mockReturnValueOnce(oldRead);
    page.recargar(); page.resumeCapture();
    oldRead.next(paused); oldRead.complete(); await fixture.whenStable();
    expect(page.capturePaused()).toBe(false);
    expect(page.sesionViva()?.estado).toBe('EnCurso');
  });

  it('Atrás vuelve de reportes y protege los cambios y envíos antes de ofrecer salir', async () => {
    let actions!: Parameters<BackExit['connect']>[0];
    vi.spyOn(BackExit.prototype, 'connect').mockImplementation(value => { actions = value; return () => undefined; });
    const fixture = await montar(stubPlanilla(respuesta(sesion())));
    const page = fixture.componentInstance;
    expect(actions.canExit()).toBe(true);
    const stopDictation = vi.spyOn(page.dictado, 'detener');
    page.dictado.escuchando.set(true);
    expect(actions.consumeBack()).toBe(true);
    expect(stopDictation).toHaveBeenCalledOnce();
    page.dictado.escuchando.set(false);
    page.vistaPrevia.set('pdf');
    expect(actions.consumeBack()).toBe(true);
    expect(page.vistaPrevia()).toBeNull();
    page.pantallaReportes.set('seleccion');
    expect(actions.consumeBack()).toBe(true);
    expect(page.pantallaReportes()).toBeNull();
    page.abrirEdicion(page.filas()[0]);
    expect(actions.canExit()).toBe(false);
    expect(page.toast()?.texto).toContain('Guardá o cancelá');
    page.cancelarEdicion();
    page.accionEnCurso.set(true);
    expect(actions.canExit()).toBe(false);
    expect(page.toast()?.texto).toContain('termine la operación');
  });

  it('muestra únicamente la grilla sin selector ni tarjetas embebidas', async () => {
    const fixture = await montar(stubPlanilla(respuesta(sesion())));
    expect(fixture.nativeElement.querySelector('.cuadricula')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('.mobile-view-switch')).toBeNull();
    expect(fixture.nativeElement.querySelector('app-training-editor')).toBeNull();
  });

  it('protege la edición inline de capturas, confirmación y refrescos en vuelo', async () => {
    const stub = stubPlanilla(respuesta(sesion())); const fixture = await montar(stub);
    const page = fixture.componentInstance;
    const inFlight = new Subject<RespuestaSesionActual>();
    stub.sesionActual.mockReturnValueOnce(inFlight); page.recargar();
    page.abrirEdicion(page.filas()[0]); page.actualizarBorradorEdicion('peso', '80');
    await fixture.whenStable();
    inFlight.next(respuesta(sesion({ filas: [fila({ pesoKg: 99 })] }))); inFlight.complete();
    expect(page.filas()[0].pesoKg).toBe(45);
    expect(page.borradorEdicion()?.peso).toBe('80');
    page.borradorCaptura.set('Remo 2 series'); page.enviarCaptura(); page.requestConfirmation();
    expect(stub.capturarTexto).not.toHaveBeenCalled();
    expect(page.confirmationOpen()).toBe(false);
    expect(fixture.nativeElement.querySelector('.refresh-training').disabled).toBe(true);
  });

  it.each(['click', 'pointerdown', 'focusin'])('guarda reps, peso, RM y notas al salir de la grilla con %s', async eventType => {
    const savedRow = fila({ reps: 1, pesoKg: 60, isOneRepMax: true, observations: 'Buen control' });
    const stub = stubPlanilla(respuesta(sesion()));
    stub.editarFila.mockReturnValue(of(respuesta(sesion({ filas: [savedRow] }))));
    const fixture = await montar(stub); const page = fixture.componentInstance;
    (fixture.nativeElement.querySelector('.row-edit') as HTMLButtonElement).click(); await fixture.whenStable();
    escribir(fixture, 'input[aria-label="Repeticiones"]', '1');
    escribir(fixture, 'input[aria-label="Peso en kg"]', '60');
    const rm = fixture.nativeElement.querySelector('.rm-option input') as HTMLInputElement;
    rm.checked = true; rm.dispatchEvent(new Event('change'));
    escribir(fixture, 'textarea[aria-label="Observaciones"]', 'Buen control');
    fixture.nativeElement.querySelector('.encabezado-planilla').dispatchEvent(new Event(eventType, { bubbles: true }));
    await fixture.whenStable();
    expect(stub.editarFila).toHaveBeenCalledExactlyOnceWith(5, expect.objectContaining({ reps: 1, pesoKg: 60, isOneRepMax: true, observations: 'Buen control' }));
    expect(page.filas()[0]).toEqual(savedRow);
    expect(page.filaEditandoId()).toBeNull();
    expect(stub.confirmar).not.toHaveBeenCalled();
  });

  it('no guarda al pasar entre campos ni al desplazar o tocar dentro de otra tabla', async () => {
    const rows = [fila(), fila({ id: 6, ejercicioCanonico: 'Remo' })];
    const stub = stubPlanilla(respuesta(sesion({ filas: rows }))); const fixture = await montar(stub);
    const page = fixture.componentInstance;
    page.abrirEdicion(rows[0]); page.actualizarBorradorEdicion('reps', '10'); await fixture.whenStable();
    const input = fixture.nativeElement.querySelector('input[aria-label="Peso en kg"]');
    input.dispatchEvent(new Event('focusin', { bubbles: true }));
    const tables = fixture.nativeElement.querySelectorAll('.envoltorio-tabla');
    tables[0].dispatchEvent(new Event('scroll', { bubbles: true }));
    tables[1].dispatchEvent(new Event('pointerdown', { bubbles: true }));
    expect(stub.editarFila).not.toHaveBeenCalled();
    expect(page.borradorEdicion()?.reps).toBe('10');
  });

  it('salir sin modificar o cancelar no envía cambios', async () => {
    const stub = stubPlanilla(respuesta(sesion())); const fixture = await montar(stub); const page = fixture.componentInstance;
    page.abrirEdicion(page.filas()[0]); await fixture.whenStable();
    document.body.dispatchEvent(new Event('pointerdown', { bubbles: true }));
    expect(page.filaEditandoId()).toBeNull();
    page.abrirEdicion(page.filas()[0]); page.actualizarBorradorEdicion('reps', '10'); await fixture.whenStable();
    (fixture.nativeElement.querySelector('.acciones-editor button:last-child') as HTMLButtonElement).click();
    expect(page.filaEditandoId()).toBeNull();
    expect(stub.editarFila).not.toHaveBeenCalled();
  });

  it('evita guardados duplicados y bloquea los campos durante el envío', async () => {
    const pending = new Subject<RespuestaSesionActual>();
    const stub = stubPlanilla(respuesta(sesion()), { editarFila: vi.fn(() => pending) });
    const fixture = await montar(stub); const page = fixture.componentInstance;
    page.abrirEdicion(page.filas()[0]); page.actualizarBorradorEdicion('peso', '80'); await fixture.whenStable();
    for (const type of ['pointerdown', 'focusin', 'click']) document.body.dispatchEvent(new Event(type, { bubbles: true }));
    page.guardarEdicion(page.filas()[0]); await fixture.whenStable();
    expect(stub.editarFila).toHaveBeenCalledTimes(1);
    expect(fixture.nativeElement.querySelector('.exercise-grids').disabled).toBe(true);
    expect(texto(fixture)).toContain('Guardando cambios…');
    expect(await page.canLeave()).toBe(false);
    pending.next(respuesta(sesion({ filas: [fila({ pesoKg: 80 })] }))); pending.complete();
    await fixture.whenStable();
    expect(page.filas()[0].pesoKg).toBe(80);
    expect(fixture.nativeElement.querySelector('.exercise-grids').disabled).toBe(false);
  });

  it('un RM inválido conserva el borrador hasta corregirlo y salir otra vez', async () => {
    const stub = stubPlanilla(respuesta(sesion())); const fixture = await montar(stub); const page = fixture.componentInstance;
    page.abrirEdicion(page.filas()[0]); page.markOneRepMax(true, true); await fixture.whenStable();
    document.body.click();
    expect(stub.editarFila).not.toHaveBeenCalled();
    expect(page.fallaAccion()?.detalle).toContain('una repetición');
    expect(page.borradorEdicion()?.isOneRepMax).toBe(true);
    page.actualizarBorradorEdicion('reps', '1'); document.body.click();
    expect(stub.editarFila).toHaveBeenCalledTimes(1);
  });

  it.each([0, 409, 503])('un fallo %s conserva los cambios y permite reintentar explícitamente', async status => {
    const pending = new Subject<RespuestaSesionActual>();
    const stub = stubPlanilla(respuesta(sesion()), { editarFila: vi.fn(() => pending) });
    const fixture = await montar(stub); const page = fixture.componentInstance;
    page.abrirEdicion(page.filas()[0]); page.actualizarBorradorEdicion('peso', '80'); await fixture.whenStable();
    document.body.dispatchEvent(new Event('pointerdown', { bubbles: true }));
    pending.error(new HttpErrorResponse({ status, error: { title: 'No se pudo guardar' } })); await fixture.whenStable();
    document.body.click();
    expect(stub.editarFila).toHaveBeenCalledTimes(1);
    expect(page.borradorEdicion()?.peso).toBe('80');
    expect(page.filaEditandoId()).toBe(5);
    expect(page.fallaAccion()).not.toBeNull();
    expect(page.filas()[0].pesoKg).toBe(45);
    stub.editarFila.mockReturnValue(of(respuesta(sesion({ filas: [fila({ pesoKg: 80 })] }))));
    boton(fixture, 'Guardar').click();
    expect(stub.editarFila).toHaveBeenCalledTimes(2);
    expect(page.filas()[0].pesoKg).toBe(80);
  });

  it('una consulta anterior al autoguardado no sobrescribe la respuesta guardada', async () => {
    const oldRead = new Subject<RespuestaSesionActual>(); const stub = stubPlanilla(respuesta(sesion()));
    const fixture = await montar(stub); const page = fixture.componentInstance;
    stub.sesionActual.mockReturnValueOnce(oldRead); page.recargar();
    stub.editarFila.mockReturnValue(of(respuesta(sesion({ filas: [fila({ pesoKg: 80 })] }))));
    page.abrirEdicion(page.filas()[0]); page.actualizarBorradorEdicion('peso', '80'); await fixture.whenStable();
    document.body.click();
    oldRead.next(respuesta(sesion())); oldRead.complete();
    expect(page.filas()[0].pesoKg).toBe(80);
  });

  const originalShowModal = Object.getOwnPropertyDescriptor(HTMLDialogElement.prototype, 'showModal');
  const originalClose = Object.getOwnPropertyDescriptor(HTMLDialogElement.prototype, 'close');
  beforeEach(() => {
    Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, writable: true, value: vi.fn(function (this: HTMLDialogElement) { this.setAttribute('open', ''); }) });
    Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, writable: true, value: vi.fn(function (this: HTMLDialogElement) { this.removeAttribute('open'); }) });
  });
  afterEach(() => {
    TestBed.resetTestingModule();
    if (originalShowModal) Object.defineProperty(HTMLDialogElement.prototype, 'showModal', originalShowModal);
    else Reflect.deleteProperty(HTMLDialogElement.prototype, 'showModal');
    if (originalClose) Object.defineProperty(HTMLDialogElement.prototype, 'close', originalClose);
    else Reflect.deleteProperty(HTMLDialogElement.prototype, 'close');
    vi.restoreAllMocks();
  });
  it('envía desde el historial sin modificar la sesión o el borrador en curso', async () => {
    const dialogPrototype = HTMLDialogElement.prototype;
    const originalShowModal = Object.getOwnPropertyDescriptor(dialogPrototype, 'showModal');
    Object.defineProperty(dialogPrototype, 'showModal', { configurable: true, value: function (this: HTMLDialogElement) { this.setAttribute('open', ''); } });
    try {
      const stub = stubPlanilla(respuesta(sesion()));
      const fixture = await montar(stub);
      const page = fixture.componentInstance;
      page.borradorCaptura.set('Mi próxima serie');
      const current = page.sesion();
      page.verPlanillaHistorial(PLANILLA_CONFIRMADA);
      await fixture.whenStable();
      boton(fixture, 'Enviar planilla por email').click();
      await fixture.whenStable();
      escribir(fixture, 'app-report-email input', 'qa@example.test');
      fixture.nativeElement.querySelector('app-report-email form').dispatchEvent(new Event('submit'));
      await fixture.whenStable();
      expect(stub.enviarPlanillaPorCorreo).toHaveBeenCalledExactlyOnceWith(9, {
        alumnoId: 1, correo: 'qa@example.test', formato: 'pdf',
      });
      expect(page.sesion()).toBe(current);
      page.cerrarReportes();
      await fixture.whenStable();
      expect(page.borradorCaptura()).toBe('Mi próxima serie');
      expect(page.historialAbierto()).toBe(true);
      expect(stub.capturarTexto).not.toHaveBeenCalled();
      const dialog = fixture.nativeElement.querySelector('dialog.training-history-dialog') as HTMLDialogElement;
      dialog.close = vi.fn(() => dialog.removeAttribute('open'));
      fixture.destroy();
    } finally {
      if (originalShowModal) Object.defineProperty(dialogPrototype, 'showModal', originalShowModal);
      else Reflect.deleteProperty(dialogPrototype, 'showModal');
    }
  });
  it('abre el historial modal sin desplazar ni reemplazar el borrador de captura', async () => {
    const stub = stubPlanilla(respuesta(sesion()), { historial: vi.fn(() => of([PLANILLA_CONFIRMADA])) });
    const fixture = await montar(stub);
    const host = fixture.nativeElement as HTMLElement;
    escribir(fixture, 'textarea.entrada-captura', 'Mi entrenamiento pendiente');
    const capture = host.querySelector('.panel-captura');
    const dialog = host.querySelector<HTMLDialogElement>('dialog.training-history-dialog')!;
    dialog.showModal = vi.fn(() => dialog.setAttribute('open', ''));
    dialog.close = vi.fn(() => { dialog.removeAttribute('open'); dialog.dispatchEvent(new Event('close')); });
    boton(fixture, 'Mis entrenamientos').click();
    await fixture.whenStable();
    expect(dialog.open).toBe(true);
    expect(host.querySelector('.panel-historial')).toBeNull();
    expect(host.querySelector('.panel-captura')).toBe(capture);
    dialog.querySelector<HTMLButtonElement>('.history-close')!.click();
    await fixture.whenStable();
    expect(fixture.componentInstance.historialAbierto()).toBe(false);
    expect(fixture.componentInstance.borradorCaptura()).toBe('Mi entrenamiento pendiente');
    expect(stub.capturarTexto).not.toHaveBeenCalled();
  });

  it('abrir y cerrar el reporte semanal conserva la captura y regresa al historial', async () => {
    const stub = stubPlanilla(respuesta(sesion()));
    const fixture = await montar(stub);
    const page = fixture.componentInstance;
    page.borradorCaptura.set('Texto pendiente');
    const session = page.sesion();
    page.openWeeklyReport('2026-11-23');
    expect(page.weeklyReportWeek()).toBe('2026-11-23');
    expect(page.historialAbierto()).toBe(false);
    page.closeWeeklyReport();
    expect(page.historialAbierto()).toBe(true);
    expect(page.borradorCaptura()).toBe('Texto pendiente');
    expect(page.sesion()).toBe(session);
    expect(stub.capturarTexto).not.toHaveBeenCalled();
  });

  it('la ayuda del comando no reemplaza el borrador ni envía una captura', async () => {
    const stub = stubPlanilla(respuesta(sesion()));
    const fixture = await montar(stub);
    const host = fixture.nativeElement as HTMLElement;
    escribir(fixture, 'textarea.entrada-captura', 'Mi entrenamiento pendiente');
    const dialog = host.querySelector('dialog.command-example-dialog') as HTMLDialogElement;
    // JSDOM no implementa los métodos del diálogo; el comportamiento nativo se
    // comprueba además en navegador con X, Escape y clic fuera.
    const show = vi.fn(() => dialog.setAttribute('open', ''));
    dialog.showModal = show;
    dialog.close = vi.fn(() => dialog.removeAttribute('open'));

    expect(host.querySelectorAll('.ejemplo-rapido')).toHaveLength(1);
    boton(fixture, 'Ver ejemplo').click();
    expect(show).toHaveBeenCalledOnce();
    expect(dialog.open).toBe(true);
    expect(dialog.textContent).toContain('Sillón de cuádriceps, 4 series');
    expect(dialog.textContent).toContain('Cuarta serie efectiva con 12 repeticiones y 75 kg');
    expect(dialog.textContent).toContain('100%');
    (dialog.querySelector('button') as HTMLButtonElement).click();
    expect(dialog.open).toBe(false);
    expect(fixture.componentInstance.borradorCaptura()).toBe('Mi entrenamiento pendiente');
    expect(stub.capturarTexto).not.toHaveBeenCalled();
  });

  it('actualiza el progreso real de las series y distingue completitud de confirmación', async () => {
    const rows = [fila(), fila({ id: 6, nroSerie: 2 }), fila({ id: 7, nroSerie: 3 }),
      fila({ id: 8, nroSerie: 4, pesoKg: null })];
    const fixture = await montar(stubPlanilla(respuesta(sesion({ filas: rows }))));
    const host = fixture.nativeElement as HTMLElement;
    const bar = () => host.querySelector('[role="progressbar"]')!;
    expect(bar().getAttribute('aria-valuenow')).toBe('75');
    expect(bar().getAttribute('aria-valuetext')).toBe('3 de 4 series completadas');
    expect(host.querySelector('.progress-fill')?.getAttribute('style')).toContain('75%');
    expect(texto(fixture)).not.toContain('Todas las series completas');

    fixture.componentInstance.sesion.set(respuesta(sesion({ filas: rows.map(row => ({ ...row, pesoKg: 45 })) })));
    await fixture.whenStable();
    fixture.detectChanges();
    expect(bar().getAttribute('aria-valuenow')).toBe('100');
    expect(texto(fixture)).toContain('Todas las series completas');
    expect(fixture.componentInstance.planillaConfirmada()).toBeNull();
  });

  it.each(['timeout', 'click'])('descarta la confirmación por %s sin cambiar la cuadrícula', async (mode) => {
    const fixture = await montar(stubPlanilla(respuesta(null)));
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    try {
      fixture.componentInstance.borradorCaptura.set('Press de banca 4 series');
      fixture.componentInstance.enviarCaptura();
      fixture.detectChanges();
      expect(fixture.nativeElement.querySelector('.dismissible-notice')).not.toBeNull();
      if (mode === 'timeout') {
        vi.advanceTimersByTime(7999);
        expect(fixture.componentInstance.ultimoMensajeBot()).not.toBeNull();
        vi.advanceTimersByTime(1);
      } else (fixture.nativeElement.querySelector('.dismissible-notice') as HTMLButtonElement).click();
      fixture.detectChanges();
      expect(fixture.componentInstance.ultimoMensajeBot()).toBeNull();
      expect(fixture.nativeElement.querySelector('.dismissible-notice')).toBeNull();
      expect(fixture.nativeElement.querySelector('table.cuadricula')).not.toBeNull();
    } finally { fixture.destroy(); vi.useRealTimers(); }
  });

  it('reinicia el plazo con un mensaje nuevo y limpia el temporizador al salir', async () => {
    const fixture = await montar(stubPlanilla(respuesta(null)));
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    try {
      fixture.componentInstance.borradorCaptura.set('Primera serie 12 con 20');
      fixture.componentInstance.enviarCaptura();
      vi.advanceTimersByTime(4000);
      fixture.componentInstance.borradorCaptura.set('Segunda serie 12 con 30');
      fixture.componentInstance.enviarCaptura();
      vi.advanceTimersByTime(4000);
      expect(fixture.componentInstance.ultimoMensajeBot()).not.toBeNull();
      vi.advanceTimersByTime(4000);
      expect(fixture.componentInstance.ultimoMensajeBot()).toBeNull();
      fixture.componentInstance.borradorCaptura.set('Tercera serie 12 con 40');
      fixture.componentInstance.enviarCaptura();
      fixture.destroy();
      expect(vi.getTimerCount()).toBe(0);
    } finally { vi.useRealTimers(); }
  });

  it.each(['question', 'clarification'])('mantiene visibles los mensajes de %s', async (mode) => {
    const message = mode === 'question' ? '¿La serie fue con 40 o 60 kg?' : 'Me falta la variante del ejercicio.';
    const capture = { ...RESPUESTA_CAPTURA, mensajeAlumno: message,
      respuesta: respuesta(sesion({ aclaracion: mode === 'clarification' ? { campo: 'ejercicio', reintento: 0 } : null })) };
    const fixture = await montar(stubPlanilla(respuesta(null), { capturarTexto: vi.fn(() => of(capture)) }));
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    try {
      fixture.componentInstance.borradorCaptura.set('Press 4 series');
      fixture.componentInstance.enviarCaptura();
      vi.advanceTimersByTime(20_000);
      fixture.detectChanges();
      expect(fixture.componentInstance.ultimoMensajeBot()).toBe(message);
      expect(fixture.nativeElement.querySelector('.dismissible-notice')).toBeNull();
    } finally { fixture.destroy(); vi.useRealTimers(); }
  });

  it.each(['success', 'error'])('muestra carga durante el envío y la retira con %s', async (outcome) => {
    const pending = new Subject<RespuestaCapturaTexto>();
    const stub = stubPlanilla(respuesta(null), { capturarTexto: vi.fn(() => pending) });
    const fixture = await montar(stub);
    escribir(fixture, 'textarea.entrada-captura', 'Press de banca 4 series');
    boton(fixture, 'Agregar a la planilla').click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(boton(fixture, 'Cargando').disabled).toBe(true);
    expect(fixture.nativeElement.querySelector('.capture-spinner')).not.toBeNull();
    expect(texto(fixture)).toContain('Cargando tus series en la cuadrícula');
    expect((fixture.nativeElement.querySelector('textarea.entrada-captura') as HTMLTextAreaElement).readOnly).toBe(true);
    fixture.componentInstance.enviarCaptura();
    expect(stub.capturarTexto).toHaveBeenCalledTimes(1);

    if (outcome === 'success') { pending.next(RESPUESTA_CAPTURA); pending.complete(); }
    else pending.error(new HttpErrorResponse({ status: 503, error: { title: 'Servicio temporalmente no disponible' } }));
    await fixture.whenStable();
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.capture-spinner')).toBeNull();
    expect(boton(fixture, 'Agregar a la planilla').disabled).toBe(false);
    if (outcome === 'error') expect(fixture.componentInstance.borradorCaptura()).toBe('Press de banca 4 series');
    else expect(fixture.nativeElement.querySelector('table.cuadricula')).not.toBeNull();
  });

  it('el botón Editar de la cuadrícula abre campos inline sin abrir el editor múltiple', async () => {
    const stub = stubPlanilla(respuesta(sesion()));
    const fixture = await montar(stub);
    const editButton = fixture.nativeElement.querySelector('.row-edit') as HTMLButtonElement;
    expect(editButton.getAttribute('aria-label')).toBe('Editar serie 1 de Press banca');
    expect(editButton.querySelector('svg')).not.toBeNull();
    editButton.click();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(fixture.componentInstance.trainingEditorOpen()).toBe(false);
    expect(fixture.nativeElement.querySelector('input[aria-label="Peso en kg"]')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('app-training-editor')).toBeNull();
    expect(stub.bulkEdit).not.toHaveBeenCalled();
  });

  it('muestra una cabecera por ejercicio y conserva todas sus series y notas', async () => {
    const rows = [fila({ comments: 'aproximación' }),
      fila({ id: 6, ejercicioCanonico: 'Sentadilla', observations: 'Molestia leve' }),
      fila({ id: 7, nroSerie: 2 })];
    const fixture = await montar(stubPlanilla(respuesta(sesion({ filas: rows }))));
    const host = fixture.nativeElement as HTMLElement;
    const cards = [...host.querySelectorAll('.exercise-card')];
    expect(cards).toHaveLength(2);
    expect(cards[0].querySelector('h3')?.textContent).toBe('Press banca');
    expect(cards[0].querySelectorAll('tbody tr')).toHaveLength(2);
    expect(cards[0].querySelector('tbody')?.textContent).not.toContain('Press banca');
    expect(cards[0].textContent).toContain('aproximación');
    expect(cards[1].textContent).toContain('Molestia leve');
    expect(host.querySelectorAll('tbody tr')).toHaveLength(3);
    expect([...host.querySelectorAll('.cuadricula th')].some(th => th.textContent === 'Ejercicio')).toBe(false);
    expect(fixture.componentInstance.filas()).toEqual(rows);
  });

  it('muestra la confirmada con acceso a reportes sin duplicar el detalle de ejercicios', async () => {
    const fixture = await montar(stubPlanilla(respuesta(null)));
    fixture.componentInstance.planillaConfirmada.set({ ...PLANILLA_CONFIRMADA,
      filas: [PLANILLA_CONFIRMADA.filas[0], { ...PLANILLA_CONFIRMADA.filas[0], orden: 2, nroSerie: 2 }] });
    await fixture.whenStable();
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelectorAll('.panel-confirmada .exercise-card')).toHaveLength(0);
    expect(host.querySelector('.panel-confirmada .cuadricula')).toBeNull();
    expect(host.textContent).toContain('Tus reportes están listos');
    expect(boton(fixture, 'Elegir reporte PDF o Excel')).toBeTruthy();
    expect(boton(fixture, 'Nuevo entrenamiento')).toBeTruthy();
    expect(host.querySelector('.panel-confirmada app-report-email')).not.toBeNull();
    expect(fixture.componentInstance.planillaConfirmada()?.filas).toHaveLength(2);
  });

  it('ignora una recarga en vuelo mientras se edita el borrador', async () => {
    const stub = stubPlanilla(respuesta(sesion()));
    const fixture = await montar(stub);
    const inFlight = new Subject<RespuestaSesionActual>();
    stub.sesionActual.mockReturnValueOnce(inFlight);
    fixture.componentInstance.recargar();
    fixture.componentInstance.openTrainingEditor();
    await fixture.whenStable();
    inFlight.next(respuesta(sesion({ filas: [fila({ pesoKg: 999 })] })));
    fixture.detectChanges();
    expect(fixture.componentInstance.filas()[0].pesoKg).toBe(45);
    inFlight.complete();
  });

  it('muestra el RM y permite quitarlo conservando los datos de la serie', async () => {
    const row = fila({ reps: 1, isOneRepMax: true });
    const stub = stubPlanilla(respuesta(sesion({ filas: [row] })));
    const fixture = await montar(stub);
    expect(texto(fixture)).toContain('RM / 1 repetición');
    const page = fixture.componentInstance;
    page.abrirEdicion(row);
    expect(page.borradorEdicion()?.isOneRepMax).toBe(true);
    page.markOneRepMax(true, false);
    page.guardarEdicion(row);
    expect(stub.editarFila.mock.calls[0][1]).toMatchObject({ isOneRepMax: false, reps: 1, pesoKg: 45 });
  });

  it('rechaza un RM de varias repeticiones y lo incluye en el alta válida', async () => {
    const stub = stubPlanilla(respuesta(sesion()));
    const fixture = await montar(stub);
    const page = fixture.componentInstance;
    page.abrirAlta();
    page.actualizarBorradorAlta('ejercicioCrudo', 'Sentadilla');
    page.actualizarBorradorAlta('reps', '2');
    page.actualizarBorradorAlta('peso', '100');
    page.markOneRepMax(false, true);
    page.guardarAlta();
    expect(stub.agregarFila).not.toHaveBeenCalled();
    page.actualizarBorradorAlta('reps', '1');
    page.guardarAlta();
    expect(stub.agregarFila.mock.calls[0][0]).toMatchObject({ ejercicioNombre: 'Sentadilla', isOneRepMax: true, reps: 1, pesoKg: 100 });
  });

  it('muestra y edita comentarios y observaciones como campos separados', async () => {
    const row = fila({ comments: 'aproximación', observations: 'Sentí un tirón en el pectoral izquierdo' });
    const stub = stubPlanilla(respuesta(sesion({ filas: [row] })));
    const fixture = await montar(stub);
    expect(texto(fixture)).toContain('Comentarios');
    expect(texto(fixture)).toContain('Observaciones');
    expect(texto(fixture)).toContain(row.observations!);
    (fixture.nativeElement.querySelector('.row-edit') as HTMLButtonElement).click();
    await fixture.whenStable();
    fixture.detectChanges();
    escribir(fixture, 'textarea[aria-label="Comentarios"]', 'efectiva');
    escribir(fixture, 'textarea[aria-label="Observaciones"]', '');
    await fixture.whenStable();
    fixture.detectChanges();
    boton(fixture, 'Guardar').click();
    await fixture.whenStable();
    expect(stub.editarFila.mock.calls[0][1]).toMatchObject({ comments: 'efectiva', observations: null, reps: 8, pesoKg: 45 });
  });

  it('no envía mientras escucha y libera el micrófono al salir de la pantalla', async () => {
    const dictado = {
      soportado: true, escuchando: signal(true), remainingSeconds: signal(32),
      parcial: signal('última frase'), fallo: signal(null),
      escuchar: vi.fn(), detener: vi.fn(), cancelar: vi.fn(),
    };
    const stub = stubPlanilla(respuesta(null));
    const fixture = await montar(stub, dictado);
    fixture.componentInstance.borradorCaptura.set('Press de banca 4 series');
    fixture.detectChanges();
    expect(boton(fixture, 'Agregar a la planilla').disabled).toBe(true);
    fixture.componentInstance.enviarCaptura();
    expect(stub.capturarTexto).not.toHaveBeenCalled();
    expect(texto(fixture)).toContain('32 s');
    fixture.destroy();
    expect(dictado.cancelar).toHaveBeenCalled();
  });

  it('sin sesión muestra el aviso de dictar el primer ejercicio y no cuadrícula', async () => {
    const fixture = await montar(stubPlanilla(respuesta(null)));

    expect(texto(fixture)).toContain('Sin sesión de entrenamiento activa');
    expect(fixture.nativeElement.querySelector('table.cuadricula')).toBeNull();
  });

  it('dictar envía el texto y repinta la cuadrícula con la respuesta del bot', async () => {
    const stub = stubPlanilla(respuesta(null), {
      capturarTexto: vi.fn(() => of(RESPUESTA_CAPTURA)),
    });
    const fixture = await montar(stub);

    escribir(fixture, 'textarea.entrada-captura', 'prensa 8 con 45');
    boton(fixture, 'Agregar a la planilla').click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(stub.capturarTexto).toHaveBeenCalledWith(1, 'prensa 8 con 45');
    const cuerpo = texto(fixture);
    expect(cuerpo).toContain('Serie 1 de Press banca anotada');
    expect(fixture.nativeElement.querySelector('table.cuadricula')).not.toBeNull();
  });

  it('enviar sin texto no llama al API y explica qué falta', async () => {
    const stub = stubPlanilla(respuesta(null));
    const fixture = await montar(stub);

    boton(fixture, 'Agregar a la planilla').click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(stub.capturarTexto).not.toHaveBeenCalled();
    expect(texto(fixture)).toContain('Sin texto');
  });

  it('en curso muestra las filas con sus valores', async () => {
    const filas = [
      fila({ id: 5, nroSerie: 1, reps: 8, pesoKg: 45 }),
      // El tiempo dejó de ser dato de la cuadrícula (ADR-0014): una fila por
      // tiempo solo muestra ejercicio/serie/reps.
      fila({
        id: 6,
        nroSerie: 2,
        ejercicioId: 22,
        ejercicioCanonico: 'Plancha',
        reps: null,
        pesoKg: null,
        unidad: 'Tiempo',
        tiempoSeg: 45,
      }),
    ];
    const fixture = await montar(stubPlanilla(respuesta(sesion({ filas }))));

    expect(fixture.nativeElement.querySelectorAll('table.cuadricula tbody tr').length).toBe(2);
    const cuerpo = texto(fixture);
    expect(cuerpo).toContain('Press banca');
    expect(cuerpo).toContain('45.0 kg');
    expect(cuerpo).not.toContain('Tiempo');
    expect(cuerpo).not.toContain('45 s');
  });

  it('con aclaración viva congela la cuadrícula sin banner de pendientes', async () => {
    const fixture = await montar(
      stubPlanilla(respuesta(sesion({
        estado: 'EsperandoAclaracion',
        aclaracion: { campo: 'ejercicio', reintento: 0 },
        filas: [fila({ pendienteAclaracion: true })],
      }))),
    );
    const botones = [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')];

    // La pregunta del bot vive en el panel de dictado y las filas marcan su
    // chip: no hay banner duplicado de "te falta responder" (ADR-0014).
    expect(texto(fixture)).not.toContain('Te falta responder');
    expect(texto(fixture)).toContain('pendiente del bot');
    expect(botones.some((b) => (b.textContent ?? '').includes('Editar'))).toBe(false);
    expect(botones.some((b) => (b.textContent ?? '').includes('Confirmar'))).toBe(false);
  });

  it('confirmar desde Lista congela y muestra la planilla post-sesión', async () => {
    const fixture = await montar(stubPlanilla(respuesta(sesion({ estado: 'Lista' }))));

    boton(fixture, 'Confirmar planilla').click();
    await fixture.whenStable();
    boton(fixture, 'Sí, confirmar planilla').click();
    await fixture.whenStable();
    fixture.detectChanges();

    boton(fixture, 'Volver a la planilla').click();
    await fixture.whenStable();
    fixture.detectChanges();
    const cuerpo = texto(fixture);
    expect(cuerpo).toContain('Planilla confirmada');
    expect(cuerpo).toContain('Tus reportes están listos');
    expect(fixture.nativeElement.querySelector('.panel-confirmada table.cuadricula')).toBeNull();
  });

  it('una fila alta incompleta no llama al API y explica qué falta', async () => {
    const stub = stubPlanilla(respuesta(sesion({ estado: 'EnCurso' })));
    const fixture = await montar(stub);

    boton(fixture, 'Agregar fila').click();
    await fixture.whenStable();
    fixture.detectChanges();

    boton(fixture, 'Guardar fila').click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(stub.agregarFila).not.toHaveBeenCalled();
    expect(texto(fixture)).toContain('La fila necesita las repeticiones antes de guardarse.');
    expect(texto(fixture)).toContain('La fila necesita el peso');
  });

  it('editar guarda el reemplazo completo y repinta la cuadrícula', async () => {
    const respuestaEdicion = respuesta(sesion({ filas: [fila({ id: 5, pesoKg: 42.5 })] }));
    const stub = stubPlanilla(respuesta(sesion({ filas: [fila({ id: 5 })] })), {
      editarFila: vi.fn(() => of(respuestaEdicion)),
    });
    const fixture = await montar(stub);

    (fixture.nativeElement.querySelector('.row-edit') as HTMLButtonElement).click();
    await fixture.whenStable();
    fixture.detectChanges();

    escribir(fixture, 'input[aria-label="Peso en kg"]', '42.5');
    await fixture.whenStable();
    fixture.detectChanges();
    boton(fixture, 'Guardar').click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(stub.editarFila).toHaveBeenCalledTimes(1);
    expect(stub.editarFila.mock.calls[0]).toMatchObject([5, { pesoKg: 42.5, ejercicioId: null, ejercicioCrudo: 'Press banca' }]);
    expect(stub.bulkEdit).not.toHaveBeenCalled();
    expect(fixture.nativeElement.querySelector('app-training-editor')).toBeNull();
    expect(texto(fixture)).toContain('42.5 kg');
  });

  it('confirmar usa el alumno de la ruta', async () => {
    const stub = stubPlanilla(respuesta(sesion({ estado: 'Lista' })));
    const fixture = await montar(stub);

    boton(fixture, 'Confirmar planilla').click();
    await fixture.whenStable();
    expect(stub.confirmar).not.toHaveBeenCalled();
    boton(fixture, 'Sí, confirmar planilla').click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(stub.confirmar).toHaveBeenCalledWith(1);
  });

  it('cancelar la confirmación conserva series y texto pendiente sin llamar al servidor', async () => {
    const stub = stubPlanilla(respuesta(sesion()));
    const fixture = await montar(stub);
    const page = fixture.componentInstance;
    page.borradorCaptura.set('Todavía me falta una serie');
    const before = page.sesion();
    boton(fixture, 'Confirmar planilla').click();
    await fixture.whenStable();
    const dialog = fixture.nativeElement.querySelector('#confirm-training-dialog') as HTMLDialogElement;
    expect(dialog.open).toBe(true);
    expect(dialog.textContent).toContain('no podrás modificar sus series');
    dialog.querySelector<HTMLButtonElement>('.cancel')!.click();
    await fixture.whenStable();
    expect(dialog.open).toBe(false);
    expect(stub.confirmar).not.toHaveBeenCalled();
    expect(page.sesion()).toBe(before);
    expect(page.borradorCaptura()).toBe('Todavía me falta una serie');
  });

  it('detalla los datos pendientes y permite volver a editar sin enviar ni perder el borrador', async () => {
    const rows = [fila({ nroSerie: 2, pesoKg: null }), fila({ id: 6, nroSerie: 3, reps: null, pesoKg: null })];
    const stub = stubPlanilla(respuesta(sesion({ filas: rows })));
    const fixture = await montar(stub);
    const page = fixture.componentInstance;
    page.borradorCaptura.set('Texto pendiente de enviar');
    page.requestConfirmation();
    await fixture.whenStable();
    const dialog = fixture.nativeElement.querySelector('#confirm-training-dialog') as HTMLDialogElement;
    expect(dialog.textContent).toContain('Tu planilla tiene datos incompletos');
    expect(dialog.textContent).toContain('Press banca, serie 2: peso');
    expect(dialog.textContent).toContain('Press banca, serie 3: repeticiones y peso');
    expect(dialog.querySelectorAll('li')).toHaveLength(2);
    expect(stub.confirmar).not.toHaveBeenCalled();
    boton(fixture, 'Volver a editar').click();
    await fixture.whenStable();
    expect(dialog.open).toBe(false);
    expect(page.filas()).toEqual(rows);
    expect(page.borradorCaptura()).toBe('Texto pendiente de enviar');
    expect(stub.confirmar).not.toHaveBeenCalled();
  });

  it('envía la aceptación de datos incompletos solo al confirmar de todos modos', async () => {
    const stub = stubPlanilla(respuesta(sesion({ filas: [fila({ pesoKg: null })] })));
    const fixture = await montar(stub);
    fixture.componentInstance.requestConfirmation();
    await fixture.whenStable();
    boton(fixture, 'Confirmar de todos modos').click();
    await fixture.whenStable();
    expect(stub.confirmar).toHaveBeenCalledWith(1, true);
  });

  it('advierte ejercicio por aclarar y no trata el peso corporal o las notas vacías como faltantes', async () => {
    const fixture = await montar(stubPlanilla(respuesta(sesion({ filas: [
      fila({ descripcionPendiente: true }),
      fila({ id: 6, unidad: 'PesoCorporal', pesoKg: null, comments: null, observations: null }),
    ] }))));
    expect(fixture.componentInstance.confirmationWarnings()).toEqual(['Press banca, serie 1: ejercicio por aclarar.']);
  });

  it('exige revisar nuevamente si las filas cambian después de abrir el aviso', async () => {
    const stub = stubPlanilla(respuesta(sesion()));
    const fixture = await montar(stub);
    const page = fixture.componentInstance;
    page.requestConfirmation();
    page.sesion.set(respuesta(sesion({ filas: [fila({ pesoKg: null })] })));
    page.confirmar();
    expect(stub.confirmar).not.toHaveBeenCalled();
    expect(page.confirmationOpen()).toBe(false);
    page.requestConfirmation();
    await fixture.whenStable();
    expect(fixture.nativeElement.querySelector('#confirm-training-dialog').textContent).toContain('datos incompletos');
  });

  it('bloquea doble confirmación y conserva el diálogo ante un error recuperable', async () => {
    const pending = new Subject<PlanillaConfirmadaVista>();
    const stub = stubPlanilla(respuesta(sesion()), { confirmar: vi.fn(() => pending) });
    const fixture = await montar(stub);
    fixture.componentInstance.requestConfirmation();
    await fixture.whenStable();
    fixture.componentInstance.confirmar();
    fixture.componentInstance.confirmar();
    expect(stub.confirmar).toHaveBeenCalledTimes(1);
    pending.error(new HttpErrorResponse({ status: 503, error: { title: 'Intentá nuevamente' } }));
    await fixture.whenStable();
    expect(fixture.componentInstance.confirmationOpen()).toBe(true);
    expect(fixture.componentInstance.planillaConfirmada()).toBeNull();
    expect(fixture.nativeElement.querySelector('#confirm-training-dialog [role="alert"]').textContent).toContain('Intentá nuevamente');
  });

  it('quitar una confirmada del historial conserva la carga actual y su borrador', async () => {
    const stub = stubPlanilla(respuesta(sesion()), { historial: vi.fn(() => of([PLANILLA_CONFIRMADA])) });
    const fixture = await montar(stub);
    const page = fixture.componentInstance;
    const before = page.sesion();
    page.borradorCaptura.set('Mi siguiente ejercicio');
    page.removedTraining(PLANILLA_CONFIRMADA.id);
    expect(page.historialPlanillas()).toEqual([]);
    expect(page.sesion()).toBe(before);
    expect(page.borradorCaptura()).toBe('Mi siguiente ejercicio');
  });

  // ─── Dictado por voz (ADR-0011) ───────────────────────────────────────────────

  it('borra el borrador durante dictado, detiene el micrófono y conserva las series', async () => {
    const dictado = {
      soportado: true, escuchando: signal(true), parcial: signal('texto intermedio'),
      fallo: signal<string | null>(null), remainingSeconds: signal(30),
      escuchar: vi.fn(), detener: vi.fn(),
      cancelar: vi.fn(() => { dictado.escuchando.set(false); dictado.parcial.set(''); }),
    };
    const stub = stubPlanilla(respuesta(sesion()));
    const fixture = await montar(stub, dictado);
    const page = fixture.componentInstance;
    const session = page.sesion();
    escribir(fixture, 'textarea.entrada-captura', 'Texto mal reconocido');
    boton(fixture, 'Borrar texto').click();
    await fixture.whenStable();
    expect(page.borradorCaptura()).toBe('');
    expect(dictado.cancelar).toHaveBeenCalled();
    expect(dictado.escuchando()).toBe(false);
    expect(page.sesion()).toBe(session);
    expect(stub.capturarTexto).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(fixture.nativeElement.querySelector('textarea.entrada-captura'));
  });

  it('no borra texto mientras se envía ni mientras hay cambios inline pendientes', async () => {
    const fixture = await montar(stubPlanilla(respuesta(sesion())));
    const page = fixture.componentInstance;
    page.borradorCaptura.set('Texto pendiente');
    page.capturaEnCurso.set(true);
    await fixture.whenStable();
    expect(boton(fixture, 'Borrar texto').disabled).toBe(true);
    page.clearCaptureDraft();
    expect(page.borradorCaptura()).toBe('Texto pendiente');
    page.capturaEnCurso.set(false);
    page.abrirEdicion(page.filas()[0]);
    page.clearCaptureDraft();
    expect(page.borradorCaptura()).toBe('Texto pendiente');
  });

  it('el micrófono vuelca lo dictado al borrador y el envío sigue el pipeline normal', async () => {
    const entregado: ((texto: string) => void)[] = [];
    const dictado = {
      soportado: true,
      escuchando: signal(false),
      parcial: signal(''),
      fallo: signal<string | null>(null),
      escuchar: vi.fn((callback: (texto: string) => void) => entregado.push(callback)),
      detener: vi.fn(),
      cancelar: vi.fn(),
      remainingSeconds: signal(60),
    };
    const stub = stubPlanilla(respuesta(null), {
      capturarTexto: vi.fn(() => of(RESPUESTA_CAPTURA)),
    });
    const fixture = await montar(stub, dictado);

    const transcript = boton(fixture, 'Dictar');
    transcript.click();
    await fixture.whenStable();
    fixture.detectChanges();

    entregado[0]('prensa 10 con 40'); // el navegador reconoció una frase completa
    fixture.detectChanges();
    const textarea = (fixture.nativeElement as HTMLElement).querySelector(
      'textarea.entrada-captura',
    ) as HTMLTextAreaElement;
    expect(textarea.value).toBe('prensa 10 con 40');

    boton(fixture, 'Agregar a la planilla').click();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(stub.capturarTexto).toHaveBeenCalledWith(1, 'prensa 10 con 40');
  });

  it('dictar de nuevo mientras escucha pide detener en vez de relanzar', async () => {
    const dictado = {
      soportado: true,
      escuchando: signal(true),
      parcial: signal(''),
      fallo: signal<string | null>(null),
      escuchar: vi.fn(),
      detener: vi.fn(),
      cancelar: vi.fn(),
      remainingSeconds: signal(60),
    };
    const fixture = await montar(stubPlanilla(respuesta(null)), dictado);

    boton(fixture, 'Detener').click();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(dictado.detener).toHaveBeenCalledTimes(1);
    expect(dictado.escuchar).not.toHaveBeenCalled();
  });

  it('un navegador sin dictado por voz enseña la ayuda del teclado y no el botón', async () => {
    const fixture = await montar(stubPlanilla(respuesta(null))); // jsdom: sin Web Speech

    expect(texto(fixture)).toContain('Dictado por voz no disponible');
    const botones = [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')];
    expect(botones.some((b) => (b.textContent ?? '').includes('Dictar'))).toBe(false);
  });
});

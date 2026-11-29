import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TrainingHistory } from './training-history';
import { PlanillaApi, PlanillaConfirmadaVista } from '../../core/planilla-api';
import { of, Subject } from 'rxjs';
import { HttpErrorResponse } from '@angular/common/http';

const older: PlanillaConfirmadaVista = { id: 3, alumnoId: 1, sesionId: 1, confirmadaUtc: '2026-11-18T12:00:00Z', filas: [] };
const newer: PlanillaConfirmadaVista = { ...older, id: 4, confirmadaUtc: '2026-11-19T12:00:00Z' };

describe('Mis entrenamientos', () => {
  const originalShowModal = Object.getOwnPropertyDescriptor(HTMLDialogElement.prototype, 'showModal');
  const originalClose = Object.getOwnPropertyDescriptor(HTMLDialogElement.prototype, 'close');
  let fixture: ComponentFixture<TrainingHistory>;
  let dialog: HTMLDialogElement;
  let trigger: HTMLButtonElement;
  let api: { renameTraining: ReturnType<typeof vi.fn>; deleteTraining: ReturnType<typeof vi.fn> };

  beforeEach(async () => {
    Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true, writable: true, value: vi.fn(function (this: HTMLDialogElement) { this.setAttribute('open', ''); }) });
    Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true, writable: true, value: vi.fn(function (this: HTMLDialogElement) { this.removeAttribute('open'); }) });
    api = { renameTraining: vi.fn(() => of({ ...newer, name: 'Entrenamiento de piernas' })), deleteTraining: vi.fn(() => of(undefined)) };
    TestBed.configureTestingModule({ imports: [TrainingHistory], providers: [{ provide: PlanillaApi, useValue: api }] });
    fixture = TestBed.createComponent(TrainingHistory);
    fixture.componentRef.setInput('entries', [older, newer]);
    await fixture.whenStable();
    const host = fixture.nativeElement as HTMLElement;
    dialog = host.querySelector('dialog')!;
    trigger = host.querySelector('.history-trigger')!;
    // JSDOM does not implement native dialog behavior; browser QA covers focus containment.
    dialog.showModal = vi.fn(() => {
      dialog.setAttribute('open', '');
      dialog.querySelector<HTMLButtonElement>('.history-close')!.focus();
    });
    dialog.close = vi.fn(() => {
      dialog.removeAttribute('open');
      dialog.dispatchEvent(new Event('close'));
    });
    fixture.componentInstance.opened.subscribe(() => fixture.componentRef.setInput('isOpen', true));
    fixture.componentInstance.closed.subscribe(() => fixture.componentRef.setInput('isOpen', false));
  });

  afterEach(() => {
    fixture.destroy();
    if (originalShowModal) Object.defineProperty(HTMLDialogElement.prototype, 'showModal', originalShowModal);
    else Reflect.deleteProperty(HTMLDialogElement.prototype, 'showModal');
    if (originalClose) Object.defineProperty(HTMLDialogElement.prototype, 'close', originalClose);
    else Reflect.deleteProperty(HTMLDialogElement.prototype, 'close');
    vi.restoreAllMocks();
  });

  async function open() {
    trigger.focus();
    trigger.click();
    await fixture.whenStable();
    expect(dialog.open).toBe(true);
  }

  async function setFilter(selector: string, value: string) {
    if (!fixture.componentInstance.filtersExpanded()) {
      dialog.querySelector<HTMLButtonElement>('.filters-toggle')!.click();
      await fixture.whenStable();
    }
    const control = dialog.querySelector<HTMLInputElement | HTMLSelectElement>(selector)!;
    control.value = value;
    control.dispatchEvent(new Event(control.tagName === 'SELECT' ? 'change' : 'input'));
    await fixture.whenStable();
  }

  it('inicia con filtros minimizados y conserva búsqueda y resultados al plegarlos', async () => {
    await open();
    const toggle = dialog.querySelector<HTMLButtonElement>('.filters-toggle')!;
    const fields = dialog.querySelector<HTMLElement>('#history-filter-fields')!;
    expect(toggle.getAttribute('aria-controls')).toBe(fields.id);
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(toggle.textContent).toContain('Mostrar filtros');
    expect(fields.hidden).toBe(true);
    expect(dialog.querySelector('.filter-status')).toBeNull();
    await setFilter('#history-search', '#4');
    expect(fields.hidden).toBe(false);
    expect(toggle.textContent).toContain('Minimizar filtros');
    toggle.click();
    await fixture.whenStable();
    expect(fields.hidden).toBe(true);
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(toggle.textContent).toContain('Filtros activos');
    expect(dialog.querySelector('.filter-status')?.textContent).toContain('1 de 2 entrenamientos');
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(1);
    toggle.click();
    await fixture.whenStable();
    expect(dialog.querySelector<HTMLInputElement>('#history-search')?.value).toBe('#4');
    toggle.click();
    await fixture.whenStable();
    dialog.querySelector<HTMLButtonElement>('.filter-status button')!.click();
    await fixture.whenStable();
    expect(fields.hidden).toBe(true);
    expect(toggle.textContent).not.toContain('Filtros activos');
    expect(fixture.componentInstance.search()).toBe('');
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(2);
  });

  it('muestra el conteo real y ordena por fecha sin modificar la entrada', async () => {
    expect(trigger.textContent).toContain('2');
    const rows = [...dialog.querySelectorAll('.history-entry')];
    expect(rows[0].textContent).toContain('Planilla #4');
    expect(rows[1].textContent).toContain('Planilla #3');
    expect(fixture.componentInstance.entries()).toEqual([older, newer]);
    await open();
    expect(trigger.getAttribute('aria-expanded')).toBe('true');
  });

  it.each(['X', 'Escape', 'fondo'])('cierra con %s y devuelve el foco al acceso', async method => {
    await open();
    if (method === 'X') dialog.querySelector<HTMLButtonElement>('.history-close')!.click();
    else if (method === 'Escape') {
      const cancel = new Event('cancel', { cancelable: true });
      dialog.dispatchEvent(cancel);
      expect(cancel.defaultPrevented).toBe(true);
    } else {
      vi.spyOn(dialog, 'getBoundingClientRect').mockReturnValue(new DOMRect(50, 50, 300, 400));
      dialog.dispatchEvent(new MouseEvent('click', { clientX: 100, clientY: 100 }));
      expect(dialog.open).toBe(true);
      dialog.dispatchEvent(new MouseEvent('click', { clientX: 10, clientY: 10 }));
    }
    await fixture.whenStable();
    expect(dialog.open).toBe(false);
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(document.activeElement).toBe(trigger);
  });

  it('selecciona el snapshot exacto y cierra la consulta', async () => {
    const selected = vi.fn();
    fixture.componentInstance.selected.subscribe(selected);
    await open();
    dialog.querySelector<HTMLButtonElement>('.history-entry')!.click();
    await fixture.whenStable();
    expect(selected).toHaveBeenCalledExactlyOnceWith(newer);
    expect(dialog.open).toBe(false);
  });

  it('guarda el nombre normalizado desde el historial y conserva el número y la fecha', async () => {
    const component = fixture.componentInstance;
    component.renamed.subscribe(updated => fixture.componentRef.setInput('entries', [older, updated]));
    await open();
    dialog.querySelector<HTMLButtonElement>('[aria-label="Cambiar nombre de Entrenamiento #4"]')!.click();
    await fixture.whenStable();
    const input = dialog.querySelector<HTMLInputElement>('.name-editor input')!;
    input.value = '  Entrenamiento de piernas  ';
    input.dispatchEvent(new Event('input'));
    dialog.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await fixture.whenStable();
    expect(api.renameTraining).toHaveBeenCalledExactlyOnceWith(4, 'Entrenamiento de piernas');
    const row = dialog.querySelector('.history-entry')!;
    expect(row.textContent).toContain('Entrenamiento de piernas');
    expect(row.textContent).toContain('19 de noviembre de 2026');
    expect(row.textContent).toContain('Planilla #4');
    expect(api.deleteTraining).not.toHaveBeenCalled();
  });

  it('conserva el borrador del nombre cuando falla el guardado y evita envíos simultáneos', async () => {
    const pending = new Subject<PlanillaConfirmadaVista>();
    api.renameTraining.mockReturnValue(pending);
    await open();
    const component = fixture.componentInstance;
    component.editName(newer);
    component.draftName.set('Piernas');
    component.saveName(new Event('submit'), newer);
    component.saveName(new Event('submit'), newer);
    expect(api.renameTraining).toHaveBeenCalledTimes(1);
    pending.error(new HttpErrorResponse({ status: 503, error: { title: 'No pudimos guardar' } }));
    await fixture.whenStable();
    expect(component.editingId()).toBe(4);
    expect(component.draftName()).toBe('Piernas');
    expect(dialog.querySelector('[role="alert"]')!.textContent).toContain('No pudimos guardar');
  });

  it('cancelar la eliminación conserva el registro y confirmar lo quita del contador', async () => {
    const component = fixture.componentInstance;
    component.removed.subscribe(id => fixture.componentRef.setInput('entries', component.entries().filter(entry => entry.id !== id)));
    await open();
    dialog.querySelector<HTMLButtonElement>('[aria-label="Eliminar Entrenamiento #4"]')!.click();
    await fixture.whenStable();
    const confirmation = dialog.querySelector<HTMLDialogElement>('#delete-training-dialog')!;
    expect(confirmation.open).toBe(true);
    confirmation.querySelector<HTMLButtonElement>('.cancel')!.click();
    await fixture.whenStable();
    expect(api.deleteTraining).not.toHaveBeenCalled();
    expect(component.entries()).toHaveLength(2);
    dialog.querySelector<HTMLButtonElement>('[aria-label="Eliminar Entrenamiento #4"]')!.focus();
    component.requestDelete(newer);
    await fixture.whenStable();
    confirmation.querySelector<HTMLButtonElement>('.confirm')!.click();
    await fixture.whenStable();
    expect(api.deleteTraining).toHaveBeenCalledExactlyOnceWith(4);
    expect(dialog.open).toBe(true);
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(1);
    expect(trigger.querySelector('.history-count')!.textContent).toContain('1');
    expect(document.activeElement).toBe(dialog.querySelector('.history-close'));
  });

  it('un error de eliminación conserva la entrada y permite reintentar sin doble envío', async () => {
    const pending = new Subject<void>();
    api.deleteTraining.mockReturnValue(pending);
    await open();
    const component = fixture.componentInstance;
    component.requestDelete(newer);
    await fixture.whenStable();
    component.deleteTraining();
    component.deleteTraining();
    expect(api.deleteTraining).toHaveBeenCalledTimes(1);
    pending.error(new HttpErrorResponse({ status: 503, error: { title: 'No pudimos eliminar' } }));
    await fixture.whenStable();
    expect(component.entries()).toHaveLength(2);
    expect(component.deleting()?.id).toBe(4);
    expect(dialog.querySelector('#delete-training-dialog [role="alert"]')!.textContent).toContain('No pudimos eliminar');
  });

  it('conserva el desplazamiento del fondo aunque el navegador lo cambie al enfocar el diálogo', async () => {
    let scrollTop = 180;
    vi.spyOn(window, 'scrollY', 'get').mockImplementation(() => scrollTop);
    const scroll = vi.spyOn(window, 'scrollTo').mockImplementation((_left, top) => {
      if (typeof top === 'number') scrollTop = top;
    });
    dialog.showModal = vi.fn(() => { dialog.setAttribute('open', ''); scrollTop = 0; });
    await open();
    expect(scrollTop).toBe(180);
    expect(scroll).toHaveBeenCalledWith(0, 180);
    scrollTop = 0;
    dialog.querySelector<HTMLButtonElement>('.history-close')!.click();
    await fixture.whenStable();
    expect(scrollTop).toBe(180);
  });

  it('abre solo la semana más reciente y permite consultar una semana anterior', async () => {
    const prior = { ...older, id: 2, confirmadaUtc: '2026-11-08T12:00:00Z' };
    fixture.componentRef.setInput('entries', [prior, older, newer]);
    await open();
    const toggles = dialog.querySelectorAll<HTMLButtonElement>('.week-toggle');
    expect([...toggles].map(toggle => toggle.getAttribute('aria-expanded'))).toEqual(['true', 'false']);
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(2);
    toggles[1].click();
    await fixture.whenStable();
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(3);
    expect(dialog.querySelector('#history-week-2026-11-02')?.textContent).toContain('Planilla #2');
  });

  it('abre el reporte de la semana completa aunque la búsqueda reduzca la lista', async () => {
    const selected = vi.fn(); fixture.componentInstance.weeklyReport.subscribe(selected);
    await open();
    fixture.componentInstance.updateSearch('#4');
    await fixture.whenStable();
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(1);
    dialog.querySelector<HTMLButtonElement>('.weekly-report-link')!.click();
    expect(selected).toHaveBeenCalledExactlyOnceWith('2026-11-16');
    expect(dialog.open).toBe(false);
  });

  it('busca sin distinguir acentos y combina nombre con semana, conservando el contador total', async () => {
    const prior = { ...older, id: 2, name: 'Espalda y bíceps', confirmadaUtc: '2026-11-08T12:00:00Z' };
    fixture.componentRef.setInput('entries', [prior, { ...newer, name: 'Espalda y bíceps' }, older]);
    await open();
    await setFilter('#history-search', '  BICEPS espalda ');
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(2);
    expect(dialog.querySelector('.filter-status')?.textContent).toContain('2 de 3 entrenamientos');
    expect(trigger.querySelector('.history-count')?.textContent).toContain('3');
    const select = dialog.querySelector<HTMLSelectElement>('#history-week')!;
    select.value = '2026-11-02';
    select.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(1);
    expect(dialog.querySelector('.history-entry')?.textContent).toContain('Planilla #2');
    const selected = vi.fn();
    fixture.componentInstance.selected.subscribe(selected);
    dialog.querySelector<HTMLButtonElement>('.history-entry')!.click();
    expect(selected).toHaveBeenCalledExactlyOnceWith(prior);
  });

  it('busca por nombre, informa ausencia de resultados y limpia los filtros', async () => {
    fixture.componentRef.setInput('entries', [{ ...older, name: 'Espalda' }, { ...newer, name: 'Piernas' }]);
    await open();
    expect(dialog.querySelector('#history-search')?.getAttribute('placeholder')).toBe('Nombre del entrenamiento');
    fixture.componentInstance.updateSearch('Piernas');
    await fixture.whenStable();
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(1);
    fixture.componentInstance.updateSearch('inexistente');
    await fixture.whenStable();
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(0);
    expect(dialog.textContent).toContain('No encontramos entrenamientos');
    dialog.querySelector<HTMLButtonElement>('.filter-status button')!.click();
    await fixture.whenStable();
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(2);
    expect(fixture.componentInstance.search()).toBe('');
  });

  it('distingue nombres repetidos por día puntual e incluye todas las horas de Argentina', async () => {
    const plans = ['2026-11-19T02:59:59Z', '2026-11-19T03:00:00Z', '2026-11-20T02:59:59Z',
      '2026-11-20T03:00:00Z', '2026-11-12T15:00:00Z'].map((confirmadaUtc, index) => ({
      ...newer, id: 10 + index, name: 'Entrenamiento de piernas', confirmadaUtc,
    }));
    fixture.componentRef.setInput('entries', plans);
    await open();
    await setFilter('#history-search', 'piernas');
    await setFilter('#history-date-mode', 'day');
    await setFilter('#history-date-from', '2026-11-19');
    const rows = [...dialog.querySelectorAll('.history-entry')];
    expect(rows).toHaveLength(2);
    expect(rows.map(row => row.textContent)).toEqual([
      expect.stringContaining('Planilla #12'), expect.stringContaining('Planilla #11'),
    ]);
    expect(dialog.querySelector('.filter-status')?.textContent).toContain('2 de 5 entrenamientos');
    expect(fixture.componentInstance.entries()).toBe(plans);
  });

  it('combina rangos inclusivos con nombre y semana y admite un solo extremo', async () => {
    const plans = ['2026-11-08', '2026-11-18', '2026-11-19', '2026-11-26'].map((day, index) => ({
      ...newer, id: index + 10, name: 'Entrenamiento de piernas', confirmadaUtc: `${day}T15:00:00Z`,
    }));
    fixture.componentRef.setInput('entries', plans);
    await open();
    await setFilter('#history-search', 'piernas');
    await setFilter('#history-date-mode', 'range');
    await setFilter('#history-date-from', '2026-11-18');
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(3);
    await setFilter('#history-date-to', '2026-11-26');
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(3);
    await setFilter('#history-week', '2026-11-16');
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(2);
    await setFilter('#history-week', '');
    await setFilter('#history-date-from', '');
    await setFilter('#history-date-to', '2026-11-18');
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(2);
  });

  it('informa rangos invertidos, permite corregirlos y restablece todos los filtros', async () => {
    await open();
    await setFilter('#history-date-mode', 'range');
    await setFilter('#history-date-from', '2026-11-20');
    await setFilter('#history-date-to', '2026-11-18');
    dialog.querySelector<HTMLButtonElement>('.filters-toggle')!.click();
    await fixture.whenStable();
    expect(dialog.querySelector<HTMLElement>('#history-filter-fields')?.hidden).toBe(true);
    expect(dialog.querySelector('#history-filter-fields #history-date-error')).toBeNull();
    expect(dialog.querySelector('#history-date-error')?.textContent).toContain('anterior o igual');
    expect(dialog.querySelector('#history-date-from')?.getAttribute('aria-invalid')).toBe('true');
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(0);
    expect(dialog.textContent).not.toContain('No encontramos entrenamientos');
    await setFilter('#history-date-from', '2026-11-18');
    await setFilter('#history-date-to', '2026-11-19');
    expect(dialog.querySelector('#history-date-error')).toBeNull();
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(2);
    await setFilter('#history-week', '2026-11-16');
    await setFilter('#history-search', 'Entrenamiento');
    dialog.querySelector<HTMLButtonElement>('.filter-status button')!.click();
    await fixture.whenStable();
    const component = fixture.componentInstance;
    expect([component.search(), component.selectedWeek(), component.dateFrom(), component.dateTo()]).toEqual(['', '', '', '']);
    expect(component.dateMode()).toBe('all');
    expect(dialog.querySelector('#history-date-from')).toBeNull();
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(2);
  });

  it('limpia fechas al cambiar de modo y protege los filtros de fecha durante edición y guardado', async () => {
    await open();
    await setFilter('#history-date-mode', 'range');
    await setFilter('#history-date-from', '2026-11-18');
    await setFilter('#history-date-to', '2026-11-19');
    await setFilter('#history-date-mode', 'day');
    const component = fixture.componentInstance;
    expect([component.dateFrom(), component.dateTo()]).toEqual(['', '']);
    await setFilter('#history-date-from', '2026-11-19');
    component.editName(newer);
    component.changeDateMode('all');
    component.filterDate('from', '2026-11-18');
    component.clearFilters();
    await fixture.whenStable();
    expect(component.dateMode()).toBe('day');
    expect(component.dateFrom()).toBe('2026-11-19');
    expect(dialog.querySelector<HTMLInputElement>('#history-date-from')?.disabled).toBe(true);
    component.cancelRename();
    component.saving.set(true);
    component.changeDateMode('all');
    component.filterDate('from', '2026-11-18');
    expect(component.dateMode()).toBe('day');
    expect(component.dateFrom()).toBe('2026-11-19');
  });

  it('protege el borrador del nombre al filtrar o plegar y recupera una semana eliminada', async () => {
    await open();
    const component = fixture.componentInstance;
    component.editName(newer);
    component.draftName.set('Nombre pendiente');
    component.updateSearch('otro');
    component.filterWeek('2026-11-02');
    component.toggleWeek('2026-11-16');
    await fixture.whenStable();
    expect(component.search()).toBe('');
    expect(component.selectedWeek()).toBe('');
    expect(component.weekIsExpanded('2026-11-16')).toBe(true);
    expect(component.draftName()).toBe('Nombre pendiente');
    expect(dialog.querySelector<HTMLInputElement>('#history-search')?.disabled).toBe(true);
    component.cancelRename();
    component.filterWeek('2026-11-16');
    fixture.componentRef.setInput('entries', [{ ...older, confirmadaUtc: '2026-11-08T12:00:00Z' }]);
    await fixture.whenStable();
    expect(component.selectedWeek()).toBe('');
    expect(dialog.querySelector('.history-entry')?.textContent).toContain('Planilla #3');
  });

  it('distingue carga, error con reintento y lista vacía sin anunciar datos incorrectos', async () => {
    fixture.componentRef.setInput('loading', true);
    await fixture.whenStable();
    expect(dialog.querySelector('[role="status"]')?.textContent).toContain('Cargando');
    expect(trigger.querySelector('.history-count')).toBeNull();
    fixture.componentRef.setInput('loading', false);
    fixture.componentRef.setInput('error', 'No pudimos cargar tus entrenamientos.');
    await fixture.whenStable();
    expect(dialog.querySelector('[role="alert"]')?.textContent).toContain('No pudimos cargar');
    expect(trigger.querySelector('.history-count')).toBeNull();
    const retry = vi.fn();
    fixture.componentInstance.retry.subscribe(retry);
    dialog.querySelector<HTMLButtonElement>('.history-retry')!.click();
    expect(retry).toHaveBeenCalledOnce();
    fixture.componentRef.setInput('error', null);
    fixture.componentRef.setInput('entries', []);
    await fixture.whenStable();
    expect(trigger.querySelector('.history-count')?.textContent).toContain('0');
    expect(dialog.textContent).toContain('Cuando confirmes una planilla');
    expect(dialog.querySelectorAll('.history-entry')).toHaveLength(0);
  });
});

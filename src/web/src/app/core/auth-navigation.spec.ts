import { Component, signal } from '@angular/core';
import { Location } from '@angular/common';
import { provideLocationMocks, SpyLocation } from '@angular/common/testing';
import { TestBed } from '@angular/core/testing';
import { NavigationEnd, NavigationSkipped, provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { filter, firstValueFrom, of, Subject, tap, throwError } from 'rxjs';
import { routes } from '../app.routes';
import { Account, AuthApi, signOut } from './auth-api';
import { AuthPage } from '../features/auth/auth-page';

@Component({ selector: 'app-navigation-menu-stub', template: 'Mi entrenamiento' })
class MenuPage {
  draft = 'Texto pendiente';
  canLeave = vi.fn(() => Promise.resolve(true));
}

@Component({ selector: 'app-navigation-agreement-stub', template: 'Acuerdo' })
class AgreementPageStub {}

describe('Navegación con sesión activa', () => {
  const account: Account = { studentId: 2, name: 'QA', email: 'qa@example.test', agreementAccepted: true };
  const auth = { account: signal<Account | null>(null), load: vi.fn(), login: vi.fn(), register: vi.fn(), logout: vi.fn() };

  beforeEach(() => {
    vi.resetAllMocks();
    auth.account.set(null);
    auth.load.mockImplementation(() => of(auth.account()));
    auth.logout.mockImplementation(() => of(undefined).pipe(tap(() => auth.account.set(null))));
    TestBed.configureTestingModule({ providers: [
      { provide: AuthApi, useValue: auth },
      provideLocationMocks(),
      provideRouter(routes.map(route => route.path === '' ? { ...route, loadComponent: async () => MenuPage }
        : route.path === 'acuerdo-qa' ? { ...route, loadComponent: async () => AgreementPageStub } : route)),
    ] });
  });

  it.each(['/login', '/registro'])('redirige %s al menú al recuperar una sesión del servidor', async path => {
    auth.load.mockImplementation(() => of(account).pipe(tap(value => auth.account.set(value))));
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(path, MenuPage);
    expect(TestBed.inject(Router).url).toBe('/');
    expect(harness.routeNativeElement?.textContent).toContain('Mi entrenamiento');
  });

  it('volver al login desde el historial conserva el menú y su borrador', async () => {
    const harness = await RouterTestingHarness.create('/login');
    auth.account.set(account);
    const menu = await harness.navigateByUrl('/', MenuPage);
    const router = TestBed.inject(Router);
    router.setUpLocationChangeListener();
    const location = TestBed.inject(Location) as SpyLocation;
    const settled = firstValueFrom(router.events.pipe(filter(event => event instanceof NavigationEnd || event instanceof NavigationSkipped)));
    location.back();
    await settled;
    await harness.fixture.whenStable();
    expect(router.url).toBe('/');
    expect(location.path()).toBe('/');
    expect(harness.routeDebugElement?.componentInstance).toBe(menu);
    expect(menu.draft).toBe('Texto pendiente');
    expect(auth.logout).not.toHaveBeenCalled();
  });

  it('reemplaza el login tras ingresar y no lo agrega al historial', async () => {
    const harness = await RouterTestingHarness.create('/login');
    const location = TestBed.inject(Location) as SpyLocation;
    const replace = vi.spyOn(location, 'replaceState');
    auth.login.mockImplementation(() => of(account).pipe(tap(value => auth.account.set(value))));
    const page = await harness.navigateByUrl('/login', AuthPage);
    page.email = account.email; page.password = 'una frase de prueba'; page.submit();
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/');
    expect(replace).toHaveBeenCalled();
  });

  it('mantiene el requisito de acuerdo al volver al login', async () => {
    auth.account.set({ ...account, agreementAccepted: false });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/login', AgreementPageStub);
    expect(TestBed.inject(Router).url).toBe('/acuerdo-qa');
  });

  it('permite el login con sesión vencida aunque exista una identidad local antigua', async () => {
    auth.account.set(account);
    auth.load.mockImplementation(() => of(null).pipe(tap(() => auth.account.set(null))));
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/login', AuthPage);
    expect(TestBed.inject(Router).url).toBe('/login');
  });

  it('cancelar la salida por un borrador conserva la sesión', async () => {
    auth.account.set(account);
    const harness = await RouterTestingHarness.create();
    const menu = await harness.navigateByUrl('/', MenuPage);
    menu.canLeave.mockResolvedValue(false);
    await signOut(TestBed.inject(Router));
    expect(auth.logout).not.toHaveBeenCalled();
    expect(TestBed.inject(Router).url).toBe('/');
    expect(auth.account()).toBe(account);
  });

  it('el cierre explícito espera la revocación antes de mostrar el login', async () => {
    auth.account.set(account);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/', MenuPage);
    const pending = new Subject<void>();
    auth.logout.mockReturnValue(pending.pipe(tap(() => auth.account.set(null))));
    const leaving = signOut(TestBed.inject(Router));
    await vi.waitFor(() => expect(auth.logout).toHaveBeenCalledOnce());
    expect(harness.routeDebugElement?.componentInstance).toBeInstanceOf(MenuPage);
    pending.next(); pending.complete();
    await leaving;
    expect(TestBed.inject(Router).url).toBe('/login');
    expect(auth.account()).toBeNull();
    expect((TestBed.inject(Location).getState() as Record<string, unknown>)['info']).toBeUndefined();
  });

  it('rechazar el acuerdo permite cerrar sesión sin volver al acuerdo', async () => {
    auth.account.set({ ...account, agreementAccepted: false });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/acuerdo-qa', AgreementPageStub);
    await signOut(TestBed.inject(Router));
    expect(TestBed.inject(Router).url).toBe('/login');
    expect(auth.logout).toHaveBeenCalledOnce();
    expect(auth.account()).toBeNull();
  });

  it('un error al cerrar sesión conserva la pantalla y permite reintentar', async () => {
    auth.account.set(account);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/', MenuPage);
    auth.logout.mockReturnValue(throwError(() => new Error('Sin conexión')));
    await expect(signOut(TestBed.inject(Router))).rejects.toThrow('Sin conexión');
    expect(TestBed.inject(Router).url).toBe('/');
    expect(harness.routeDebugElement?.componentInstance).toBeInstanceOf(MenuPage);
    expect(auth.account()).toBe(account);
  });
});

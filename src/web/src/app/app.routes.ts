import { inject } from '@angular/core';
import type { Routes } from '@angular/router';
import { AuthApi, requireAccount, requireGuest } from './core/auth-api';
import type { PlanillaPage } from './features/planilla/planilla-page';
import type { RoutinesPage } from './features/routines/routines-page';

export const routes: Routes = [
  {
    path: 'legal/confidencialidad', data: { preview: true }, title: 'WorkoutAgentic · Acuerdo',
    loadComponent: () => import('./features/legal/agreement-page').then(m => m.AgreementPage),
  },
  {
    path: 'acuerdo-qa', canActivate: [requireAccount], data: { allowWithoutAgreement: true },
    title: 'WorkoutAgentic · Acuerdo',
    loadComponent: () => import('./features/legal/agreement-page').then(m => m.AgreementPage),
  },
  ...([
    ['login', 'login'], ['registro', 'register'], ['recuperar-clave', 'forgot'], ['restablecer-clave', 'reset'],
    ['solicitar-acceso', 'request'],
  ] as const).map(([path, mode]) => ({
    path, data: { mode }, title: 'WorkoutAgentic · Cuenta',
    canActivate: mode === 'login' || mode === 'register' ? [requireGuest] : [],
    loadComponent: () => import('./features/auth/auth-page').then(m => m.AuthPage),
  })),
  {
    path: 'rutinas', canActivate: [requireAccount], title: 'WorkoutAgentic · Mis rutinas',
    loadComponent: () => import('./features/routines/routines-page').then(m => m.RoutinesPage),
    canDeactivate: [(component: RoutinesPage) => component.canLeave()],
  },
  {
    path: 'rutinas/:routineId', canActivate: [requireAccount], title: 'WorkoutAgentic · Mi rutina',
    loadComponent: () => import('./features/routines/routines-page').then(m => m.RoutinesPage),
    canDeactivate: [(component: RoutinesPage) => component.canLeave()],
  },
  {
    path: '', pathMatch: 'full', canActivate: [requireAccount],
    resolve: { alumnoId: () => inject(AuthApi).account()!.studentId },
    loadComponent: () => import('./features/planilla/planilla-page').then(m => m.PlanillaPage),
    title: 'WorkoutAgentic · Planilla',
    canDeactivate: [(component: PlanillaPage) => component.canLeave()],
  },
  { path: 'alumno/:alumnoId/planilla', redirectTo: '' },
  { path: '**', redirectTo: '' },
];

import { Injectable } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class StudentNavigation {
  landing(studentId: number | undefined): string {
    try { return localStorage.getItem(`workout-view:${studentId}`) === 'routines' ? '/rutinas' : '/'; }
    catch { return '/'; }
  }

  remember(studentId: number, url: string): void {
    const path = url.split(/[?#]/)[0];
    if (path !== '/' && !path.startsWith('/rutinas')) return;
    try { localStorage.setItem(`workout-view:${studentId}`, path.startsWith('/rutinas') ? 'routines' : 'training'); }
    catch { /* Navigation still works when storage is unavailable. */ }
  }
}

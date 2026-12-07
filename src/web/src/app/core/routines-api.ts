import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { AuthApi } from './auth-api';

export interface RoutineCellStyle {
  background: string | null; color: string | null; bold: boolean; italic: boolean;
  fontSize: number; align: string; fontFamily?: string | null;
  borderTop?: string | null; borderRight?: string | null; borderBottom?: string | null; borderLeft?: string | null;
}
export interface RoutineCell { id: string; row: number; column: number; rowSpan: number; columnSpan: number; text: string; style: RoutineCellStyle }
export interface RoutineSheet { id: string; name: string; columnWidths: number[]; rowHeights: number[]; cells: RoutineCell[] }
export interface RoutineLayout { sheets: RoutineSheet[]; warnings: string[] }
export interface RoutineView { id: number; name: string; fileName: string; confirmed: boolean; layout: RoutineLayout; exerciseIds: string[] }
export interface RoutineSummary { id: number; name: string; fileName: string; createdUtc: string; exerciseCount: number }
export interface RoutineNote { exerciseId: string; weekStart: string; text: string; revision: string; updatedUtc: string }

@Injectable({ providedIn: 'root' })
export class RoutinesApi {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthApi);
  private get url() { return `/api/rutinas/${this.auth.account()?.studentId ?? 0}`; }
  list() { return this.http.get<RoutineSummary[]>(this.url); }
  get(id: number) { return this.http.get<RoutineView>(`${this.url}/${id}`); }
  upload(file: File) {
    const form = new FormData(); form.append('file', file);
    return this.http.post<RoutineView>(`${this.url}/archivo`, form, { observe: 'events', reportProgress: true });
  }
  drive(url: string) { return this.http.post<RoutineView>(`${this.url}/drive`, { url }); }
  confirm(id: number, name: string, exerciseIds: string[]) {
    return this.http.post<RoutineView>(`${this.url}/${id}/confirmar`, { name, exerciseIds });
  }
  discard(id: number) { return this.http.delete<void>(`${this.url}/${id}/borrador`); }
  enableExercises(id: number, exerciseIds: string[]) {
    return this.http.put<RoutineView>(`${this.url}/${id}/ejercicios`, { exerciseIds });
  }
  originalUrl(id: number) { return `${this.url}/${id}/original`; }
  weeks(id: number) { return this.http.get<string[]>(`${this.url}/${id}/semanas`); }
  notes(id: number, week: string) { return this.http.get<RoutineNote[]>(`${this.url}/${id}/semanas/${week}`); }
  save(id: number, week: string, exerciseId: string, text: string, revision: string | null) {
    return this.http.put<RoutineNote>(`${this.url}/${id}/semanas/${week}/${encodeURIComponent(exerciseId)}`, { text, revision });
  }
}

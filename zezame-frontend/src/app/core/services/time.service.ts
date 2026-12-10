import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { environment } from '../../../environments/environment';
import { BehaviorSubject, Observable, tap, shareReplay, map, distinctUntilChanged } from 'rxjs';
import { EntryAudit, PendingCorrection, TimeEntry } from '../models';
import { SignalRService } from './signalR.service';
import { AuthService } from './auth.service';

@Injectable({ providedIn: 'root' })
export class TimeService {
  private http = inject(HttpClient);
  private hub = inject(SignalRService);
  private auth = inject(AuthService);
  private api = environment.apiUrl;

  private listCache = new Map<string, Observable<TimeEntry[]>>();

  // ✅ ÚNICA fuente de verdad
  private currentSubject = new BehaviorSubject<TimeEntry | null>(null);
  current$ = this.currentSubject.asObservable();

  constructor() {
    // Las cachés son de un usuario concreto: al cerrar sesión o cambiar de usuario
    // se vacían, para que nadie vea los datos de la sesión anterior.
    this.auth.currentUser$
      .pipe(
        map((u) => u?.id ?? null),
        distinctUntilChanged(),
      )
      .subscribe((userId) => {
        this.listCache.clear();
        this.currentSubject.next(null);
        if (userId) this.syncCurrent();
      });
    this.hub.onTimerStarted(() => this.syncCurrent());
    this.hub.onTimerPaused(() => this.syncCurrent());
    this.hub.onTimerResumed(() => this.syncCurrent());
    this.hub.onTimerStopped(() => this.currentSubject.next(null));
  }

  // ===============================
  // SYNC
  // ===============================

  private syncCurrent(): void {
    const { from, to } = this.todayRange();

    const params = new HttpParams().set('from', from.toISOString()).set('to', to.toISOString());

    this.http.get<TimeEntry[]>(`${this.api}/timeEntries`, { params }).subscribe((list) => {
      const active = list.find((e) => !e.endTime) ?? null;
      this.currentSubject.next(active);
    });
  }

  // ===============================
  // API
  // ===============================

  // Entradas de hoy usando el MISMO rango que invalidateTodayCache,
  // para que la caché se invalide correctamente en cada transición.
  listToday(): Observable<TimeEntry[]> {
    const { from, to } = this.todayRange();
    return this.list(from, to);
  }

  list(from: Date, to: Date): Observable<TimeEntry[]> {
    const key = `${from.toISOString()}_${to.toISOString()}`;

    if (!this.listCache.has(key)) {
      const params = new HttpParams().set('from', from.toISOString()).set('to', to.toISOString());

      this.listCache.set(
        key,
        this.http.get<TimeEntry[]>(`${this.api}/timeEntries`, { params }).pipe(shareReplay(1)),
      );
    }

    return this.listCache.get(key)!;
  }

  // Crea una entrada manual (con inicio y fin explícitos) — usado en el calendario
  createManual(body: {
    startTime: string;
    endTime: string;
    description?: string | null;
    projectId?: string | null;
    activityId?: string | null;
    reason?: string | null;
  }): Observable<TimeEntry | PendingCorrection> {
    this.invalidateTodayCache();
    return this.http.post<TimeEntry | PendingCorrection>(`${this.api}/timeEntries/createManual`, body);
  }

  /** Corrige un registro cerrado. El motivo es obligatorio y queda en el historial. */
  update(
    id: string,
    body: {
      startTime: string;
      endTime: string;
      description?: string | null;
      projectId?: string | null;
      activityId?: string | null;
      reason: string;
    },
  ): Observable<TimeEntry | PendingCorrection> {
    this.invalidateTodayCache();
    return this.http.put<TimeEntry | PendingCorrection>(`${this.api}/timeEntries/${id}`, body);
  }

  /** Borra un registro cerrado indicando el motivo. */
  remove(id: string, reason: string): Observable<PendingCorrection | null> {
    this.invalidateTodayCache();
    return this.http.delete<PendingCorrection | null>(`${this.api}/timeEntries/${id}`, { body: { reason } });
  }

  /** BL-31: horas con el temporizador abierto a partir de las que se avisa. */
  reminders(): Observable<{ forgottenTimerHours: number }> {
    return this.http.get<{ forgottenTimerHours: number }>(`${this.api}/timeEntries/reminders`);
  }

  /** Historial de cambios de un registro. */
  history(id: string): Observable<EntryAudit[]> {
    return this.http.get<EntryAudit[]>(`${this.api}/timeEntries/${id}/history`);
  }

  start(description?: string, projectId?: string, activityId?: string): Observable<void> {
    this.invalidateTodayCache();
    return this.http
      .post<void>(`${this.api}/timeEntries/start`, { description, projectId, activityId })
      .pipe(tap(() => this.syncCurrent()));
  }

  pause(): Observable<TimeEntry> {
    this.invalidateTodayCache();
    return this.http
      .post<TimeEntry>(`${this.api}/timeEntries/pause`, {})
      .pipe(tap((entry) => this.currentSubject.next(entry)));
  }

  resume(): Observable<TimeEntry> {
    this.invalidateTodayCache();
    return this.http
      .post<TimeEntry>(`${this.api}/timeEntries/resume`, {})
      .pipe(tap((entry) => this.currentSubject.next(entry)));
  }

  stop(): Observable<void> {
    this.invalidateTodayCache();
    const id = this.currentSubject.value?.id;
    if (!id) throw new Error('No hay entrada activa');

    return this.http
      .patch<void>(`${this.api}/timeEntries/stop`, { id })
      .pipe(tap(() => this.currentSubject.next(null)));
  }

  // ===============================
  // HELPERS
  // ===============================

  private todayRange() {
    const from = new Date();
    from.setHours(0, 0, 0, 0);

    const to = new Date();
    to.setHours(23, 59, 59, 999);

    return { from, to };
  }

  // Cualquier cambio de registro afecta a hoy, a la semana y al mes: se vacía toda la caché.
  private invalidateTodayCache() {
    this.listCache.clear();
  }
}

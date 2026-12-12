import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable, Subject, tap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AppNotification, NotificationBulkAction, NotificationCategory, NotificationPage } from '../models';

export interface NotificationQuery {
  page?: number;
  pageSize?: number;
  unread?: boolean;
  category?: NotificationCategory | null;
}

@Injectable({ providedIn: 'root' })
export class NotificationService {
  private http = inject(HttpClient);
  private api = environment.apiUrl;

  /** Avisa cuando cambia el estado de alguna notificación (la campana refresca su contador). */
  readonly changed = new Subject<void>();

  list(): Observable<AppNotification[]> {
    return this.http.get<AppNotification[]>(`${this.api}/notifications`);
  }

  /** Página de notificaciones con filtros (sin leer, tipo). */
  page(q: NotificationQuery = {}): Observable<NotificationPage> {
    let params = new HttpParams().set('page', q.page ?? 1).set('pageSize', q.pageSize ?? 20);
    if (q.unread) params = params.set('unread', true);
    if (q.category) params = params.set('category', q.category);
    return this.http.get<NotificationPage>(`${this.api}/notifications/page`, { params });
  }

  unreadCount(): Observable<number> {
    return this.http.get<number>(`${this.api}/notifications/unread-count`);
  }

  markRead(id: string): Observable<void> {
    return this.http.patch<void>(`${this.api}/notifications/${id}/read`, {}).pipe(tap(() => this.changed.next()));
  }

  markUnread(id: string): Observable<void> {
    return this.http.patch<void>(`${this.api}/notifications/${id}/unread`, {}).pipe(tap(() => this.changed.next()));
  }

  markAllRead(): Observable<number> {
    return this.http.post<number>(`${this.api}/notifications/read-all`, {}).pipe(tap(() => this.changed.next()));
  }

  /** Marca como leídas o no leídas, o borra, varias a la vez. Devuelve cuántas cambiaron. */
  bulk(action: NotificationBulkAction, ids: string[]): Observable<number> {
    return this.http
      .post<number>(`${this.api}/notifications/bulk`, { action, ids })
      .pipe(tap(() => this.changed.next()));
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.api}/notifications/${id}`).pipe(tap(() => this.changed.next()));
  }
}

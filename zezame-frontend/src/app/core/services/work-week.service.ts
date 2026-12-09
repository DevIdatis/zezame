import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { OrganizationWorkWeek, WorkWeek } from '../models';

export const WEEKDAY_NAMES = ['Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado', 'Domingo'];

/** Índice de la jornada (0 = lunes … 6 = domingo) de una fecha. */
export function weekdayIndex(date: Date): number {
  return (date.getDay() + 6) % 7;
}

/** Jornada prevista (objetivos de horas) de la organización y de cada persona. */
@Injectable({ providedIn: 'root' })
export class WorkWeekService {
  private http = inject(HttpClient);
  private api = `${environment.apiUrl}/work-week`;

  mine(): Observable<WorkWeek> {
    return this.http.get<WorkWeek>(`${this.api}/me`);
  }

  organization(): Observable<OrganizationWorkWeek> {
    return this.http.get<OrganizationWorkWeek>(`${this.api}/organization`);
  }

  setOrganization(days: number[]): Observable<OrganizationWorkWeek> {
    return this.http.put<OrganizationWorkWeek>(`${this.api}/organization`, { days });
  }

  forUser(userId: string): Observable<WorkWeek> {
    return this.http.get<WorkWeek>(`${this.api}/users/${userId}`);
  }

  /** `null` quita la jornada propia: la persona vuelve a heredar la de la organización. */
  setForUser(userId: string, days: number[] | null): Observable<WorkWeek> {
    return this.http.put<WorkWeek>(`${this.api}/users/${userId}`, { days });
  }
}

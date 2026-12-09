import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Activity, ActivityStatus, CreateActivityRequest, UpdateActivityRequest } from '../models';

@Injectable({ providedIn: 'root' })
export class ActivityService {
  private http = inject(HttpClient);
  private api = environment.apiUrl;

  /** Tareas asignadas a mí (de todos mis proyectos). */
  mine(): Observable<Activity[]> {
    return this.http.get<Activity[]>(`${this.api}/activities/my`);
  }

  byProject(projectId: string): Observable<Activity[]> {
    return this.http.get<Activity[]>(`${this.api}/activities/by-project/${projectId}`);
  }

  create(body: CreateActivityRequest): Observable<Activity> {
    return this.http.post<Activity>(`${this.api}/activities`, body);
  }

  update(id: string, body: UpdateActivityRequest): Observable<Activity> {
    return this.http.put<Activity>(`${this.api}/activities/${id}`, body);
  }

  /** Lo puede cambiar quien gestiona el proyecto y la persona asignada. */
  setStatus(id: string, status: ActivityStatus): Observable<Activity> {
    return this.http.patch<Activity>(`${this.api}/activities/${id}/status`, { status });
  }

  /** 409 si la tarea tiene horas registradas: hay que cancelarla. */
  remove(id: string): Observable<void> {
    return this.http.delete<void>(`${this.api}/activities/${id}`);
  }
}

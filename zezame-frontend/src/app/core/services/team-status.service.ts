import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { TeamStatus } from '../models';

/** Estado del equipo en tiempo real (BL-29): solo Owner, Admin y Manager. */
@Injectable({ providedIn: 'root' })
export class TeamStatusService {
  private http = inject(HttpClient);

  get(): Observable<TeamStatus[]> {
    return this.http.get<TeamStatus[]>(`${environment.apiUrl}/team/status`);
  }
}

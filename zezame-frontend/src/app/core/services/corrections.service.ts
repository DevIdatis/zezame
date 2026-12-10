import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { CorrectionRequest } from '../models';

/** BL-30: aprobación de correcciones de registros de tiempo. */
@Injectable({ providedIn: 'root' })
export class CorrectionsService {
  private http = inject(HttpClient);
  private api = `${environment.apiUrl}/corrections`;

  /** ¿Exige la organización aprobar las correcciones? */
  settings(): Observable<{ requireApproval: boolean }> {
    return this.http.get<{ requireApproval: boolean }>(`${this.api}/settings`);
  }

  /** Solo Owner y Admin. */
  setRequireApproval(requireApproval: boolean): Observable<{ requireApproval: boolean }> {
    return this.http.put<{ requireApproval: boolean }>(`${this.api}/settings`, { requireApproval });
  }

  mine(): Observable<CorrectionRequest[]> {
    return this.http.get<CorrectionRequest[]>(`${this.api}/mine`);
  }

  /** Pendientes que puede revisar la persona actual (nunca las suyas). */
  pending(): Observable<CorrectionRequest[]> {
    return this.http.get<CorrectionRequest[]>(`${this.api}/pending`);
  }

  approve(id: string, comment?: string): Observable<CorrectionRequest> {
    return this.http.post<CorrectionRequest>(`${this.api}/${id}/approve`, { comment: comment || null });
  }

  reject(id: string, comment: string): Observable<CorrectionRequest> {
    return this.http.post<CorrectionRequest>(`${this.api}/${id}/reject`, { comment });
  }

  cancel(id: string): Observable<CorrectionRequest> {
    return this.http.post<CorrectionRequest>(`${this.api}/${id}/cancel`, {});
  }
}

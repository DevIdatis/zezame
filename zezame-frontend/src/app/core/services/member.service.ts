import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AccountRemoval, AssignableRole, Member, SeatUsage } from '../models';

/** Personas de la organización. Las reglas de permisos las aplica el backend. */
@Injectable({ providedIn: 'root' })
export class MemberService {
  private readonly http = inject(HttpClient);
  private readonly api = `${environment.apiUrl}/members`;

  list(): Observable<Member[]> {
    return this.http.get<Member[]>(this.api);
  }

  seats(): Observable<SeatUsage> {
    return this.http.get<SeatUsage>(`${this.api}/seats`);
  }

  changeRole(id: string, role: AssignableRole): Observable<Member> {
    return this.http.put<Member>(`${this.api}/${id}/role`, { role });
  }

  deactivate(id: string): Observable<Member> {
    return this.http.post<Member>(`${this.api}/${id}/deactivate`, {});
  }

  /** BL-32: quita la verificación en dos pasos (perdió el móvil y los códigos). */
  resetTwoFactor(id: string): Observable<Member> {
    return this.http.delete<Member>(`${this.api}/${id}/two-factor`);
  }

  reactivate(id: string): Observable<Member> {
    return this.http.post<Member>(`${this.api}/${id}/reactivate`, {});
  }

  /** Baja definitiva (RGPD). anonymizeNow: no conservar el nombre con su registro de jornada. */
  remove(id: string, anonymizeNow: boolean): Observable<AccountRemoval> {
    return this.http.delete<AccountRemoval>(`${this.api}/${id}`, { params: { anonymizeNow } });
  }

  transferOwnership(newOwnerId: string): Observable<void> {
    return this.http.post<void>(`${this.api}/transfer-ownership`, { newOwnerId });
  }
}

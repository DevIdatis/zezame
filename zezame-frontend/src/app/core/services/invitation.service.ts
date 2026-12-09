import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CreateInvitationRequest,
  Invitation,
  InvitationPreview,
  InvitationSendResult,
} from '../models';

@Injectable({ providedIn: 'root' })
export class InvitationService {
  private readonly http = inject(HttpClient);
  private readonly api = environment.apiUrl;

  list(): Observable<Invitation[]> {
    return this.http.get<Invitation[]>(`${this.api}/invitations`);
  }

  create(body: CreateInvitationRequest): Observable<InvitationSendResult> {
    return this.http.post<InvitationSendResult>(`${this.api}/invitations`, body);
  }

  revoke(id: string): Observable<void> {
    return this.http.post<void>(`${this.api}/invitations/${id}/revoke`, {});
  }

  resend(id: string): Observable<InvitationSendResult> {
    return this.http.post<InvitationSendResult>(`${this.api}/invitations/${id}/resend`, {});
  }

  /** Anónimo: datos de la invitación para la pantalla de aceptación (token en el cuerpo). */
  preview(token: string): Observable<InvitationPreview> {
    return this.http.post<InvitationPreview>(`${this.api}/auth/invitation-preview`, { token });
  }
}

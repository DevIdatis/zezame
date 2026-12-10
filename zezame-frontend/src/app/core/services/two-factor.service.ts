import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { TwoFactorSetup, TwoFactorStatus } from '../models';

/** BL-32: mi verificación en dos pasos (TOTP). */
@Injectable({ providedIn: 'root' })
export class TwoFactorService {
  private http = inject(HttpClient);
  private api = `${environment.apiUrl}/users/me/two-factor`;

  status(): Observable<TwoFactorStatus> {
    return this.http.get<TwoFactorStatus>(this.api);
  }

  setup(password: string): Observable<TwoFactorSetup> {
    return this.http.post<TwoFactorSetup>(`${this.api}/setup`, { password });
  }

  enable(code: string): Observable<{ codes: string[] }> {
    return this.http.post<{ codes: string[] }>(`${this.api}/enable`, { code });
  }

  disable(password: string, code: string): Observable<void> {
    return this.http.post<void>(`${this.api}/disable`, { password, code });
  }

  regenerateRecoveryCodes(code: string): Observable<{ codes: string[] }> {
    return this.http.post<{ codes: string[] }>(`${this.api}/recovery-codes`, { code });
  }
}

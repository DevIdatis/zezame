import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Plan, Subscription } from '../models';

/** Planes (catálogo público) y suscripción de la organización (Admin y Owner). */
@Injectable({ providedIn: 'root' })
export class BillingService {
  private readonly http = inject(HttpClient);
  private readonly api = `${environment.apiUrl}/billing`;

  plans(): Observable<Plan[]> {
    return this.http.get<Plan[]>(`${this.api}/plans`);
  }

  subscription(): Observable<Subscription> {
    return this.http.get<Subscription>(`${this.api}/subscription`);
  }

  /** Devuelve la URL de la página de pago de Stripe (solo Owner). */
  checkout(planCode: string, seats: number): Observable<{ url: string }> {
    return this.http.post<{ url: string }>(`${this.api}/checkout`, { planCode, seats });
  }

  /** Devuelve la URL del portal de cliente de Stripe (solo Owner). */
  portal(): Observable<{ url: string }> {
    return this.http.post<{ url: string }>(`${this.api}/portal`, {});
  }
}

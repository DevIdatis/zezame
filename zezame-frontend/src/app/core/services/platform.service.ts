import { inject, Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  AuditEntry,
  OrganizationStatusFilter,
  Paged,
  PlatformOrganization,
  PlatformOrganizationDetail,
  PlatformStats,
} from '../models';

export interface OrganizationFilters {
  search?: string;
  status?: OrganizationStatusFilter;
  plan?: string;
  page?: number;
  pageSize?: number;
}

/** API de administración de plataforma. La autorización real la aplica el backend. */
@Injectable({ providedIn: 'root' })
export class PlatformService {
  private readonly http = inject(HttpClient);
  private readonly api = `${environment.apiUrl}/platform`;

  stats(): Observable<PlatformStats> {
    return this.http.get<PlatformStats>(`${this.api}/stats`);
  }

  organizations(f: OrganizationFilters): Observable<Paged<PlatformOrganization>> {
    let params = new HttpParams();
    if (f.search?.trim()) params = params.set('search', f.search.trim());
    if (f.status && f.status !== 'all') params = params.set('status', f.status);
    if (f.plan) params = params.set('plan', f.plan);
    params = params.set('page', f.page ?? 1).set('pageSize', f.pageSize ?? 20);
    return this.http.get<Paged<PlatformOrganization>>(`${this.api}/organizations`, { params });
  }

  organization(id: string): Observable<PlatformOrganizationDetail> {
    return this.http.get<PlatformOrganizationDetail>(`${this.api}/organizations/${id}`);
  }

  suspend(id: string, reason: string): Observable<PlatformOrganizationDetail> {
    return this.http.post<PlatformOrganizationDetail>(`${this.api}/organizations/${id}/suspend`, { reason });
  }

  reactivate(id: string, reason: string | null): Observable<PlatformOrganizationDetail> {
    return this.http.post<PlatformOrganizationDetail>(`${this.api}/organizations/${id}/reactivate`, { reason });
  }

  assignPlan(id: string, planCode: string, seats: number | null, reason: string): Observable<PlatformOrganizationDetail> {
    return this.http.put<PlatformOrganizationDetail>(`${this.api}/organizations/${id}/plan`, { planCode, seats, reason });
  }

  audit(organizationId: string | null, page = 1, pageSize = 20): Observable<Paged<AuditEntry>> {
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (organizationId) params = params.set('organizationId', organizationId);
    return this.http.get<Paged<AuditEntry>>(`${this.api}/audit`, { params });
  }
}

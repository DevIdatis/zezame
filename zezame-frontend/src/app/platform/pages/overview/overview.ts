import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { Router } from '@angular/router';
import { catchError, debounceTime, distinctUntilChanged, map, of, switchMap, tap } from 'rxjs';
import {
  LucideAngularModule,
  Building2,
  Users,
  Euro,
  Search,
  RefreshCw,
  ChevronLeft,
  ChevronRight,
  PauseCircle,
} from 'lucide-angular';
import { PlatformService } from '../../../core/services/platform.service';
import { OrganizationStatusFilter, Paged, PlatformOrganization, PlatformStats } from '../../../core/models';
import { apiErrorMessage } from '../../../core/api-error';
import { formatMoney, subscriptionStatusLabel } from '../../platform-labels';
import { SelectField, type SelectOption } from '../../../shared/form-controls';

interface Filters {
  search: string;
  status: OrganizationStatusFilter;
  plan: string;
  page: number;
}

/** Resumen de la plataforma y listado de organizaciones. */
@Component({
  selector: 'app-platform-overview',
  imports: [LucideAngularModule, DatePipe, SelectField],
  templateUrl: './overview.html',
})
export class PlatformOverview {
  private readonly platform = inject(PlatformService);
  private readonly router = inject(Router);

  readonly icons = { Building2, Users, Euro, Search, RefreshCw, ChevronLeft, ChevronRight, PauseCircle };
  readonly statusLabel = subscriptionStatusLabel;
  readonly pageSize = 20;

  readonly stats = signal<PlatformStats | null>(null);
  readonly statsError = signal<string | null>(null);

  readonly statusOptions: SelectOption[] = [
    { value: 'all', label: 'Todos los estados' },
    { value: 'active', label: 'Activas' },
    { value: 'suspended', label: 'Suspendidas' },
  ];
  readonly planOptions: SelectOption[] = [
    { value: '', label: 'Todos los planes' },
    { value: 'free', label: 'Gratis' },
    { value: 'starter', label: 'Starter' },
    { value: 'business', label: 'Business' },
  ];
  readonly filters = signal<Filters>({ search: '', status: 'all', plan: '', page: 1 });
  // Incrementarlo repite la consulta con los mismos filtros (botón Reintentar).
  private readonly reload = signal(0);
  private readonly query = computed(() => ({ ...this.filters(), reload: this.reload() }));
  readonly result = signal<Paged<PlatformOrganization> | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  readonly totalPages = computed(() => {
    const r = this.result();
    return r ? Math.max(1, Math.ceil(r.total / r.pageSize)) : 1;
  });

  readonly revenue = computed(() => {
    const s = this.stats();
    return s ? formatMoney(s.billedMonthlyRevenue, s.currency) : '';
  });

  constructor() {
    this.loadStats();
    toObservable(this.query)
      .pipe(
        // El texto de búsqueda espera a que se deje de escribir; el resto de filtros es inmediato.
        debounceTime(250),
        map((f) => ({ ...f, search: f.search.trim() })),
        distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b)),
        tap(() => {
          this.loading.set(true);
          this.error.set(null);
        }),
        switchMap((f) =>
          this.platform
            .organizations({ search: f.search, status: f.status, plan: f.plan, page: f.page, pageSize: this.pageSize })
            .pipe(
              catchError((err) => {
                this.error.set(apiErrorMessage(err, 'No se pudieron cargar las organizaciones.'));
                return of(null);
              }),
            ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((r) => {
        this.result.set(r);
        this.loading.set(false);
      });
  }

  loadStats(): void {
    this.statsError.set(null);
    this.platform.stats().subscribe({
      next: (s) => this.stats.set(s),
      error: (err) => this.statsError.set(apiErrorMessage(err, 'No se pudieron cargar las métricas.')),
    });
  }

  setSearch(value: string): void {
    this.filters.update((f) => ({ ...f, search: value, page: 1 }));
  }

  setStatus(value: string): void {
    this.filters.update((f) => ({ ...f, status: value as OrganizationStatusFilter, page: 1 }));
  }

  setPlan(value: string): void {
    this.filters.update((f) => ({ ...f, plan: value, page: 1 }));
  }

  goToPage(page: number): void {
    if (page < 1 || page > this.totalPages()) return;
    this.filters.update((f) => ({ ...f, page }));
  }

  retry(): void {
    this.reload.update((n) => n + 1);
  }

  open(org: PlatformOrganization): void {
    this.router.navigate(['/platform/organizations', org.id]);
  }
}

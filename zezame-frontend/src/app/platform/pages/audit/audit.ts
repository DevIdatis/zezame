import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { LucideAngularModule, ScrollText, RefreshCw, ChevronLeft, ChevronRight, X } from 'lucide-angular';
import { PlatformService } from '../../../core/services/platform.service';
import { AuditEntry, Paged } from '../../../core/models';
import { apiErrorMessage } from '../../../core/api-error';
import { auditActionLabel } from '../../platform-labels';

/** Historial de acciones de los administradores de plataforma. */
@Component({
  selector: 'app-platform-audit',
  imports: [LucideAngularModule, DatePipe, RouterLink],
  templateUrl: './audit.html',
})
export class PlatformAudit {
  private readonly platform = inject(PlatformService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly icons = { ScrollText, RefreshCw, ChevronLeft, ChevronRight, X };
  readonly actionLabel = auditActionLabel;

  readonly organizationId = signal<string | null>(null);
  readonly page = signal(1);
  readonly result = signal<Paged<AuditEntry> | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  readonly totalPages = computed(() => {
    const r = this.result();
    return r ? Math.max(1, Math.ceil(r.total / r.pageSize)) : 1;
  });
  readonly organizationName = computed(() => this.result()?.items.find((a) => a.organizationName)?.organizationName ?? null);

  constructor() {
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((q) => {
      this.organizationId.set(q.get('organizationId'));
      this.page.set(1);
      this.load();
    });
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.platform.audit(this.organizationId(), this.page(), 25).subscribe({
      next: (r) => {
        this.result.set(r);
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set(apiErrorMessage(err, 'No se pudo cargar el historial.'));
        this.loading.set(false);
      },
    });
  }

  goToPage(page: number): void {
    if (page < 1 || page > this.totalPages()) return;
    this.page.set(page);
    this.load();
  }

  clearFilter(): void {
    this.router.navigate(['/platform/audit']);
  }
}

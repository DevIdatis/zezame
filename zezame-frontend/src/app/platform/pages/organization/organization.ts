import { Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { map } from 'rxjs';
import {
  LucideAngularModule,
  ArrowLeft,
  PauseCircle,
  PlayCircle,
  RefreshCw,
  Layers,
  Activity,
  Users,
  ScrollText,
  X,
  AlertTriangle,
} from 'lucide-angular';
import { PlatformService } from '../../../core/services/platform.service';
import { BillingService } from '../../../core/services/billing.service';
import { Plan, PlatformOrganizationDetail } from '../../../core/models';
import { apiErrorMessage } from '../../../core/api-error';
import { auditActionLabel, roleLabel, subscriptionStatusLabel } from '../../platform-labels';
import { SelectField, type SelectOption } from '../../../shared/form-controls';

type Dialog = 'suspend' | 'reactivate' | 'plan' | null;

/** Detalle de una organización para el administrador de plataforma. */
@Component({
  selector: 'app-platform-organization',
  imports: [LucideAngularModule, DatePipe, RouterLink, SelectField],
  templateUrl: './organization.html',
})
export class PlatformOrganizationPage {
  private readonly platform = inject(PlatformService);
  private readonly billing = inject(BillingService);

  private readonly route = inject(ActivatedRoute);
  private readonly id$ = this.route.paramMap.pipe(map((p) => p.get('id') ?? ''));
  readonly id = toSignal(this.id$, { initialValue: '' });

  readonly icons = { ArrowLeft, PauseCircle, PlayCircle, RefreshCw, Layers, Activity, Users, ScrollText, X, AlertTriangle };
  readonly statusLabel = subscriptionStatusLabel;
  readonly roleLabel = roleLabel;
  readonly actionLabel = auditActionLabel;

  readonly detail = signal<PlatformOrganizationDetail | null>(null);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly notice = signal<string | null>(null);
  readonly plans = signal<Plan[]>([]);
  readonly planOptions = computed<SelectOption[]>(() => this.plans().map((p) => ({ value: p.code, label: p.name })));

  // Diálogos
  readonly dialog = signal<Dialog>(null);
  readonly busy = signal(false);
  readonly dialogError = signal<string | null>(null);
  readonly reason = signal('');
  readonly planCode = signal('');
  readonly seats = signal<number | null>(null);

  readonly org = computed(() => this.detail()?.organization ?? null);
  /** Pagada con Stripe y en vigor: el plan no se cambia aquí. */
  readonly managedByStripe = computed(() => {
    const d = this.detail();
    return !!d && d.organization.billed && ['Active', 'Trialing', 'PastDue'].includes(d.subscription.status);
  });
  readonly selectedPlan = computed(() => this.plans().find((p) => p.code === this.planCode()) ?? null);
  readonly reasonValid = computed(() => this.reason().trim().length >= 5);
  readonly seatsValid = computed(() => {
    const plan = this.selectedPlan();
    if (!plan?.isPerSeat) return true;
    const n = this.seats();
    return n !== null && Number.isInteger(n) && n >= 1 && (plan.maxSeats === null || n <= plan.maxSeats);
  });
  readonly canSubmit = computed(() => {
    switch (this.dialog()) {
      case 'suspend':
        return this.reasonValid();
      case 'reactivate':
        return true;
      case 'plan':
        return !!this.selectedPlan() && this.seatsValid() && this.reasonValid();
      default:
        return false;
    }
  });

  constructor() {
    this.id$.pipe(takeUntilDestroyed()).subscribe(() => this.reload());
    this.billing.plans().subscribe({ next: (p) => this.plans.set(p), error: () => this.plans.set([]) });
  }

  reload(): void {
    this.loading.set(true);
    this.error.set(null);
    this.platform.organization(this.id()).subscribe({
      next: (d) => {
        this.detail.set(d);
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set(apiErrorMessage(err, 'No se pudo cargar la organización.'));
        this.loading.set(false);
      },
    });
  }

  openDialog(kind: Exclude<Dialog, null>): void {
    const d = this.detail();
    this.reason.set('');
    this.dialogError.set(null);
    if (kind === 'plan' && d) {
      this.planCode.set(d.subscription.plan.code);
      this.seats.set(d.subscription.seats ?? Math.max(1, d.subscription.usage.activeUsers));
    }
    this.dialog.set(kind);
  }

  closeDialog(): void {
    if (!this.busy()) this.dialog.set(null);
  }

  selectPlan(code: string): void {
    this.planCode.set(code);
    const plan = this.plans().find((p) => p.code === code);
    if (plan?.isPerSeat && this.seats() === null) this.seats.set(Math.max(1, this.detail()?.subscription.usage.activeUsers ?? 1));
  }

  setSeats(value: string): void {
    const n = Number(value);
    this.seats.set(value === '' || Number.isNaN(n) ? null : n);
  }

  submit(): void {
    const kind = this.dialog();
    if (!kind || !this.canSubmit() || this.busy()) return;
    const id = this.id();
    const reason = this.reason().trim();
    const request =
      kind === 'suspend'
        ? this.platform.suspend(id, reason)
        : kind === 'reactivate'
          ? this.platform.reactivate(id, reason || null)
          : this.platform.assignPlan(id, this.planCode(), this.selectedPlan()?.isPerSeat ? this.seats() : null, reason);
    const done =
      kind === 'suspend'
        ? 'Organización suspendida. Sus usuarios ya no pueden acceder.'
        : kind === 'reactivate'
          ? 'Organización reactivada.'
          : 'Plan asignado.';

    this.busy.set(true);
    this.dialogError.set(null);
    request.subscribe({
      next: (d) => {
        this.detail.set(d);
        this.busy.set(false);
        this.dialog.set(null);
        this.notice.set(done);
      },
      error: (err) => {
        this.busy.set(false);
        this.dialogError.set(apiErrorMessage(err, 'No se pudo completar la operación.'));
      },
    });
  }
}

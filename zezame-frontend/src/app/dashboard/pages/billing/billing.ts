import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { forkJoin } from 'rxjs';
import { LucideAngularModule, CreditCard, Check, RefreshCw, AlertTriangle, Users } from 'lucide-angular';
import { BillingService } from 'services/billing.service';
import { BillingPeriod, Plan, PlanCode, Subscription, SubscriptionStatus } from '../../../core/models';
import { apiErrorMessage } from '../../../core/api-error';

const PLAN_FEATURES: Record<PlanCode, string[]> = {
  free: ['Hasta 5 personas', 'Fichaje, proyectos y actividades', 'Reportes y calendario'],
  pro: ['Paga por plaza, hasta 100', 'Todo lo del plan Gratis', 'Roles Manager y Admin sin límite'],
  business: ['Personas ilimitadas', 'Todo lo del plan Pro', 'Tarifa fija, sin contar plazas'],
};

const STATUS_INFO: Record<SubscriptionStatus, { label: string; classes: string }> = {
  Active: { label: 'Activa', classes: 'bg-emerald-100 text-emerald-700' },
  Trialing: { label: 'En prueba', classes: 'bg-cyan/15 text-foreground' },
  PastDue: { label: 'Pago pendiente', classes: 'bg-yellow/20 text-amber-700' },
  Incomplete: { label: 'Incompleta', classes: 'bg-yellow/20 text-amber-700' },
  Canceled: { label: 'Cancelada', classes: 'bg-muted text-muted-foreground' },
};

@Component({
  selector: 'app-billing',
  imports: [LucideAngularModule, DatePipe, RouterLink],
  templateUrl: './billing.html',
})
export class Billing implements OnInit {
  private readonly billing = inject(BillingService);

  readonly icons = { CreditCard, Check, RefreshCw, AlertTriangle, Users };
  readonly features = PLAN_FEATURES;
  readonly statusInfo = STATUS_INFO;

  readonly loading = signal(true);
  readonly error = signal('');
  readonly plans = signal<Plan[]>([]);
  readonly subscription = signal<Subscription | null>(null);
  readonly period = signal<BillingPeriod>('Monthly');

  /** El plan contratado no está en vigor y se aplican las condiciones del gratuito. */
  readonly fallbackToFree = computed(() => {
    const s = this.subscription();
    return !!s && s.plan.code !== s.effectivePlan.code;
  });

  readonly seatPercent = computed(() => {
    const u = this.subscription()?.usage;
    if (!u || u.limit === null || u.limit <= 0) return 0;
    return Math.min(100, Math.round(((u.activeUsers + u.pendingInvitations) / u.limit) * 100));
  });

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set('');
    forkJoin({ plans: this.billing.plans(), subscription: this.billing.subscription() }).subscribe({
      next: ({ plans, subscription }) => {
        this.plans.set(plans);
        this.subscription.set(subscription);
        this.period.set(subscription.plan.isFree ? 'Monthly' : subscription.billingPeriod);
        this.loading.set(false);
      },
      error: (e) => {
        this.error.set(apiErrorMessage(e, 'No se pudo cargar la información de facturación.'));
        this.loading.set(false);
      },
    });
  }

  isCurrent(plan: Plan): boolean {
    return this.subscription()?.plan.code === plan.code;
  }

  /** Precio que se muestra en la tarjeta según el periodo elegido. */
  price(plan: Plan): string {
    const amount = this.period() === 'Monthly' ? plan.monthlyPrice : plan.yearlyPrice;
    return this.format(amount, plan.currency);
  }

  priceSuffix(plan: Plan): string {
    if (plan.isFree) return 'para siempre';
    const per = this.period() === 'Monthly' ? 'mes' : 'año';
    return plan.isPerSeat ? `por plaza / ${per}` : `/ ${per}`;
  }

  /** Ahorro anual frente a pagar 12 meses. */
  yearlySaving(plan: Plan): number {
    if (plan.isFree || plan.monthlyPrice <= 0) return 0;
    return Math.round((1 - plan.yearlyPrice / (plan.monthlyPrice * 12)) * 100);
  }

  seatsLabel(plan: Plan): string {
    if (plan.maxSeats === null) return 'Plazas ilimitadas';
    return plan.isPerSeat ? `De 1 a ${plan.maxSeats} plazas` : `${plan.maxSeats} plazas incluidas`;
  }

  private format(amount: number, currency: string): string {
    return new Intl.NumberFormat('es-ES', {
      style: 'currency',
      currency,
      maximumFractionDigits: amount % 1 === 0 ? 0 : 2,
    }).format(amount);
  }
}

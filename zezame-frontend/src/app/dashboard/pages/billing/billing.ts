import { Component, computed, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { DatePipe, DOCUMENT } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { forkJoin, timer } from 'rxjs';
import { switchMap, take, takeWhile } from 'rxjs/operators';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  LucideAngularModule,
  CreditCard,
  Check,
  RefreshCw,
  AlertTriangle,
  Users,
  Minus,
  Plus,
  ExternalLink,
} from 'lucide-angular';
import { BillingService } from 'services/billing.service';
import { BillingPeriod, Plan, PlanCode, Subscription, SubscriptionStatus } from '../../../core/models';
import { apiErrorMessage } from '../../../core/api-error';

const PLAN_FEATURES: Record<PlanCode, string[]> = {
  free: ['Hasta 5 personas', 'Fichaje, proyectos y actividades', 'Reportes y calendario'],
  starter: ['De 1 a 25 personas', 'Todo lo del plan Gratis', 'Pagas solo por cada plaza'],
  business: ['Sin límite de personas', 'Todo lo del plan Starter', 'Pagas solo por cada plaza'],
};

const STATUS_INFO: Record<SubscriptionStatus, { label: string; classes: string }> = {
  Active: { label: 'Activa', classes: 'bg-emerald-100 text-emerald-700' },
  Trialing: { label: 'En prueba', classes: 'bg-cyan/15 text-foreground' },
  PastDue: { label: 'Pago pendiente', classes: 'bg-yellow/20 text-amber-700' },
  Incomplete: { label: 'Incompleta', classes: 'bg-yellow/20 text-amber-700' },
  Canceled: { label: 'Cancelada', classes: 'bg-muted text-muted-foreground' },
};

type Banner = { kind: 'success' | 'info' | 'error'; text: string };

@Component({
  selector: 'app-billing',
  imports: [LucideAngularModule, DatePipe, RouterLink],
  templateUrl: './billing.html',
})
export class Billing implements OnInit {
  private readonly billing = inject(BillingService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);
  private readonly destroyRef = inject(DestroyRef);

  readonly icons = { CreditCard, Check, RefreshCw, AlertTriangle, Users, Minus, Plus, ExternalLink };
  readonly features = PLAN_FEATURES;
  readonly statusInfo = STATUS_INFO;

  readonly loading = signal(true);
  readonly error = signal('');
  readonly banner = signal<Banner | null>(null);
  readonly plans = signal<Plan[]>([]);
  readonly subscription = signal<Subscription | null>(null);
  readonly period = signal<BillingPeriod>('Monthly');
  /** Plazas elegidas por plan (solo planes por plaza). */
  readonly seatChoice = signal<Partial<Record<PlanCode, number>>>({});
  /** Acción en curso: código de plan o 'portal'. */
  readonly redirecting = signal<string | null>(null);
  /** Esperando la confirmación del pago (webhook) tras volver de Stripe. */
  readonly confirming = signal(false);

  readonly hasYearly = computed(() => this.plans().some((p) => !p.isFree && p.yearlyPrice !== null));

  /** El plan contratado no está en vigor y se aplican las condiciones del gratuito. */
  readonly fallbackToFree = computed(() => {
    const s = this.subscription();
    return !!s && s.plan.code !== s.effectivePlan.code;
  });

  /** La organización paga una suscripción en vigor: los cambios van por el portal. */
  readonly hasPaidPlan = computed(() => {
    const s = this.subscription();
    return !!s && !s.effectivePlan.isFree;
  });

  readonly seatPercent = computed(() => {
    const u = this.subscription()?.usage;
    if (!u || u.limit === null || u.limit <= 0) return 0;
    return Math.min(100, Math.round(((u.activeUsers + u.pendingInvitations) / u.limit) * 100));
  });

  ngOnInit(): void {
    const checkout = this.route.snapshot.queryParamMap.get('checkout');
    if (checkout) {
      // Limpia el parámetro para que recargar no repita el aviso.
      this.router.navigate([], { queryParams: {}, replaceUrl: true });
    }
    if (checkout === 'cancel') {
      this.banner.set({ kind: 'info', text: 'Has cancelado el pago. No se ha realizado ningún cargo.' });
    }
    this.load(checkout === 'success');
  }

  load(waitForPayment = false): void {
    this.loading.set(true);
    this.error.set('');
    forkJoin({ plans: this.billing.plans(), subscription: this.billing.subscription() }).subscribe({
      next: ({ plans, subscription }) => {
        this.plans.set(plans);
        this.applySubscription(subscription);
        this.loading.set(false);
        if (waitForPayment) this.waitForPayment(subscription);
      },
      error: (e) => {
        this.error.set(apiErrorMessage(e, 'No se pudo cargar la información de facturación.'));
        this.loading.set(false);
      },
    });
  }

  /**
   * Tras pagar, Stripe confirma con un webhook unos segundos después: se consulta
   * la suscripción hasta que refleje el plan de pago (máx. ~30 s).
   */
  private waitForPayment(initial: Subscription): void {
    if (!initial.effectivePlan.isFree) {
      this.banner.set({ kind: 'success', text: `¡Listo! Tu plan ${initial.effectivePlan.name} está activo.` });
      return;
    }
    this.confirming.set(true);
    this.banner.set({ kind: 'info', text: 'Pago recibido. Estamos activando tu plan…' });
    let last = initial;
    timer(2000, 3000)
      .pipe(
        take(10),
        switchMap(() => this.billing.subscription()),
        takeWhile((s) => {
          last = s;
          return s.effectivePlan.isFree;
        }, true),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (s) => this.applySubscription(s),
        complete: () => {
          this.confirming.set(false);
          this.banner.set(
            last.effectivePlan.isFree
              ? {
                  kind: 'info',
                  text: 'El pago se está procesando. Tu plan se activará en cuanto Stripe lo confirme; recarga en unos minutos.',
                }
              : { kind: 'success', text: `¡Listo! Tu plan ${last.effectivePlan.name} está activo.` },
          );
        },
      });
  }

  private applySubscription(s: Subscription): void {
    this.subscription.set(s);
    // Plazas sugeridas: las contratadas o, como mínimo, los usuarios activos.
    const suggested: Partial<Record<PlanCode, number>> = {};
    for (const p of this.plans().filter((x) => x.isPerSeat)) {
      suggested[p.code] = this.clampSeats(p, Math.max(s.seats ?? 0, s.usage.activeUsers, 1));
    }
    this.seatChoice.set(suggested);
  }

  isCurrent(plan: Plan): boolean {
    return this.subscription()?.effectivePlan.code === plan.code;
  }

  seatsFor(plan: Plan): number {
    return this.seatChoice()[plan.code] ?? 1;
  }

  minSeats(): number {
    return Math.max(1, this.subscription()?.usage.activeUsers ?? 1);
  }

  setSeats(plan: Plan, value: number): void {
    this.seatChoice.update((c) => ({ ...c, [plan.code]: this.clampSeats(plan, value) }));
  }

  private clampSeats(plan: Plan, value: number): number {
    const max = plan.maxSeats ?? 1000;
    return Math.min(max, Math.max(this.minSeats(), Math.round(Number(value) || 0)));
  }

  /** Razón por la que no se puede contratar desde aquí, o null si se puede. */
  blockedReason(): string | null {
    const s = this.subscription();
    if (!s) return null;
    if (!s.paymentsEnabled) return 'Los pagos no están disponibles en este entorno.';
    if (!s.canManageBilling) return 'Solo el propietario de la organización puede contratar o cambiar el plan.';
    return null;
  }

  checkout(plan: Plan): void {
    this.redirecting.set(plan.code);
    this.banner.set(null);
    this.billing.checkout(plan.code, this.seatsFor(plan)).subscribe({
      next: ({ url }) => this.document.location.assign(url),
      error: (e) => {
        this.showError(apiErrorMessage(e, 'No se pudo iniciar el pago.'));
      },
    });
  }

  openPortal(): void {
    this.redirecting.set('portal');
    this.banner.set(null);
    this.billing.portal().subscribe({
      next: ({ url }) => this.document.location.assign(url),
      error: (e) => {
        this.showError(apiErrorMessage(e, 'No se pudo abrir la gestión de la suscripción.'));
      },
    });
  }

  private showError(text: string): void {
    this.redirecting.set(null);
    this.banner.set({ kind: 'error', text });
    // El aviso está arriba: que se vea aunque el usuario esté en las tarjetas de planes.
    this.document.defaultView?.scrollTo({ top: 0, behavior: 'smooth' });
  }

  /** Precio unitario que se muestra en la tarjeta según el periodo elegido. */
  price(plan: Plan): string {
    const amount = this.period() === 'Yearly' && plan.yearlyPrice !== null ? plan.yearlyPrice : plan.monthlyPrice;
    return this.format(amount, plan.currency);
  }

  priceSuffix(plan: Plan): string {
    if (plan.isFree) return 'para siempre';
    const per = this.period() === 'Yearly' && plan.yearlyPrice !== null ? 'año' : 'mes';
    return plan.isPerSeat ? `por plaza / ${per}` : `/ ${per}`;
  }

  /** Total mensual estimado (sin impuestos) para las plazas elegidas. */
  total(plan: Plan): string {
    return this.format(plan.monthlyPrice * this.seatsFor(plan), plan.currency);
  }

  /** Ahorro anual frente a pagar 12 meses. */
  yearlySaving(plan: Plan): number {
    if (plan.isFree || plan.monthlyPrice <= 0 || plan.yearlyPrice === null) return 0;
    return Math.round((1 - plan.yearlyPrice / (plan.monthlyPrice * 12)) * 100);
  }

  seatsLabel(plan: Plan): string {
    if (plan.maxSeats === null) return 'Sin límite de plazas';
    return plan.isPerSeat ? `De 1 a ${plan.maxSeats} plazas` : `${plan.maxSeats} plazas incluidas`;
  }

  private format(amount: number, currency: string): string {
    return new Intl.NumberFormat('es-ES', {
      style: 'currency',
      currency,
      minimumFractionDigits: amount % 1 === 0 ? 0 : 2,
      maximumFractionDigits: 2,
    }).format(amount);
  }
}

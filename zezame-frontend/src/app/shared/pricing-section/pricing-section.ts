import { Component, afterNextRender, inject, signal } from '@angular/core';
import { LucideAngularModule, Check } from 'lucide-angular';
import { BillingService } from '../../core/services/billing.service';
import { AuthModalService } from '../../core/services/auth-modal.service';
import { Plan } from '../../core/models';

/** Precios: el catálogo real de planes (GET /api/billing/plans), no cifras escritas a mano. */
@Component({
  selector: 'app-pricing-section',
  imports: [LucideAngularModule],
  template: `
    <section id="pricing" class="py-24 relative scroll-mt-20">
      <div class="container mx-auto px-6">
        <div class="text-center max-w-2xl mx-auto mb-16">
          <h2 class="text-4xl md:text-5xl font-bold font-display mb-4">Precios</h2>
          <p class="text-lg text-muted-foreground">Empieza gratis. Cambia de plan o cancela cuando quieras.</p>
        </div>
        @if (plans().length > 0) {
          <div class="grid md:grid-cols-3 gap-6 max-w-5xl mx-auto">
            @for (plan of plans(); track plan.code) {
              <div class="card-glass rounded-3xl p-8 flex flex-col">
                <h3 class="text-2xl font-bold font-display mb-1">{{ plan.name }}</h3>
                <p class="text-muted-foreground mb-6">{{ plan.description }}</p>
                <p class="mb-1">
                  <span class="text-4xl font-bold font-display gradient-text">{{ price(plan) }}</span>
                  @if (!plan.isFree) {
                    <span class="text-muted-foreground"> {{ plan.isPerSeat ? '/ usuario / mes' : '/ mes' }}</span>
                  }
                </p>
                <p class="text-sm text-muted-foreground mb-6 flex items-center gap-2">
                  <lucide-icon [img]="Check" class="w-4 h-4 text-secondary"></lucide-icon>
                  {{ seats(plan) }}
                </p>
                <button type="button" (click)="modal.openSignUp()" class="mt-auto btn-primary w-full">
                  {{ plan.isFree ? 'Empezar gratis' : 'Probar gratis y mejorar después' }}
                </button>
              </div>
            }
          </div>
          <p class="text-center text-sm text-muted-foreground mt-6">Precios sin IVA. Pago mensual con tarjeta a través de Stripe.</p>
        } @else if (failed()) {
          <p class="text-center text-muted-foreground">No se han podido cargar los precios. Inténtalo de nuevo más tarde.</p>
        }
      </div>
    </section>
  `,
})
export class PricingSection {
  private readonly billing = inject(BillingService);
  readonly modal = inject(AuthModalService);
  readonly Check = Check;
  readonly plans = signal<Plan[]>([]);
  readonly failed = signal(false);

  constructor() {
    // Solo en el navegador: en SSR la API puede no ser accesible.
    afterNextRender(() =>
      this.billing.plans().subscribe({
        next: (list) => this.plans.set(list),
        error: () => this.failed.set(true),
      }),
    );
  }

  price(plan: Plan): string {
    if (plan.isFree) return 'Gratis';
    return new Intl.NumberFormat('es-ES', {
      style: 'currency',
      currency: plan.currency,
      minimumFractionDigits: plan.monthlyPrice % 1 === 0 ? 0 : 2,
    }).format(plan.monthlyPrice);
  }

  seats(plan: Plan): string {
    if (plan.maxSeats === null) return 'Usuarios ilimitados';
    return plan.isPerSeat ? `Hasta ${plan.maxSeats} usuarios` : `Hasta ${plan.maxSeats} usuarios incluidos`;
  }
}

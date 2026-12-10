import { Component } from '@angular/core';
import { LucideAngularModule, Building2, UserPlus, Timer, FileText } from 'lucide-angular';

/** «Cómo funciona»: los pasos reales para empezar con Zezame. */
@Component({
  selector: 'app-how-it-works-section',
  imports: [LucideAngularModule],
  template: `
    <section id="how-it-works" class="py-24 relative scroll-mt-20">
      <div class="container mx-auto px-6">
        <div class="text-center max-w-2xl mx-auto mb-16">
          <h2 class="text-4xl md:text-5xl font-bold font-display mb-4">Cómo funciona</h2>
          <p class="text-lg text-muted-foreground">De crear la cuenta a tener el informe del mes, en cuatro pasos.</p>
        </div>
        <ol class="grid sm:grid-cols-2 lg:grid-cols-4 gap-6">
          @for (step of steps; track step.title; let i = $index) {
            <li class="card-glass rounded-3xl p-6">
              <div class="flex items-center gap-3 mb-4">
                <span class="w-9 h-9 rounded-full gradient-bg text-primary-foreground font-bold flex items-center justify-center">{{ i + 1 }}</span>
                <lucide-icon [img]="step.icon" class="w-6 h-6 text-secondary"></lucide-icon>
              </div>
              <h3 class="text-lg font-semibold font-display mb-2">{{ step.title }}</h3>
              <p class="text-muted-foreground">{{ step.text }}</p>
            </li>
          }
        </ol>
      </div>
    </section>
  `,
})
export class HowItWorksSection {
  readonly steps = [
    { icon: Building2, title: 'Crea tu organización', text: 'Regístrate gratis con tu email; no hace falta tarjeta.' },
    { icon: UserPlus, title: 'Invita a tu equipo', text: 'Envía invitaciones por email y asigna a cada persona su rol.' },
    { icon: Timer, title: 'Registra el tiempo', text: 'Cada persona usa el temporizador o añade horas a mano, por proyecto y tarea.' },
    { icon: FileText, title: 'Revisa y exporta', text: 'Consulta los informes por persona y fechas y descárgalos en CSV.' },
  ];
}

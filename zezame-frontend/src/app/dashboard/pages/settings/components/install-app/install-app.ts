import { Component, inject, signal } from '@angular/core';
import { LucideAngularModule, Smartphone, Share, SquarePlus, CircleCheck } from 'lucide-angular';
import { InstallPrompt } from '../../../../../core/pwa';

/** BL-39: instalar Zezame como app en el móvil o el ordenador. */
@Component({
  selector: 'app-install-app',
  host: { class: 'block' },
  imports: [LucideAngularModule],
  templateUrl: './install-app.html',
})
export class InstallApp {
  readonly pwa = inject(InstallPrompt);
  readonly icons = { Smartphone, Share, SquarePlus, CircleCheck };
  readonly status = signal('');

  async install(): Promise<void> {
    const accepted = await this.pwa.install();
    this.status.set(accepted ? 'Instalando Zezame…' : 'Has cancelado la instalación. Puedes instalarla más tarde desde el menú del navegador.');
  }
}

import { Component, inject } from '@angular/core';
import { LucideAngularModule, WifiOff } from 'lucide-angular';
import { OnlineStatus } from '../../core/pwa';

/** BL-39: aviso fijo mientras no hay conexión (sobre todo en la app instalada en el móvil). */
@Component({
  selector: 'app-offline-banner',
  imports: [LucideAngularModule],
  template: `
    <div role="status" aria-live="polite">
      @if (!status.online()) {
        <div class="mb-4 flex items-start gap-3 rounded-xl border border-yellow/60 bg-yellow/15 px-4 py-3 text-sm text-foreground">
          <lucide-icon [img]="icons.WifiOff" class="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true"></lucide-icon>
          <p>
            <strong>Sin conexión.</strong> Lo que hagas ahora no se guardará hasta que vuelvas a tener red; el
            temporizador sigue contando en el servidor.
          </p>
        </div>
      }
    </div>
  `,
})
export class OfflineBanner {
  readonly status = inject(OnlineStatus);
  readonly icons = { WifiOff };
}

import { Component, input, output } from '@angular/core';
import { LucideAngularModule, AlertTriangle, X } from 'lucide-angular';

/** Confirmación para operaciones sensibles o destructivas (revocar, desactivar, transferir…). */
@Component({
  selector: 'app-confirm-dialog',
  imports: [LucideAngularModule],
  templateUrl: './confirm-dialog.html',
})
export class ConfirmDialog {
  readonly open = input(false);
  readonly title = input('¿Estás seguro?');
  readonly message = input('');
  readonly confirmLabel = input('Confirmar');
  readonly tone = input<'danger' | 'primary'>('danger');
  readonly busy = input(false);

  readonly confirmed = output<void>();
  readonly cancelled = output<void>();

  readonly icons = { AlertTriangle, X };

  cancel(): void {
    if (!this.busy()) this.cancelled.emit();
  }
}

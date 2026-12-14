import { Component, ElementRef, Injector, OnInit, afterNextRender, inject, signal } from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { LucideAngularModule, ShieldCheck, Copy, Download, Check } from 'lucide-angular';
import { TwoFactorService } from '../../../../../core/services/two-factor.service';
import { TwoFactorSetup, TwoFactorStatus } from '../../../../../core/models';
import { apiErrorMessage } from '../../../../../core/api-error';

/** Paso del asistente o de la gestión en curso. */
type Step = 'idle' | 'password' | 'scan' | 'codes' | 'disable' | 'regenerate';

/**
 * BL-32: verificación en dos pasos en Ajustes › Seguridad. Activar: contraseña → clave en la
 * app → primer código → códigos de recuperación (se muestran una sola vez). Desactivar pide
 * contraseña y código; generar códigos nuevos, un código de la app.
 */
@Component({
  selector: 'app-two-factor-settings',
  host: { class: 'block' },
  imports: [LucideAngularModule, DatePipe, NgTemplateOutlet],
  templateUrl: './two-factor-settings.html',
})
export class TwoFactorSettings implements OnInit {
  private service = inject(TwoFactorService);
  private injector = inject(Injector);
  private host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly icons = { ShieldCheck, Copy, Download, Check };
  readonly status = signal<TwoFactorStatus | null>(null);
  readonly step = signal<Step>('idle');
  readonly setup = signal<TwoFactorSetup | null>(null);
  readonly recoveryCodes = signal<string[]>([]);
  readonly saved = signal(false);
  readonly copied = signal(false);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly password = signal('');
  readonly code = signal('');

  ngOnInit(): void {
    this.load();
  }

  private load(): void {
    this.service.status().subscribe({
      next: (s) => this.status.set(s),
      error: (e) => this.error.set(apiErrorMessage(e, 'No se pudo cargar la verificación en dos pasos')),
    });
  }

  go(step: Step): void {
    this.step.set(step);
    this.password.set('');
    this.code.set('');
    this.error.set('');
    // El foco va al primer campo del paso cuando ya está pintado.
    if (step !== 'idle')
      afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>('#tfa-first, #tfa-codes-title')?.focus(), {
        injector: this.injector,
      });
  }

  startSetup(): void {
    this.run(this.service.setup(this.password()), (setup) => {
      this.setup.set(setup);
      this.go('scan');
    });
  }

  enable(): void {
    this.run(this.service.enable(this.code()), (res) => this.showCodes(res.codes));
  }

  disable(): void {
    this.run(this.service.disable(this.password(), this.code()), () => {
      this.go('idle');
      this.load();
    });
  }

  regenerate(): void {
    this.run(this.service.regenerateRecoveryCodes(this.code()), (res) => this.showCodes(res.codes));
  }

  finish(): void {
    this.recoveryCodes.set([]);
    this.setup.set(null);
    this.go('idle');
    this.load();
  }

  async copyCodes(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.recoveryCodes().join('\n'));
      this.copied.set(true);
    } catch {
      this.error.set('No se pudieron copiar: selecciónalos y cópialos a mano.');
    }
  }

  downloadCodes(): void {
    const text =
      'Códigos de recuperación de Zezame\n' +
      'Cada código sirve una sola vez para entrar si no tienes el móvil.\n\n' +
      this.recoveryCodes().join('\n') +
      '\n';
    const url = URL.createObjectURL(new Blob([text], { type: 'text/plain;charset=utf-8' }));
    const a = document.createElement('a');
    a.href = url;
    a.download = 'zezame-codigos-de-recuperacion.txt';
    a.click();
    URL.revokeObjectURL(url);
  }

  private showCodes(codes: string[]): void {
    // Ya está activada: el resumen lo dice aunque falte pulsar «Hecho».
    this.status.update((s) => ({
      enabled: true,
      enabledAt: s?.enabledAt ?? new Date().toISOString(),
      recoveryCodesLeft: codes.length,
    }));
    this.recoveryCodes.set(codes);
    this.saved.set(false);
    this.copied.set(false);
    this.go('codes');
  }

  private run<T>(request: import('rxjs').Observable<T>, next: (value: T) => void): void {
    this.busy.set(true);
    this.error.set('');
    request.subscribe({
      next: (value) => {
        this.busy.set(false);
        next(value);
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(e, 'No se pudo completar la operación'));
        this.code.set('');
      },
    });
  }
}

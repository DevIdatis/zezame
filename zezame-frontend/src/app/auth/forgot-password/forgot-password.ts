import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { AuthService } from '../../core/services/auth.service';
import { apiErrorMessage } from '../../core/api-error';

/**
 * Solicitud de enlace para restablecer la contraseña.
 * La API responde igual exista o no la cuenta (no revela emails), pero los errores reales
 * (límite de peticiones, sin conexión, fallo del servidor) sí se muestran.
 */
@Component({
  selector: 'app-forgot-password',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <div class="min-h-screen flex items-center justify-center p-4 bg-background">
      <div
        class="w-full max-w-md p-8 rounded-3xl border border-border/50 shadow-xl bg-gradient-to-br from-background via-background to-coral/5"
      >
        @if (sent()) {
          <div class="text-center">
            <div class="text-5xl mb-4">📬</div>
            <h1 class="text-2xl font-display mb-2">Revisa tu correo</h1>
            <p class="text-muted-foreground mb-2">
              Si <strong>{{ sentTo() }}</strong> tiene una cuenta en Zezame, te hemos enviado un enlace
              para crear una contraseña nueva. Caduca en 2 horas.
            </p>
            <p class="text-sm text-muted-foreground mb-6">
              ¿No llega? Mira en la carpeta de spam o promociones y espera un par de minutos antes de
              pedir otro: cada enlace nuevo anula el anterior.
            </p>
            <div class="flex flex-col gap-3">
              <button
                type="button"
                (click)="sent.set(false)"
                class="h-12 rounded-xl border-2 border-border font-semibold"
              >
                Enviar de nuevo
              </button>
              <a routerLink="/main" class="text-sm text-coral font-medium">Volver a iniciar sesión</a>
            </div>
          </div>
        } @else {
          <h1 class="text-2xl font-display mb-2 text-center">¿Has olvidado tu contraseña?</h1>
          <p class="text-muted-foreground mb-6 text-center">
            Escribe el email con el que accedes y te enviaremos un enlace para crear una nueva.
          </p>
          <form [formGroup]="form" (ngSubmit)="submit()" class="space-y-4" novalidate>
            <div class="space-y-2">
              <label for="forgot-email" class="text-sm font-medium">Email</label>
              <input
                id="forgot-email"
                type="email"
                autocomplete="email"
                formControlName="email"
                placeholder="tu@email.com"
                class="h-12 w-full rounded-xl border-2 border-border/50 bg-background/50 px-4 focus:outline-none focus:border-coral"
              />
              @if (form.controls.email.invalid && form.controls.email.touched) {
                <span class="text-xs text-coral">Escribe un email válido.</span>
              }
            </div>

            @if (error()) {
              <p role="alert" class="text-sm text-destructive bg-destructive/10 rounded-xl px-4 py-2">{{ error() }}</p>
            }

            <button
              type="submit"
              [disabled]="submitting()"
              class="w-full h-12 rounded-xl bg-gradient-to-r from-brand to-brand-end text-white font-semibold disabled:opacity-60"
            >
              {{ submitting() ? 'Enviando…' : 'Enviar enlace' }}
            </button>
            <p class="text-center">
              <a routerLink="/main" class="text-sm text-coral font-medium">Volver a iniciar sesión</a>
            </p>
          </form>
        }
      </div>
    </div>
  `,
})
export class ForgotPassword {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  readonly form = this.fb.nonNullable.group({
    // El login puede pasar el email escrito por el estado de navegación (nunca por la URL).
    email: [
      (this.router.getCurrentNavigation()?.extras.state?.['email'] as string | undefined) ?? '',
      [Validators.required, Validators.email],
    ],
  });
  readonly submitting = signal(false);
  readonly sent = signal(false);
  readonly sentTo = signal('');
  readonly error = signal('');

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const email = this.form.getRawValue().email.trim();
    this.submitting.set(true);
    this.error.set('');
    this.auth.forgotPassword(email).subscribe({
      next: () => {
        this.sentTo.set(email);
        this.sent.set(true);
        this.submitting.set(false);
      },
      error: (e: unknown) => {
        this.submitting.set(false);
        this.error.set(
          e instanceof HttpErrorResponse && e.status === 429
            ? 'Has hecho demasiadas solicitudes seguidas. Espera un minuto y vuelve a intentarlo.'
            : apiErrorMessage(e, 'No se pudo enviar el enlace. Inténtalo de nuevo en unos minutos.'),
        );
      },
    });
  }
}

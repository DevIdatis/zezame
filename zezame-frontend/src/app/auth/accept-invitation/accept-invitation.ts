import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { AuthService } from '../../core/services/auth.service';
import { InvitationService } from '../../core/services/invitation.service';
import { InvitationPreview } from '../../core/models';
import { apiErrorMessage } from '../../core/api-error';
import { ROLE_INFO } from '../../dashboard/pages/team/team-labels';
import { PasswordInput, PasswordMatch, passwordsMatch, strongPassword } from '../../shared/password-input/password-input';

type ViewState = 'loading' | 'missing' | 'invalid' | 'ready';


@Component({
  selector: 'app-accept-invitation',
  imports: [ReactiveFormsModule, RouterLink, DatePipe, PasswordInput, PasswordMatch],
  templateUrl: './accept-invitation.html',
})
export class AcceptInvitation implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly invitations = inject(InvitationService);

  readonly token = this.route.snapshot.queryParamMap.get('token') ?? '';
  readonly roleInfo = ROLE_INFO;

  readonly state = signal<ViewState>('loading');
  readonly preview = signal<InvitationPreview | null>(null);
  readonly invalidMessage = signal('');
  readonly error = signal('');
  readonly submitting = signal(false);

  /** Mensaje para invitaciones no aceptables según su estado. */
  readonly blockedReason = computed(() => {
    switch (this.preview()?.status) {
      case 'Accepted':
        return 'Esta invitación ya se ha utilizado. Si ya tienes cuenta, inicia sesión.';
      case 'Revoked':
        return 'Esta invitación ha sido revocada. Contacta con quien te invitó.';
      case 'Expired':
        return 'Esta invitación ha caducado. Pide que te la reenvíen.';
      default:
        return '';
    }
  });

  readonly form = this.fb.nonNullable.group(
    {
      fullName: ['', [Validators.required, Validators.maxLength(120)]],
      password: ['', [Validators.required, strongPassword]],
      confirmPassword: ['', Validators.required],
    },
    { validators: passwordsMatch('password', 'confirmPassword') },
  );

  ngOnInit(): void {
    if (!this.token) {
      this.state.set('missing');
      return;
    }
    this.invitations.preview(this.token).subscribe({
      next: (p) => {
        this.preview.set(p);
        if (p.hasAccount) this.useExistingAccount();
        this.state.set('ready');
      },
      error: (e) => {
        this.invalidMessage.set(apiErrorMessage(e, 'La invitación no existe o el enlace no es válido.'));
        this.state.set('invalid');
      },
    });
  }

  /** BL-37: ya tiene cuenta en otra organización: basta su contraseña actual (sin política ni repetirla). */
  readonly hasAccount = computed(() => !!this.preview()?.hasAccount);

  private useExistingAccount(): void {
    const { fullName, password, confirmPassword } = this.form.controls;
    fullName.setValidators([Validators.maxLength(120)]);
    password.setValidators([Validators.required]);
    confirmPassword.clearValidators();
    this.form.clearValidators();
    for (const c of [fullName, password, confirmPassword]) c.updateValueAndValidity();
    this.form.updateValueAndValidity();
  }

  submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    this.submitting.set(true);
    this.error.set('');
    const { fullName, password } = this.form.getRawValue();

    // Con cuenta, sin nombre se conserva el que ya tiene.
    this.auth.acceptInvitation(this.token, fullName.trim() || null, password).subscribe({
      next: () => this.router.navigate(['/dashboard']),
      error: (e) => {
        this.error.set(apiErrorMessage(e, 'No se pudo aceptar la invitación. Inténtalo de nuevo.'));
        this.submitting.set(false);
      },
    });
  }
}

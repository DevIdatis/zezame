import {
  Component,
  EventEmitter,
  Injector,
  afterNextRender,
  inject,
  Input,
  OnChanges,
  Output,
  SimpleChanges,
} from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { LucideAngularModule, Eye, EyeOff, Lock, Mail, Sparkles, X, ShieldCheck, Building } from 'lucide-angular';
import { Router } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import {
  LoginRequest,
  OrganizationChoice,
  OrganizationChoiceRequired,
  RegisterRequest,
  TokenResponse,
  TwoFactorChallenge,
  isOrganizationChoice,
  isTwoFactorChallenge,
} from '../../core/models';
import { roleName } from '../../core/organizations';
import { AsyncPipe, NgClass } from '@angular/common';
import { PasswordInput, PasswordMatch, passwordsMatch, strongPassword } from '../../shared/password-input/password-input';
import { ErrorModalService } from '../../core/services/error-modal.service';

@Component({
  selector: 'app-login-register',
  imports: [FormsModule, ReactiveFormsModule, LucideAngularModule, AsyncPipe, NgClass, PasswordInput, PasswordMatch],
  templateUrl: './login-register.html',
  styleUrl: './login-register.scss',
})
export class LoginRegister implements OnChanges {
  private fb = inject(FormBuilder);
  protected auth = inject(AuthService);
  private router = inject(Router);
  private errorModal = inject(ErrorModalService);
  private injector = inject(Injector);

  Eye = Eye;
  EyeOff = EyeOff;
  Lock = Lock;
  Mail = Mail;
  Sparkles = Sparkles;
  X = X;
  ShieldCheck = ShieldCheck;
  Building = Building;
  readonly roleName = roleName;

  /** BL-37: organizaciones para elegir (null mientras no haga falta). */
  organizations: OrganizationChoice[] | null = null;

  /** BL-32: reto del segundo paso (null mientras se pide la contraseña). */
  challenge: string | null = null;
  code = '';
  codeError = '';
  /** Muestra el campo para un código de recuperación en lugar del de la app. */
  useRecovery = false;

  @Input() isOpen = false;
  @Input() isSignUp = false;
  @Output() close = new EventEmitter<void>();
  @Output() login = new EventEmitter<void>();

  error = '';

  form = this.fb.group({
    fullname: [''],
    organizationName: [''],
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
    // Solo al registrarse (ver updateValidators).
    confirmPassword: [''],
  });

  showPassword = false;

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['isSignUp']) {
      this.updateValidators();
    }
  }

  // La recuperación vive en su propia pantalla; si ya escribió el email, se lo pasamos
  // por el estado de navegación (no por la URL, para que no quede en el historial).
  requestPasswordReset() {
    const email = this.form.get('email')?.value?.trim() || undefined;
    this.close.emit();
    this.router.navigate(['/forgot-password'], { state: email ? { email } : {} });
  }

  submit() {
    if (this.form.invalid) return;
    if (!this.isSignUp) {
      this.signIn();
    } else {
      // Cuerpo explícito: la confirmación no viaja a la API.
      const v = this.form.getRawValue();
      const body: RegisterRequest = {
        email: v.email ?? '',
        password: v.password ?? '',
        fullName: v.fullname ?? '',
        organizationName: v.organizationName ?? '',
      };
      this.auth.register(body).subscribe({
        next: () => this.enterApp(),
        error: (e) =>
          this.errorModal.open({
            title: 'No se pudo crear la cuenta',
            message: e.error?.message ?? 'Revisa tu conexión e inténtalo de nuevo.',
          }),
      });
    }
  }

  /** Primer paso del login; con organizationId, el de la organización elegida (BL-37). */
  private signIn(organizationId?: string): void {
    const { email, password } = this.form.getRawValue();
    const body: LoginRequest = { email: email ?? '', password: password ?? '' };
    if (organizationId) body.organizationId = organizationId;
    this.auth.login(body).subscribe({
      next: (res) => this.handleLogin(res),
      error: (e) =>
        this.errorModal.open({
          title: 'No se pudo iniciar sesión',
          message: e.error?.message ?? 'Revisa tu conexión e inténtalo de nuevo.',
        }),
    });
  }

  private handleLogin(res: TokenResponse | TwoFactorChallenge | OrganizationChoiceRequired): void {
    if (isOrganizationChoice(res)) {
      this.organizations = res.organizations;
      afterNextRender(() => document.getElementById('login-org-0')?.focus(), { injector: this.injector });
      return;
    }
    this.organizations = null;
    if (isTwoFactorChallenge(res)) {
      this.challenge = res.challenge;
      this.code = '';
      this.codeError = '';
      this.useRecovery = false;
      this.focusCode();
      return;
    }
    this.enterApp();
  }

  /**
   * Sesión iniciada: cierra el modal (vaciando el formulario, también la contraseña) y entra.
   * Si se quedaba abierto, volvía a salir con los datos escritos al cerrar sesión.
   */
  private enterApp(): void {
    this.closeModal();
    this.router.navigate(['/dashboard']);
  }

  /** BL-37: entra en la organización elegida (la contraseña sigue en el formulario). */
  chooseOrganization(organizationId: string): void {
    this.signIn(organizationId);
  }

  submitCode(): void {
    const code = this.code.trim();
    if (!this.challenge || !code) {
      this.codeError = 'Escribe el código.';
      return;
    }
    this.codeError = '';
    this.auth.loginTwoFactor(this.challenge, code).subscribe({
      next: () => this.enterApp(),
      error: (e) => {
        const message: string = e.error?.message ?? 'Revisa tu conexión e inténtalo de nuevo.';
        // Reto caducado o bloqueo: hay que volver a la contraseña.
        if (e.status === 429 || message.includes('caducado')) {
          this.challenge = null;
          this.errorModal.open({ title: 'No se pudo iniciar sesión', message });
          return;
        }
        this.codeError = message;
        this.code = '';
        this.focusCode();
      },
    });
  }

  toggleRecovery(): void {
    this.useRecovery = !this.useRecovery;
    this.code = '';
    this.codeError = '';
    this.focusCode();
  }

  backToPassword(): void {
    this.organizations = null;
    this.challenge = null;
    this.code = '';
    this.codeError = '';
  }

  private focusCode(): void {
    afterNextRender(() => document.getElementById('login-2fa-code')?.focus(), { injector: this.injector });
  }

  closeModal(): void {
    this.organizations = null;
    this.challenge = null;
    this.code = '';
    this.codeError = '';
    this.form.reset({
      fullname: '',
      organizationName: '',
      email: '',
      password: '',
      confirmPassword: '',
    });

    this.form.markAsPristine();
    this.form.markAsUntouched();

    this.showPassword = false;

    this.close.emit();
  }

  toggleMode() {
    this.isSignUp = !this.isSignUp;
    this.updateValidators();
  }

  private updateValidators(): void {
    const requiredFields = ['fullname', 'organizationName'];

    // Al registrarse se exige la política completa (y se muestra); al entrar, solo que no esté vacía.
    const password = this.form.get('password');
    password?.setValidators(this.isSignUp ? [Validators.required, strongPassword] : [Validators.required]);
    password?.updateValueAndValidity();

    // Repetir la contraseña solo al crear la cuenta.
    const confirm = this.form.get('confirmPassword');
    confirm?.setValidators(this.isSignUp ? [Validators.required] : []);
    if (!this.isSignUp) confirm?.reset('');
    confirm?.updateValueAndValidity();
    this.form.setValidators(this.isSignUp ? passwordsMatch('password', 'confirmPassword') : null);
    this.form.updateValueAndValidity();

    for (const name of requiredFields) {
      const control = this.form.get(name);

      if (this.isSignUp) {
        control?.setValidators([Validators.required]);
      } else {
        control?.clearValidators();
        control?.reset();
      }

      control?.updateValueAndValidity();
    }
  }
}

import {
  Component,
  EventEmitter,
  inject,
  Input,
  OnChanges,
  Output,
  SimpleChanges,
} from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { LucideAngularModule, Eye, EyeOff, Lock, Mail, Sparkles, X } from 'lucide-angular';
import { Router } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import { LoginRequest, RegisterRequest } from '../../core/models';
import { AsyncPipe } from '@angular/common';
import { PasswordInput, PasswordMatch, passwordsMatch, strongPassword } from '../../shared/password-input/password-input';
import { ErrorModalService } from '../../core/services/error-modal.service';

@Component({
  selector: 'app-login-register',
  imports: [FormsModule, ReactiveFormsModule, LucideAngularModule, AsyncPipe, PasswordInput, PasswordMatch],
  templateUrl: './login-register.html',
  styleUrl: './login-register.scss',
})
export class LoginRegister implements OnChanges {
  private fb = inject(FormBuilder);
  protected auth = inject(AuthService);
  private router = inject(Router);
  private errorModal = inject(ErrorModalService);

  Eye = Eye;
  EyeOff = EyeOff;
  Lock = Lock;
  Mail = Mail;
  Sparkles = Sparkles;
  X = X;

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
      this.auth.login(this.form.value as LoginRequest).subscribe({
        next: () => this.router.navigate(['/dashboard']),
        error: (e) =>
          this.errorModal.open({
            title: 'No se pudo iniciar sesión',
            message: e.error?.message ?? 'Revisa tu conexión e inténtalo de nuevo.',
          }),
      });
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
        next: () => this.router.navigate(['/dashboard']),
        error: (e) =>
          this.errorModal.open({
            title: 'No se pudo crear la cuenta',
            message: e.error?.message ?? 'Revisa tu conexión e inténtalo de nuevo.',
          }),
      });
    }
  }

  closeModal(): void {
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

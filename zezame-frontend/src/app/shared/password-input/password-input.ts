import { Component, forwardRef, input, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR, ValidatorFn } from '@angular/forms';
import { LucideAngularModule, Eye, EyeOff, Check, Circle } from 'lucide-angular';

/** Requisitos de contraseña: los mismos que valida la API (AuthValidators.cs). */
export const PASSWORD_RULES: { label: string; test: (v: string) => boolean }[] = [
  { label: 'Al menos 8 caracteres', test: (v) => v.length >= 8 },
  { label: 'Una letra mayúscula', test: (v) => /[A-Z]/.test(v) },
  { label: 'Una letra minúscula', test: (v) => /[a-z]/.test(v) },
  { label: 'Un número', test: (v) => /\d/.test(v) },
];

/** Validador de formulario con la política de contraseñas de la API. */
export const strongPassword: ValidatorFn = (control) => {
  const value = (control.value ?? '') as string;
  return PASSWORD_RULES.every((r) => r.test(value)) ? null : { weakPassword: true };
};

/**
 * Campo de contraseña con botón para mostrarla y, opcionalmente, la lista de requisitos
 * visible desde el principio y marcada según se cumplen.
 */
@Component({
  selector: 'app-password-input',
  imports: [LucideAngularModule],
  providers: [
    { provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => PasswordInput), multi: true },
  ],
  template: `
    <div class="relative">
      <input
        [id]="inputId()"
        [type]="visible() ? 'text' : 'password'"
        [attr.autocomplete]="autocomplete()"
        [value]="value()"
        [disabled]="disabled()"
        (input)="onInput($any($event.target).value)"
        (blur)="onTouched()"
        placeholder="••••••••"
        class="h-12 w-full rounded-xl border-2 border-border/50 bg-background/50 px-4 pr-12 focus:outline-none focus:border-coral"
      />
      <button
        type="button"
        (click)="visible.set(!visible())"
        [attr.aria-label]="visible() ? 'Ocultar contraseña' : 'Mostrar contraseña'"
        [attr.aria-pressed]="visible()"
        class="absolute right-4 top-1/2 -translate-y-1/2"
      >
        <lucide-icon [img]="visible() ? icons.EyeOff : icons.Eye" class="w-5 h-5 text-muted-foreground"></lucide-icon>
      </button>
    </div>
    @if (showRules()) {
      <ul class="mt-2 grid grid-cols-2 gap-x-3 gap-y-1 text-xs" aria-live="polite">
        @for (rule of rules; track rule.label) {
          <li class="flex items-center gap-1.5" [class]="rule.test(value()) ? 'text-lime-600' : 'text-muted-foreground'">
            <lucide-icon [img]="rule.test(value()) ? icons.Check : icons.Circle" class="w-3.5 h-3.5"></lucide-icon>
            {{ rule.label }}
          </li>
        }
      </ul>
    }
  `,
})
export class PasswordInput implements ControlValueAccessor {
  readonly inputId = input<string>('');
  readonly autocomplete = input<string>('new-password');
  readonly showRules = input<boolean>(true);

  readonly icons = { Eye, EyeOff, Check, Circle };
  readonly rules = PASSWORD_RULES;

  readonly value = signal('');
  readonly visible = signal(false);
  readonly disabled = signal(false);

  private onChange: (v: string) => void = () => {};
  onTouched: () => void = () => {};

  onInput(v: string): void {
    this.value.set(v);
    this.onChange(v);
  }

  writeValue(v: string | null): void {
    this.value.set(v ?? '');
  }
  registerOnChange(fn: (v: string) => void): void {
    this.onChange = fn;
  }
  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }
  setDisabledState(d: boolean): void {
    this.disabled.set(d);
  }
}

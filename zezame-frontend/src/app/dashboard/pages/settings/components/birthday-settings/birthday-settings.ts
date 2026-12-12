import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { LucideAngularModule, Cake } from 'lucide-angular';
import { UserService } from 'services/user.service';
import { SelectField, type SelectOption } from '../../../../../shared/form-controls';

export const MONTHS = [
  'enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio',
  'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre',
];
// Días de cada mes contando el 29 de febrero (sin año no se sabe si es bisiesto).
const DAYS_IN_MONTH = [31, 29, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];

/** «7 de marzo». */
export function birthdayLabel(month: number, day: number): string {
  return `${day} de ${MONTHS[month - 1]}`;
}

/**
 * BL-38 (FB-02): cumpleaños opcional, solo día y mes. Para guardarlo hay que aceptar que
 * lo vea la organización; se puede quitar cuando se quiera.
 */
@Component({
  selector: 'app-birthday-settings',
  host: { class: 'block' },
  imports: [LucideAngularModule, SelectField],
  templateUrl: './birthday-settings.html',
})
export class BirthdaySettings implements OnInit {
  private users = inject(UserService);
  readonly icons = { Cake };

  readonly saved = signal<{ month: number; day: number } | null>(null);
  readonly month = signal('');
  readonly day = signal('');
  readonly consent = signal(false);
  readonly busy = signal(false);
  readonly loaded = signal(false);
  readonly status = signal('');
  readonly error = signal<string | null>(null);

  readonly monthOptions: SelectOption[] = MONTHS.map((m, i) => ({ value: String(i + 1), label: m[0].toUpperCase() + m.slice(1) }));
  readonly dayOptions = computed<SelectOption[]>(() => {
    const max = DAYS_IN_MONTH[Number(this.month() || 1) - 1];
    return Array.from({ length: max }, (_, i) => ({ value: String(i + 1), label: String(i + 1) }));
  });
  readonly canSave = computed(() => !!this.month() && !!this.day() && this.consent() && !this.busy());
  /** Hay un cambio sin guardar: solo entonces aparece el botón «Guardar». */
  readonly dirty = computed(() => {
    const s = this.saved();
    if (!this.month() || !this.day()) return false;
    return !s || String(s.month) !== this.month() || String(s.day) !== this.day();
  });
  readonly savedLabel = computed(() => {
    const s = this.saved();
    return s ? birthdayLabel(s.month, s.day) : null;
  });

  ngOnInit(): void {
    this.users.getBirthday().subscribe({
      next: (b) => {
        if (b.month && b.day) {
          this.saved.set({ month: b.month, day: b.day });
          this.month.set(String(b.month));
          this.day.set(String(b.day));
          this.consent.set(true);
        }
        this.loaded.set(true);
      },
      error: () => {
        this.loaded.set(true);
        this.error.set('No se ha podido cargar tu cumpleaños.');
      },
    });
  }

  setMonth(value: string): void {
    this.month.set(value);
    // 31 de abril no existe: se ajusta al último día del mes.
    const max = DAYS_IN_MONTH[Number(value) - 1];
    if (Number(this.day()) > max) this.day.set(String(max));
  }

  save(): void {
    if (!this.canSave()) return;
    const month = Number(this.month());
    const day = Number(this.day());
    this.busy.set(true);
    this.error.set(null);
    this.status.set('');
    this.users.setBirthday(month, day).subscribe({
      next: () => {
        this.busy.set(false);
        this.saved.set({ month, day });
        this.status.set(`Guardado: el ${birthdayLabel(month, day)}.`);
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(e?.error?.message ?? 'No se ha podido guardar. Inténtalo de nuevo.');
      },
    });
  }

  remove(): void {
    this.busy.set(true);
    this.error.set(null);
    this.status.set('');
    this.users.removeBirthday().subscribe({
      next: () => {
        this.busy.set(false);
        this.saved.set(null);
        this.month.set('');
        this.day.set('');
        this.consent.set(false);
        this.status.set('Has quitado tu cumpleaños. Tu equipo ya no lo ve.');
      },
      error: () => {
        this.busy.set(false);
        this.error.set('No se ha podido quitar. Inténtalo de nuevo.');
      },
    });
  }
}

import { Component, computed, input, model } from '@angular/core';
import { WEEKDAY_NAMES } from '../../core/services/work-week.service';

/** Minutos → «7:30». */
export function minutesLabel(minutes: number): string {
  return `${Math.floor(minutes / 60)}:${String(minutes % 60).padStart(2, '0')}`;
}

/**
 * Editor de jornada semanal: horas previstas de lunes a domingo (en horas con decimales,
 * p. ej. 7,5) y total semanal. Trabaja en minutos: `days` tiene 7 valores, lunes primero.
 */
@Component({
  selector: 'app-work-week-editor',
  host: { class: 'block' },
  standalone: true,
  template: `
    <div class="grid grid-cols-2 sm:grid-cols-4 lg:grid-cols-7 gap-3">
      @for (name of names; track name; let i = $index) {
        <label class="flex flex-col gap-1 text-sm">
          <span class="text-muted-foreground" [title]="name">{{ short[i] }}</span>
          <input
            type="number"
            min="0"
            max="24"
            step="0.25"
            inputmode="decimal"
            class="w-full px-3 py-2 rounded-lg border border-border bg-background text-foreground disabled:opacity-60"
            [attr.aria-label]="'Horas previstas el ' + name.toLowerCase()"
            [value]="hours(i)"
            [disabled]="disabled()"
            (input)="set(i, $any($event.target).value)"
          />
          <span class="text-xs text-muted-foreground">{{ label(days()[i]) }} h</span>
        </label>
      }
    </div>
    <p class="mt-3 text-sm text-muted-foreground">
      Total semanal: <span class="font-semibold text-foreground" data-testid="weekly-total">{{ weekly() }} h</span>
    </p>
  `,
})
export class WorkWeekEditor {
  /** Minutos por día, de lunes a domingo. */
  readonly days = model<number[]>([0, 0, 0, 0, 0, 0, 0]);
  readonly disabled = input(false);

  readonly names = WEEKDAY_NAMES;
  readonly short = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom'];
  readonly weekly = computed(() => minutesLabel(this.days().reduce((s, m) => s + m, 0)));
  readonly label = minutesLabel;

  hours(i: number): number {
    return Math.round(((this.days()[i] ?? 0) / 60) * 100) / 100;
  }

  set(i: number, raw: string): void {
    const value = Number(String(raw).replace(',', '.'));
    const minutes = Number.isFinite(value) ? Math.min(24 * 60, Math.max(0, Math.round(value * 60))) : 0;
    const next = [...this.days()];
    next[i] = minutes;
    this.days.set(next);
  }
}

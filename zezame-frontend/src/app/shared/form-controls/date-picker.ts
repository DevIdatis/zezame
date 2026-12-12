import {
  ChangeDetectorRef,
  Component,
  ElementRef,
  OnDestroy,
  computed,
  effect,
  inject,
  input,
  model,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { LucideAngularModule, CalendarDays, ChevronLeft, ChevronRight } from 'lucide-angular';
import { POPOVER_CLASS, attachPopover, uniqueId } from './popover';
import {
  WEEKDAYS,
  addDays,
  addMonths,
  formatDmy,
  isoParts,
  longDate,
  monthTitle,
  parseDate,
  toIso,
  todayIso,
  weekdayMon0,
} from './date-utils';

/**
 * Campo de fecha propio (BL-27). Se puede escribir (dd/mm/aaaa) o elegir en el calendario,
 * que sigue el patrón ARIA «date picker dialog»: flechas por días y semanas, Inicio/Fin de
 * la semana, Re Pág/Av Pág por meses (con Mayús, por años), Intro para elegir y Escape para
 * cerrar. Semana de lunes a domingo. El valor es 'AAAA-MM-DD' ('' si está vacío).
 */
@Component({
  selector: 'app-date-picker',
  imports: [LucideAngularModule],
  host: { class: 'block' },
  template: `
    <div
      #anchor
      class="flex w-full items-center rounded-lg border border-border bg-background focus-within:ring-2 focus-within:ring-coral/50"
      [class.opacity-50]="disabled()"
      [class]="size() === 'sm' ? 'h-8 text-xs' : 'h-10 text-sm'"
    >
      <input
        type="text"
        inputmode="numeric"
        autocomplete="off"
        placeholder="dd/mm/aaaa"
        [id]="inputId() || null"
        [attr.aria-label]="ariaLabel() || null"
        [attr.aria-invalid]="invalid() || null"
        [disabled]="disabled()"
        [value]="text()"
        (input)="text.set($any($event.target).value); invalid.set(false)"
        (blur)="commit()"
        (keydown)="onInputKey($event)"
        class="min-w-0 flex-1 bg-transparent pl-3 focus:outline-none disabled:cursor-not-allowed"
      />
      <button
        #toggleBtn
        type="button"
        aria-haspopup="dialog"
        [attr.aria-label]="open() ? 'Cerrar calendario' : 'Abrir calendario'"
        [attr.aria-expanded]="open()"
        [attr.aria-controls]="dialogId"
        [disabled]="disabled()"
        (click)="toggle()"
        class="flex h-full shrink-0 items-center px-2.5 text-muted-foreground hover:text-foreground focus:outline-none focus-visible:text-coral disabled:cursor-not-allowed"
      >
        <lucide-icon [img]="icons.CalendarDays" aria-hidden="true" class="h-4 w-4"></lucide-icon>
      </button>
    </div>
    @if (invalid()) {
      <p class="mt-1 text-xs text-destructive" aria-live="polite">{{ invalidMessage() }}</p>
    }
    @if (open()) {
      <div
        #pop
        popover="manual"
        role="dialog"
        aria-modal="false"
        [id]="dialogId"
        [attr.aria-label]="'Elegir fecha' + (ariaLabel() ? ': ' + ariaLabel() : '')"
        (keydown.escape)="$event.preventDefault(); $event.stopPropagation(); close()"
        [class]="popoverClass + ' w-72 p-3'"
      >
        <div class="mb-2 flex items-center justify-between">
          <button type="button" aria-label="Mes anterior" (click)="moveMonth(-1)"
            class="rounded-md p-1.5 hover:bg-muted focus:outline-none focus-visible:ring-2 focus-visible:ring-coral/50">
            <lucide-icon [img]="icons.ChevronLeft" aria-hidden="true" class="h-4 w-4"></lucide-icon>
          </button>
          <p class="text-sm font-semibold first-letter:uppercase" aria-live="polite" [id]="dialogId + '-title'">{{ title() }}</p>
          <button type="button" aria-label="Mes siguiente" (click)="moveMonth(1)"
            class="rounded-md p-1.5 hover:bg-muted focus:outline-none focus-visible:ring-2 focus-visible:ring-coral/50">
            <lucide-icon [img]="icons.ChevronRight" aria-hidden="true" class="h-4 w-4"></lucide-icon>
          </button>
        </div>
        <table role="grid" class="w-full text-center text-sm" [attr.aria-labelledby]="dialogId + '-title'">
          <thead>
            <tr>
              @for (w of weekdays; track w.short) {
                <th scope="col" class="pb-1 text-xs font-medium text-muted-foreground"><abbr [title]="w.long" class="no-underline">{{ w.short }}</abbr></th>
              }
            </tr>
          </thead>
          <tbody (keydown)="onGridKey($event)">
            @for (week of weeks(); track $index) {
              <tr>
                @for (day of week; track day.iso) {
                  <td class="p-0.5">
                    <button
                      type="button"
                      [attr.data-iso]="day.iso"
                      [attr.tabindex]="day.iso === focused() ? 0 : -1"
                      [attr.aria-selected]="day.iso === value()"
                      [attr.aria-current]="day.iso === today ? 'date' : null"
                      [attr.aria-label]="day.label"
                      [disabled]="day.disabled"
                      (click)="pick(day.iso)"
                      class="h-8 w-8 rounded-md text-sm focus:outline-none focus-visible:ring-2 focus-visible:ring-coral/50 disabled:cursor-not-allowed disabled:opacity-30"
                      [class]="dayClass(day.iso, day.inMonth)"
                    >{{ day.day }}</button>
                  </td>
                }
              </tr>
            }
          </tbody>
        </table>
        <div class="mt-2 flex justify-between border-t border-border pt-2 text-xs">
          <button type="button" (click)="pick(today)" [disabled]="outOfRange(today)"
            class="rounded-md px-2 py-1 font-medium text-coral hover:bg-muted disabled:opacity-40 focus:outline-none focus-visible:ring-2 focus-visible:ring-coral/50">Hoy</button>
          @if (clearable()) {
            <button type="button" (click)="clear()"
              class="rounded-md px-2 py-1 text-muted-foreground hover:bg-muted focus:outline-none focus-visible:ring-2 focus-visible:ring-coral/50">Borrar</button>
          }
        </div>
      </div>
    }
  `,
})
export class DatePicker implements OnDestroy {
  readonly value = model<string>('');
  readonly inputId = input<string>('');
  readonly ariaLabel = input<string>('');
  readonly min = input<string>('');
  readonly max = input<string>('');
  readonly clearable = input(false);
  readonly disabled = input(false);
  readonly size = input<'sm' | 'md'>('md');

  readonly icons = { CalendarDays, ChevronLeft, ChevronRight };
  readonly popoverClass = POPOVER_CLASS;
  readonly weekdays = WEEKDAYS;
  readonly dialogId = uniqueId('date-dialog');
  readonly today = todayIso();
  readonly open = signal(false);
  readonly text = signal('');
  readonly invalid = signal(false);
  /** Día con el foco en el calendario; el mes mostrado es el suyo. */
  readonly focused = signal(this.today);

  readonly title = computed(() => monthTitle(this.focused()));
  readonly invalidMessage = computed(() => {
    const min = this.min();
    const max = this.max();
    if (min && max) return `Escribe una fecha entre el ${formatDmy(min)} y el ${formatDmy(max)} (dd/mm/aaaa).`;
    if (min) return `Escribe una fecha desde el ${formatDmy(min)} (dd/mm/aaaa).`;
    if (max) return `Escribe una fecha hasta el ${formatDmy(max)} (dd/mm/aaaa).`;
    return 'Escribe la fecha como dd/mm/aaaa.';
  });
  readonly weeks = computed(() => {
    const [y, m] = isoParts(this.focused())!;
    const first = toIso(y, m, 1);
    let day = addDays(first, -weekdayMon0(first));
    const rows: { iso: string; day: number; inMonth: boolean; disabled: boolean; label: string }[][] = [];
    for (let w = 0; w < 6; w++) {
      const row = [];
      for (let i = 0; i < 7; i++) {
        const [, dm, dd] = isoParts(day)!;
        row.push({ iso: day, day: dd, inMonth: dm === m, disabled: this.outOfRange(day), label: longDate(day) });
        day = addDays(day, 1);
      }
      rows.push(row);
      if (isoParts(day)![1] !== m) break;
    }
    return rows;
  });

  private readonly host = inject(ElementRef<HTMLElement>).nativeElement as HTMLElement;
  private readonly anchor = viewChild.required<ElementRef<HTMLElement>>('anchor');
  private readonly toggleBtn = viewChild.required<ElementRef<HTMLButtonElement>>('toggleBtn');
  private readonly pop = viewChild<ElementRef<HTMLElement>>('pop');
  private readonly cdr = inject(ChangeDetectorRef);
  private detach?: () => void;

  constructor() {
    // El texto sigue al valor que llega de fuera.
    effect(() => {
      const v = this.value();
      untracked(() => {
        this.text.set(formatDmy(v));
        this.invalid.set(false);
      });
    });
    effect(() => {
      if (this.pop()) this.ensureShown();
    });
  }

  private ensureShown() {
    const pop = this.host.querySelector<HTMLElement>('[role=dialog]');
    if (pop && !this.detach) {
      this.detach = attachPopover(this.host, this.anchor().nativeElement, pop, () => this.close(false), false);
    }
  }

  ngOnDestroy() {
    this.detach?.();
  }

  dayClass(iso: string, inMonth: boolean): string {
    const parts = [iso === this.value() ? 'bg-coral text-white' : 'hover:bg-muted'];
    if (!inMonth && iso !== this.value()) parts.push('text-muted-foreground');
    if (iso === this.today) parts.push('font-semibold underline');
    return parts.join(' ');
  }

  outOfRange(iso: string): boolean {
    return (!!this.min() && iso < this.min()) || (!!this.max() && iso > this.max());
  }

  toggle() {
    if (this.open()) this.close();
    else this.openCalendar();
  }

  openCalendar() {
    if (this.disabled()) return;
    const typed = parseDate(this.text());
    this.focused.set(typed ?? (this.value() || this.clamp(this.today)));
    this.open.set(true);
    this.focusDay();
  }

  /** Pinta el calendario y lleva el foco al día enfocado (patrón de tabindex itinerante). */
  private focusDay() {
    this.cdr.detectChanges();
    this.ensureShown(); // una capa oculta (display: none) no puede recibir el foco
    const btn = this.host.querySelector<HTMLButtonElement>(`[role=dialog] [data-iso="${this.focused()}"]`);
    btn?.focus();
  }

  close(focusToggle = true) {
    this.detach?.();
    this.detach = undefined;
    this.open.set(false);
    if (focusToggle) this.toggleBtn().nativeElement.focus();
  }

  pick(iso: string) {
    if (this.outOfRange(iso)) return;
    this.setValue(iso);
    this.close();
  }

  clear() {
    this.setValue('');
    this.close();
  }

  moveMonth(delta: number) {
    this.focused.set(this.clamp(addMonths(this.focused(), delta)));
    this.cdr.detectChanges();
  }

  /** Confirma lo escrito al salir del campo o con Intro. */
  commit() {
    const raw = this.text().trim();
    if (!raw) {
      if (this.clearable()) this.setValue('');
      else this.text.set(formatDmy(this.value()));
      return;
    }
    const iso = parseDate(raw);
    if (!iso || this.outOfRange(iso)) {
      this.invalid.set(true);
      return;
    }
    this.setValue(iso);
  }

  onInputKey(e: KeyboardEvent) {
    if (e.key === 'Enter') {
      e.preventDefault();
      this.commit();
    } else if (e.key === 'ArrowDown' && e.altKey) {
      e.preventDefault();
      this.openCalendar();
    }
  }

  onGridKey(e: KeyboardEvent) {
    const f = this.focused();
    const moves: Record<string, () => string> = {
      ArrowLeft: () => addDays(f, -1),
      ArrowRight: () => addDays(f, 1),
      ArrowUp: () => addDays(f, -7),
      ArrowDown: () => addDays(f, 7),
      Home: () => addDays(f, -weekdayMon0(f)),
      End: () => addDays(f, 6 - weekdayMon0(f)),
      PageUp: () => addMonths(f, e.shiftKey ? -12 : -1),
      PageDown: () => addMonths(f, e.shiftKey ? 12 : 1),
    };
    if (moves[e.key]) {
      e.preventDefault();
      this.focused.set(this.clamp(moves[e.key]()));
      this.focusDay();
    } else if (e.key === 'Enter' || e.key === ' ') {
      e.preventDefault();
      this.pick(f);
    }
  }

  private clamp(iso: string): string {
    if (this.min() && iso < this.min()) return this.min();
    if (this.max() && iso > this.max()) return this.max();
    return iso;
  }

  private setValue(iso: string) {
    this.invalid.set(false);
    this.text.set(formatDmy(iso));
    if (iso !== this.value()) this.value.set(iso);
  }
}

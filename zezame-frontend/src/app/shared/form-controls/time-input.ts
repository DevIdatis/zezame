import {
  Component,
  afterRenderEffect,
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
import { LucideAngularModule, Clock } from 'lucide-angular';
import { POPOVER_CLASS, attachPopover, uniqueId } from './popover';
import { fromMinutes, parseTime, toMinutes } from './date-utils';

/**
 * Campo de hora propio (BL-27), formato 24 h 'hh:mm'. Se escribe ('9', '930', '9:30') o se
 * elige en la lista de horas (cada `step` minutos), con el patrón ARIA «combobox»: flecha
 * abajo/arriba abre la lista y se mueve, Intro elige, Escape cierra. Avisa del cambio en
 * cuanto lo escrito es una hora completa, para que el formulario reaccione al momento.
 */
@Component({
  selector: 'app-time-input',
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
        #field
        type="text"
        inputmode="numeric"
        autocomplete="off"
        maxlength="5"
        placeholder="hh:mm"
        role="combobox"
        aria-autocomplete="none"
        [id]="inputId() || null"
        [attr.aria-label]="ariaLabel() || null"
        [attr.aria-expanded]="open()"
        [attr.aria-controls]="listId"
        [attr.aria-activedescendant]="open() && active() >= 0 ? optionId(active()) : null"
        [attr.aria-invalid]="invalid() || null"
        [disabled]="disabled()"
        [value]="text()"
        (input)="onInput($any($event.target).value)"
        (blur)="commit()"
        (keydown)="onKey($event)"
        class="min-w-0 flex-1 bg-transparent pl-3 tabular-nums focus:outline-none disabled:cursor-not-allowed"
      />
      <button
        type="button"
        tabindex="-1"
        aria-label="Elegir hora de la lista"
        [disabled]="disabled()"
        (mousedown)="$event.preventDefault()"
        (click)="toggle()"
        class="flex h-full shrink-0 items-center px-2.5 text-muted-foreground hover:text-foreground disabled:cursor-not-allowed"
      >
        <lucide-icon [img]="icons.Clock" aria-hidden="true" class="h-4 w-4"></lucide-icon>
      </button>
    </div>
    @if (invalid()) {
      <p class="mt-1 text-xs text-coral" aria-live="polite">Escribe la hora como hh:mm (de 00:00 a 23:59).</p>
    }
    @if (open()) {
      <ul
        #list
        popover="manual"
        role="listbox"
        tabindex="-1"
        [id]="listId"
        [attr.aria-label]="ariaLabel() || 'Horas'"
        [class]="popoverClass + ' max-h-56 w-28 overflow-y-auto'"
      >
        @for (t of slots(); track t; let i = $index) {
          <li
            role="option"
            [id]="optionId(i)"
            [attr.aria-selected]="t === value()"
            (mousedown)="$event.preventDefault()"
            (mouseenter)="active.set(i)"
            (click)="choose(i)"
            class="cursor-pointer select-none rounded-md px-3 py-1 text-sm tabular-nums"
            [class.bg-muted]="i === active()"
            [class.font-semibold]="t === value()"
            [class.text-coral]="t === value()"
          >{{ t }}</li>
        }
      </ul>
    }
  `,
})
export class TimeInput implements OnDestroy {
  readonly value = model<string>('');
  readonly inputId = input<string>('');
  readonly ariaLabel = input<string>('');
  readonly step = input(15);
  readonly disabled = input(false);
  readonly size = input<'sm' | 'md'>('md');

  readonly icons = { Clock };
  readonly popoverClass = POPOVER_CLASS;
  readonly listId = uniqueId('time-list');
  readonly open = signal(false);
  readonly active = signal(-1);
  readonly text = signal('');
  readonly invalid = signal(false);
  readonly slots = computed(() => {
    const step = Math.max(1, this.step());
    return Array.from({ length: Math.ceil(1440 / step) }, (_, i) => fromMinutes(i * step));
  });

  private readonly host = inject(ElementRef<HTMLElement>).nativeElement as HTMLElement;
  private readonly anchor = viewChild.required<ElementRef<HTMLElement>>('anchor');
  private readonly field = viewChild.required<ElementRef<HTMLInputElement>>('field');
  private readonly list = viewChild<ElementRef<HTMLUListElement>>('list');
  private detach?: () => void;

  constructor() {
    effect(() => {
      const v = this.value();
      // No pisar lo que se está escribiendo si ya equivale al valor.
      untracked(() => {
        if (parseTime(this.text()) !== v) this.text.set(v);
        this.invalid.set(false);
      });
    });
    effect(() => {
      const list = this.list()?.nativeElement;
      if (list && !this.detach) {
        this.detach = attachPopover(this.host, this.anchor().nativeElement, list, () => this.close(), true);
      }
    });
    afterRenderEffect(() => {
      const el = this.list()?.nativeElement.querySelector<HTMLElement>(`#${this.optionId(this.active())}`);
      el?.scrollIntoView?.({ block: 'nearest' });
    });
  }

  ngOnDestroy() {
    this.detach?.();
  }

  optionId(i: number) {
    return `${this.listId}-${i}`;
  }

  /** Índice de la hora de la lista más cercana (por debajo) a la actual. */
  private nearest(): number {
    const v = parseTime(this.text()) ?? this.value();
    if (!v) return Math.floor((9 * 60) / Math.max(1, this.step())); // 09:00 si está vacío
    return Math.min(this.slots().length - 1, Math.floor(toMinutes(v) / Math.max(1, this.step())));
  }

  toggle() {
    if (this.open()) this.close();
    else this.openList();
    this.field().nativeElement.focus();
  }

  openList() {
    if (this.disabled()) return;
    this.active.set(this.nearest());
    this.open.set(true);
  }

  close() {
    this.detach?.();
    this.detach = undefined;
    this.open.set(false);
  }

  choose(i: number) {
    const t = this.slots()[i];
    if (t) this.setValue(t);
    this.close();
  }

  onInput(raw: string) {
    this.text.set(raw);
    this.invalid.set(false);
    // Solo se avisa al formulario cuando lo escrito ya es una hora completa ('09:30', '0930').
    const complete = /^\d{1,2}:\d{2}$/.test(raw.trim()) || /^\d{4}$/.test(raw.trim());
    const t = complete ? parseTime(raw) : null;
    if (t && t !== this.value()) this.value.set(t);
  }

  commit() {
    const raw = this.text().trim();
    if (!raw) {
      // Vacío: se queda vacío solo si ya lo estaba; si no, se restaura el valor.
      this.text.set(this.value());
      return;
    }
    const t = parseTime(raw);
    if (!t) {
      this.invalid.set(true);
      return;
    }
    this.setValue(t);
  }

  onKey(e: KeyboardEvent) {
    const n = this.slots().length;
    switch (e.key) {
      case 'ArrowDown':
      case 'ArrowUp': {
        e.preventDefault();
        if (!this.open()) {
          this.openList();
          return;
        }
        const d = e.key === 'ArrowDown' ? 1 : -1;
        this.active.set(Math.min(n - 1, Math.max(0, this.active() + d)));
        return;
      }
      case 'PageDown':
      case 'PageUp':
        if (!this.open()) return;
        e.preventDefault();
        this.active.set(Math.min(n - 1, Math.max(0, this.active() + (e.key === 'PageDown' ? 4 : -4))));
        return;
      case 'Enter':
        e.preventDefault();
        if (this.open() && this.active() >= 0) this.choose(this.active());
        else this.commit();
        return;
      case 'Escape':
        if (this.open()) {
          e.preventDefault();
          e.stopPropagation();
          this.close();
        }
        return;
      case 'Tab':
        this.close();
        return;
    }
  }

  private setValue(t: string) {
    this.invalid.set(false);
    this.text.set(t);
    if (t !== this.value()) this.value.set(t);
  }
}

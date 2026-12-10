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
  viewChild,
} from '@angular/core';
import { LucideAngularModule, Check, ChevronDown } from 'lucide-angular';
import { POPOVER_CLASS, attachPopover, uniqueId } from './popover';

export interface SelectOption {
  value: string;
  label: string;
  disabled?: boolean;
}

/**
 * Desplegable propio con el estilo de la app (BL-27). Sigue el patrón ARIA «select-only
 * combobox»: botón con role=combobox y lista con role=listbox. Teclado: flechas, Inicio/Fin,
 * Re Pág/Av Pág, Intro/Espacio para elegir, Escape para cerrar, Tab elige y sigue, y escribir
 * una letra salta a la opción que empieza por ella. Se usa con [(value)] o (valueChange).
 */
@Component({
  selector: 'app-select',
  imports: [LucideAngularModule],
  host: { class: 'block' },
  template: `
    <button
      #trigger
      type="button"
      role="combobox"
      aria-haspopup="listbox"
      [id]="inputId() || null"
      [attr.aria-label]="ariaLabel() || null"
      [attr.aria-expanded]="open()"
      [attr.aria-controls]="listId"
      [attr.aria-activedescendant]="open() && active() >= 0 ? optionId(active()) : null"
      [disabled]="disabled()"
      (click)="toggle()"
      (keydown)="onKey($event)"
      class="flex w-full items-center justify-between gap-2 rounded-lg border border-border bg-background text-left focus:outline-none focus-visible:ring-2 focus-visible:ring-coral/50 disabled:cursor-not-allowed disabled:opacity-50"
      [class]="size() === 'sm' ? 'h-8 px-2 text-xs' : 'h-10 px-3 text-sm'"
    >
      <span class="truncate" [class.text-muted-foreground]="!selected()">{{ selected()?.label ?? placeholder() }}</span>
      <lucide-icon
        [img]="icons.ChevronDown"
        aria-hidden="true"
        class="h-4 w-4 shrink-0 text-muted-foreground transition-transform"
        [class.rotate-180]="open()"
      ></lucide-icon>
    </button>
    @if (open()) {
      <ul
        #list
        popover="manual"
        role="listbox"
        tabindex="-1"
        [id]="listId"
        [attr.aria-label]="ariaLabel() || null"
        [attr.aria-labelledby]="ariaLabel() ? null : inputId() || null"
        [class]="popoverClass + ' max-h-64 overflow-y-auto'"
      >
        @for (o of options(); track o.value; let i = $index) {
          <li
            role="option"
            [id]="optionId(i)"
            [attr.aria-selected]="o.value === value()"
            [attr.aria-disabled]="o.disabled || null"
            (mousedown)="$event.preventDefault()"
            (mouseenter)="o.disabled || active.set(i)"
            (click)="choose(i)"
            class="flex cursor-pointer select-none items-center gap-2 rounded-md px-2 py-1.5"
            [class]="size() === 'sm' ? 'text-xs' : 'text-sm'"
            [class.bg-muted]="i === active()"
            [class.opacity-50]="o.disabled"
            [class.cursor-not-allowed]="o.disabled"
            [class.font-medium]="o.value === value()"
          >
            <span class="w-4 shrink-0">
              @if (o.value === value()) {
                <lucide-icon [img]="icons.Check" aria-hidden="true" class="h-4 w-4 text-coral"></lucide-icon>
              }
            </span>
            <span class="truncate">{{ o.label }}</span>
          </li>
        }
      </ul>
    }
  `,
})
export class SelectField implements OnDestroy {
  readonly value = model<string>('');
  readonly options = input<SelectOption[]>([]);
  readonly placeholder = input('Selecciona…');
  readonly inputId = input<string>('');
  readonly ariaLabel = input<string>('');
  readonly disabled = input(false);
  readonly size = input<'sm' | 'md'>('md');

  readonly icons = { Check, ChevronDown };
  readonly popoverClass = POPOVER_CLASS;
  readonly listId = uniqueId('select-list');
  readonly open = signal(false);
  readonly active = signal(-1);
  readonly selected = computed(() => this.options().find((o) => o.value === this.value()));

  private readonly host = inject(ElementRef<HTMLElement>).nativeElement as HTMLElement;
  private readonly trigger = viewChild.required<ElementRef<HTMLButtonElement>>('trigger');
  private readonly list = viewChild<ElementRef<HTMLUListElement>>('list');
  private detach?: () => void;
  private typed = '';
  private typedAt = 0;

  constructor() {
    effect(() => {
      const list = this.list()?.nativeElement;
      if (list && !this.detach) {
        this.detach = attachPopover(this.host, this.trigger().nativeElement, list, () => this.close(false));
      }
    });
    afterRenderEffect(() => {
      const i = this.active();
      const el = this.list()?.nativeElement.querySelector<HTMLElement>(`#${this.optionId(i)}`);
      el?.scrollIntoView?.({ block: 'nearest' });
    });
  }

  ngOnDestroy() {
    this.detach?.();
  }

  optionId(i: number) {
    return `${this.listId}-${i}`;
  }

  toggle() {
    if (this.open()) this.close(false);
    else this.openList();
  }

  openList(at?: number) {
    if (this.disabled()) return;
    const current = this.options().findIndex((o) => o.value === this.value());
    this.active.set(at ?? (current >= 0 ? current : this.step(-1, 1)));
    this.open.set(true);
  }

  close(focusTrigger = true) {
    this.detach?.();
    this.detach = undefined;
    this.open.set(false);
    if (focusTrigger) this.trigger().nativeElement.focus();
  }

  choose(i: number) {
    const o = this.options()[i];
    if (!o || o.disabled) return;
    if (o.value !== this.value()) this.value.set(o.value);
    this.close();
  }

  /** Siguiente índice habilitado desde `from` en la dirección `dir` (se queda en el borde). */
  private step(from: number, dir: 1 | -1, count = 1): number {
    const opts = this.options();
    let i = from;
    let last = from;
    let moved = 0;
    while (moved < count) {
      i += dir;
      if (i < 0 || i >= opts.length) break;
      if (!opts[i].disabled) {
        last = i;
        moved++;
      }
    }
    return last;
  }

  private typeAhead(key: string) {
    const now = Date.now();
    this.typed = now - this.typedAt > 700 ? key : this.typed + key;
    this.typedAt = now;
    const norm = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();
    const q = norm(this.typed);
    const opts = this.options();
    const start = this.typed.length === 1 ? this.active() + 1 : Math.max(this.active(), 0);
    for (let k = 0; k < opts.length; k++) {
      const i = (start + k) % opts.length;
      if (!opts[i].disabled && norm(opts[i].label).startsWith(q)) return i;
    }
    return -1;
  }

  onKey(e: KeyboardEvent) {
    const last = this.options().length;
    if (!this.open()) {
      if (['ArrowDown', 'ArrowUp', 'Enter', ' '].includes(e.key)) {
        e.preventDefault();
        this.openList();
      } else if (e.key === 'Home' || e.key === 'End') {
        e.preventDefault();
        this.openList(e.key === 'Home' ? this.step(-1, 1) : this.step(last, -1));
      } else if (e.key.length === 1 && !e.ctrlKey && !e.metaKey && !e.altKey) {
        const i = this.typeAhead(e.key);
        if (i >= 0) this.openList(i);
      }
      return;
    }
    switch (e.key) {
      case 'ArrowDown':
        e.preventDefault();
        this.active.set(this.step(this.active(), 1));
        break;
      case 'ArrowUp':
        e.preventDefault();
        if (e.altKey) this.choose(this.active());
        else this.active.set(this.step(this.active(), -1));
        break;
      case 'PageDown':
        e.preventDefault();
        this.active.set(this.step(this.active(), 1, 10));
        break;
      case 'PageUp':
        e.preventDefault();
        this.active.set(this.step(this.active(), -1, 10));
        break;
      case 'Home':
        e.preventDefault();
        this.active.set(this.step(-1, 1));
        break;
      case 'End':
        e.preventDefault();
        this.active.set(this.step(last, -1));
        break;
      case 'Enter':
      case ' ':
        e.preventDefault();
        this.choose(this.active());
        break;
      case 'Escape':
        // Que no cierre también el diálogo que contiene el desplegable.
        e.preventDefault();
        e.stopPropagation();
        this.close();
        break;
      case 'Tab':
        this.choose(this.active());
        break;
      default:
        if (e.key.length === 1 && !e.ctrlKey && !e.metaKey && !e.altKey) {
          const i = this.typeAhead(e.key);
          if (i >= 0) this.active.set(i);
        }
    }
  }
}

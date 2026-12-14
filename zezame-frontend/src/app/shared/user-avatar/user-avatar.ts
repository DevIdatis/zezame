import { Component, booleanAttribute, computed, input, linkedSignal } from '@angular/core';
import { environment } from '../../../environments/environment';

/** URL pública de una foto de perfil (BL-34). La clave cambia con cada subida. */
export function avatarSrc(key: string | null | undefined): string | null {
  return key ? `${environment.apiUrl}/avatars/${encodeURIComponent(key)}` : null;
}

/** Iniciales de un nombre: «José Núñez Güell» → «JN». */
export function initialsOf(name: string | null | undefined): string {
  const parts = (name ?? '').trim().split(/\s+/).filter(Boolean);
  if (!parts.length) return '?';
  const first = [...parts[0]][0] ?? '';
  const last = parts.length > 1 ? ([...parts[parts.length - 1]][0] ?? '') : '';
  return (first + last).toLocaleUpperCase('es');
}

// Fondos de la paleta de la marca, elegidos por el nombre para que cada persona tenga siempre el mismo.
// Pares de tonos vecinos (petróleo, turquesa, verde, azul): sin mezclar con el ámbar, que da grises.
const TONES = [
  'from-coral to-cyan',
  'from-cyan to-lime',
  'from-purple to-cyan',
  'from-lime to-cyan',
  'from-coral to-purple',
];

/**
 * BL-34: foto de perfil o, si no hay (o no carga), sus iniciales. Sustituye a los avatares
 * de dicebear, que enviaban un identificador a un servicio externo.
 */
@Component({
  selector: 'app-user-avatar',
  template: `
    @if (src() && !failed()) {
      <img
        [src]="src()"
        [alt]="decorative() ? '' : name()"
        class="w-full h-full object-cover"
        loading="lazy"
        (error)="failed.set(true)"
      />
    } @else {
      <span
        class="w-full h-full flex items-center justify-center bg-gradient-to-br font-display font-semibold text-white select-none"
        [class]="tone()"
        [style.font-size]="fontSize()"
        [attr.role]="decorative() ? null : 'img'"
        [attr.aria-label]="decorative() ? null : name()"
        [attr.aria-hidden]="decorative() ? 'true' : null"
        >{{ initials() }}</span
      >
    }
  `,
  host: { class: 'inline-block overflow-hidden shrink-0', '[style.width.px]': 'size()', '[style.height.px]': 'size()' },
})
export class UserAvatar {
  readonly name = input<string | null | undefined>('');
  readonly avatarKey = input<string | null | undefined>(null);
  /** Lado en píxeles. */
  readonly size = input(40);
  /** Junto a un nombre visible: no lo repite al lector de pantalla. */
  readonly decorative = input(false, { transform: booleanAttribute });

  protected readonly src = computed(() => avatarSrc(this.avatarKey()));
  /** La imagen no cargó (p. ej. se acaba de quitar): iniciales. Se reinicia con otra clave. */
  protected readonly failed = linkedSignal({ source: this.src, computation: () => false });
  protected readonly initials = computed(() => initialsOf(this.name()));
  protected readonly fontSize = computed(() => `${Math.round(this.size() * 0.4)}px`);
  protected readonly tone = computed(() => {
    let h = 0;
    for (const ch of this.name() ?? '') h = (h * 31 + ch.codePointAt(0)!) >>> 0;
    return TONES[h % TONES.length];
  });
}

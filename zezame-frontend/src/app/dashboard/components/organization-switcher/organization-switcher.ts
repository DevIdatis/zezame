import {
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  input,
  signal,
} from '@angular/core';
import { DOCUMENT, NgTemplateOutlet } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Building, Check, ChevronDown, LucideAngularModule, ShieldCheck } from 'lucide-angular';
import { AuthService } from '../../../core/services/auth.service';
import { LinkedOrganization, isTwoFactorChallenge } from '../../../core/models';
import { apiErrorMessage } from '../../../core/api-error';
import { roleName } from '../../../core/organizations';

/**
 * BL-37: organización actual y, si la persona tiene cuenta en otras con el mismo email,
 * el cambio entre ellas sin volver a escribir la contraseña.
 *
 * - `bar`: insignia de la barra superior; con otras organizaciones es un desplegable.
 * - `menu`: lista dentro del menú móvil (solo si hay otras organizaciones).
 *
 * Tras cambiar se recarga la app entera: así no queda en memoria nada de la organización
 * anterior (datos, permisos o avisos) y la sesión nueva se recupera de su cookie.
 */
@Component({
  selector: 'app-organization-switcher',
  imports: [LucideAngularModule, FormsModule, NgTemplateOutlet],
  host: {
    '(document:click)': 'onDocumentClick($event)',
    '(document:keydown.escape)': 'closeMenu()',
  },
  template: `
    @if (variant() === 'bar') {
      <div class="relative">
        @if (canSwitch()) {
          <button
            type="button"
            class="flex items-center justify-center gap-2 px-3 py-2 rounded-xl bg-card border border-border/80 hover:border-coral transition-colors"
            aria-haspopup="true"
            [attr.aria-expanded]="open()"
            aria-controls="org-switcher-panel"
            [attr.aria-label]="'Cambiar de organización (ahora: ' + current() + ')'"
            (click)="toggle()"
          >
            <lucide-icon [img]="icons.Building" class="w-5 h-5" aria-hidden="true"></lucide-icon>
            <span class="font-medium text-foreground">{{ current() }}</span>
            <lucide-icon [img]="icons.ChevronDown" class="w-4 h-4 text-muted-foreground" aria-hidden="true"></lucide-icon>
          </button>
          @if (open()) {
            <div
              id="org-switcher-panel"
              class="absolute right-0 top-full mt-2 w-80 z-50 rounded-2xl border border-border bg-card p-3 shadow-xl"
            >
              <ng-container *ngTemplateOutlet="panel" />
            </div>
          }
        } @else {
          <div class="flex items-center justify-center gap-2 px-3 py-2 rounded-xl bg-card border border-border/80">
            <lucide-icon [img]="icons.Building" class="w-5 h-5" aria-hidden="true"></lucide-icon>
            <h5 class="font-medium text-foreground">{{ current() }}</h5>
          </div>
        }
      </div>
    } @else if (canSwitch()) {
      <div class="px-4 py-3 space-y-2" role="group" aria-labelledby="org-switcher-menu-title">
        <p id="org-switcher-menu-title" class="text-sm text-muted-foreground">
          Organización: <strong class="text-foreground">{{ current() }}</strong>
        </p>
        <ng-container *ngTemplateOutlet="panel" />
      </div>
    }

    <ng-template #panel>
      @if (challenge()) {
        <form class="space-y-2" (ngSubmit)="submitCode()" aria-labelledby="org-switcher-2fa">
          <p id="org-switcher-2fa" class="flex items-center gap-2 text-sm font-semibold">
            <lucide-icon [img]="icons.ShieldCheck" class="w-4 h-4 text-cyan" aria-hidden="true"></lucide-icon>
            Código de verificación de {{ pending()?.organizationName }}
          </p>
          <label [for]="codeId()" class="sr-only">Código de tu app de autenticación o de recuperación</label>
          <input
            [id]="codeId()"
            name="code"
            type="text"
            autocomplete="one-time-code"
            maxlength="11"
            placeholder="123456"
            [(ngModel)]="code"
            class="h-11 w-full rounded-xl border-2 border-border/50 bg-background/50 px-3 text-center tracking-widest focus:border-coral"
          />
          <div class="flex justify-between gap-2 text-sm">
            <button type="button" class="text-muted-foreground hover:text-foreground" (click)="cancelCode()">Cancelar</button>
            <button
              type="submit"
              [disabled]="busy()"
              class="rounded-lg bg-coral px-3 py-1.5 font-semibold text-white disabled:opacity-60"
            >
              Verificar y cambiar
            </button>
          </div>
        </form>
      } @else {
        @if (variant() === 'bar') {
          <p class="px-2 pb-2 text-xs font-semibold uppercase tracking-wide text-muted-foreground">Cambiar de organización</p>
        }
        <ul class="space-y-1">
          @for (org of organizations(); track org.organizationId) {
            <li>
              @if (org.current) {
                <div class="flex items-center justify-between gap-3 rounded-xl bg-muted/60 px-3 py-2" aria-current="true">
                  <span class="font-medium">{{ org.organizationName }}</span>
                  <span class="flex items-center gap-1 text-xs text-muted-foreground">
                    <lucide-icon [img]="icons.Check" class="w-3.5 h-3.5" aria-hidden="true"></lucide-icon>
                    Actual
                  </span>
                </div>
              } @else {
                <button
                  type="button"
                  [disabled]="busy()"
                  (click)="switchTo(org)"
                  class="w-full flex items-center justify-between gap-3 rounded-xl px-3 py-2 text-left hover:bg-muted transition-colors disabled:opacity-60"
                  [attr.aria-label]="'Cambiar a ' + org.organizationName + ' (' + roleName(org.role) + ')'"
                >
                  <span class="font-medium">{{ org.organizationName }}</span>
                  <span class="text-xs text-muted-foreground">{{ roleName(org.role) }}</span>
                </button>
              }
            </li>
          }
        </ul>
      }
      @if (error()) {
        <p role="alert" class="mt-2 text-sm text-destructive">{{ error() }}</p>
      }
    </ng-template>
  `,
})
export class OrganizationSwitcher {
  private readonly auth = inject(AuthService);
  private readonly document = inject(DOCUMENT);
  private readonly host = inject(ElementRef<HTMLElement>);
  private readonly injector = inject(Injector);

  /** Nombre de la organización de la sesión actual. */
  readonly current = input.required<string>();
  readonly variant = input<'bar' | 'menu'>('bar');

  readonly icons = { Building, Check, ChevronDown, ShieldCheck };
  readonly roleName = roleName;

  readonly organizations = signal<LinkedOrganization[]>([]);
  readonly canSwitch = computed(() => this.organizations().some((o) => !o.current));
  readonly open = signal(false);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly challenge = signal<string | null>(null);
  readonly pending = signal<LinkedOrganization | null>(null);
  readonly codeId = computed(() => `org-switcher-code-${this.variant()}`);
  code = '';

  constructor() {
    // Solo en el navegador (en SSR no hay sesión).
    afterNextRender(() =>
      this.auth.linkedOrganizations().subscribe({
        next: (list) => this.organizations.set(list),
        error: () => this.organizations.set([]),
      }),
    );
  }

  toggle(): void {
    this.open.update((o) => !o);
    this.error.set('');
  }

  closeMenu(): void {
    if (this.variant() === 'bar') this.open.set(false);
  }

  onDocumentClick(event: MouseEvent): void {
    if (this.open() && !this.host.nativeElement.contains(event.target as Node)) this.open.set(false);
  }

  switchTo(org: LinkedOrganization): void {
    this.busy.set(true);
    this.error.set('');
    this.auth.switchOrganization(org.organizationId).subscribe({
      next: (res) => {
        if (isTwoFactorChallenge(res)) {
          this.busy.set(false);
          this.pending.set(org);
          this.challenge.set(res.challenge);
          this.code = '';
          afterNextRender(() => this.document.getElementById(this.codeId())?.focus(), { injector: this.injector });
          return;
        }
        this.reload();
      },
      error: (e) => {
        this.busy.set(false);
        this.error.set(apiErrorMessage(e, 'No se pudo cambiar de organización. Inténtalo de nuevo.'));
      },
    });
  }

  submitCode(): void {
    const challenge = this.challenge();
    const code = this.code.trim();
    if (!challenge || !code) {
      this.error.set('Escribe el código.');
      return;
    }
    this.busy.set(true);
    this.error.set('');
    this.auth.loginTwoFactor(challenge, code).subscribe({
      next: () => this.reload(),
      error: (e) => {
        this.busy.set(false);
        const message = apiErrorMessage(e, 'Revisa tu conexión e inténtalo de nuevo.');
        // Reto caducado o bloqueo: hay que empezar de nuevo.
        if (e?.status === 429 || message.includes('caducado')) this.cancelCode();
        this.error.set(message);
        this.code = '';
      },
    });
  }

  cancelCode(): void {
    this.challenge.set(null);
    this.pending.set(null);
    this.code = '';
  }

  /** Recarga completa en la organización nueva (ver la nota de la clase). */
  protected reload(): void {
    this.document.location.assign('/dashboard');
  }
}

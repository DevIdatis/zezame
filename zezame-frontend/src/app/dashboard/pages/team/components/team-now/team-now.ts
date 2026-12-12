import { Component, OnDestroy, OnInit, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { Subscription, debounceTime, Subject } from 'rxjs';
import { LucideAngularModule, Activity, Coffee, Moon, RefreshCw } from 'lucide-angular';
import { TeamStatus } from '../../../../../core/models';
import { TeamStatusService } from '../../../../../core/services/team-status.service';
import { SignalRService } from '../../../../../core/services/signalR.service';

/**
 * «Ahora mismo» (BL-29, FB-15): quién está trabajando, en pausa o sin actividad, según su
 * temporizador. Se actualiza al momento por SignalR (el aviso no trae datos: se vuelve a
 * pedir el estado y la API aplica los permisos) y, por si se pierde la conexión, cada minuto.
 */
@Component({
  selector: 'app-team-now',
  host: { class: 'block' },
  imports: [LucideAngularModule],
  template: `
    <section class="bg-card/80 backdrop-blur-sm border border-border rounded-2xl p-5" aria-labelledby="team-now-title">
      <div class="flex flex-wrap items-center justify-between gap-3 mb-4">
        <div>
          <h2 id="team-now-title" class="font-display font-semibold text-lg flex items-center gap-2">
            <span class="relative flex h-2.5 w-2.5" aria-hidden="true">
              <span class="absolute inline-flex h-full w-full rounded-full bg-lime opacity-60 animate-ping"></span>
              <span class="relative inline-flex h-2.5 w-2.5 rounded-full bg-lime"></span>
            </span>
            Ahora mismo
          </h2>
          <p class="text-sm text-muted-foreground" aria-live="polite">{{ summary() }}</p>
        </div>
        <button
          type="button"
          (click)="load()"
          [disabled]="loading()"
          class="text-sm text-muted-foreground hover:text-foreground inline-flex items-center gap-1.5 disabled:opacity-50 focus:outline-none focus-visible:ring-2 focus-visible:ring-coral/50 rounded-md px-2 py-1"
        >
          <lucide-icon [img]="icons.RefreshCw" aria-hidden="true" class="w-4 h-4" [class.animate-spin]="loading()"></lucide-icon>
          Actualizar
        </button>
      </div>

      @if (error()) {
        <p class="text-sm text-destructive">{{ error() }}</p>
      } @else if (people().length === 0 && !loading()) {
        <p class="text-sm text-muted-foreground">No hay personas que puedas ver.</p>
      } @else {
        <ul class="grid gap-2 sm:grid-cols-2 xl:grid-cols-3">
          @for (p of people(); track p.userId) {
            <li class="flex items-start gap-3 rounded-xl border border-border/50 bg-muted/20 p-3">
              <span
                class="mt-0.5 w-8 h-8 shrink-0 rounded-lg flex items-center justify-center"
                [class]="badge(p).bg"
                aria-hidden="true"
              >
                <lucide-icon [img]="badge(p).icon" class="w-4 h-4" [class]="badge(p).fg"></lucide-icon>
              </span>
              <div class="min-w-0">
                <p class="font-medium truncate">{{ p.fullName }}</p>
                <p class="text-sm" [class]="badge(p).fg">{{ stateLabel(p) }}</p>
                @if (detail(p); as d) {
                  <p class="text-xs text-muted-foreground truncate" [title]="d">{{ d }}</p>
                }
              </div>
            </li>
          }
        </ul>
      }
    </section>
  `,
})
export class TeamNow implements OnInit, OnDestroy {
  private service = inject(TeamStatusService);
  private signalR = inject(SignalRService);
  private isBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly icons = { Activity, Coffee, Moon, RefreshCw };
  readonly people = signal<TeamStatus[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  /** Reloj para que «desde hace…» avance sin pedir nada a la API. */
  readonly now = signal(Date.now());

  readonly summary = computed(() => {
    const list = this.people();
    const count = (s: TeamStatus['state']) => list.filter((p) => p.state === s).length;
    const w = count('working');
    const p = count('paused');
    const i = count('idle');
    return `${w} trabajando · ${p} en pausa · ${i} sin actividad`;
  });

  private changes = new Subject<void>();
  private subs: Subscription[] = [];
  private pollId?: number;
  private tickId?: number;

  ngOnInit(): void {
    this.load();
    if (!this.isBrowser) return;
    this.subs.push(this.changes.pipe(debounceTime(300)).subscribe(() => this.load()));
    this.subs.push(this.signalR.onTeamStatusChanged(() => this.changes.next()));
    this.pollId = window.setInterval(() => this.load(), 60_000);
    this.tickId = window.setInterval(() => this.now.set(Date.now()), 30_000);
  }

  ngOnDestroy(): void {
    this.subs.forEach((s) => s.unsubscribe());
    if (this.pollId) clearInterval(this.pollId);
    if (this.tickId) clearInterval(this.tickId);
  }

  load(): void {
    this.loading.set(true);
    this.service.get().subscribe({
      next: (list) => {
        this.people.set(list);
        this.error.set(null);
        this.loading.set(false);
        this.now.set(Date.now());
      },
      error: () => {
        this.error.set('No se pudo cargar el estado del equipo.');
        this.loading.set(false);
      },
    });
  }

  badge(p: TeamStatus) {
    switch (p.state) {
      case 'working':
        return { icon: Activity, bg: 'bg-lime/15', fg: 'text-success' };
      case 'paused':
        return { icon: Coffee, bg: 'bg-yellow/20', fg: 'text-warning' };
      default:
        return { icon: Moon, bg: 'bg-muted', fg: 'text-muted-foreground' };
    }
  }

  stateLabel(p: TeamStatus): string {
    const since = p.since ? ` desde ${this.clock(p.since)} (${this.ago(p.since)})` : '';
    if (p.state === 'working') return `Trabajando${since}`;
    if (p.state === 'paused') return `En pausa${since}`;
    return 'Sin actividad';
  }

  detail(p: TeamStatus): string | null {
    if (p.state === 'working') {
      const what = [p.projectName ?? 'Sin proyecto', p.activityName ?? p.description].filter(Boolean);
      return what.join(' · ');
    }
    if (p.state === 'idle' && p.lastActivityAt) return `Último registro: ${this.clock(p.lastActivityAt)}`;
    return null;
  }

  /** «09:12» si es de hoy, «ayer 18:05» o «lun 7, 18:05». */
  clock(iso: string): string {
    const d = new Date(iso);
    const time = d.toLocaleTimeString('es-ES', { hour: '2-digit', minute: '2-digit' });
    const today = new Date(this.now());
    const yesterday = new Date(this.now() - 86_400_000);
    if (d.toDateString() === today.toDateString()) return time;
    if (d.toDateString() === yesterday.toDateString()) return `ayer ${time}`;
    return `${d.toLocaleDateString('es-ES', { weekday: 'short', day: 'numeric' })}, ${time}`;
  }

  /** «5 min», «1 h 20 min». */
  ago(iso: string): string {
    const min = Math.max(0, Math.floor((this.now() - new Date(iso).getTime()) / 60_000));
    if (min < 60) return `${min} min`;
    const h = Math.floor(min / 60);
    const m = min % 60;
    return m ? `${h} h ${m} min` : `${h} h`;
  }
}

import { NgTemplateOutlet } from '@angular/common';
import { HoursHmPipe } from '../../../core/hours-hm.pipe';
import { Component, computed, inject, OnDestroy, OnInit, signal } from '@angular/core';
import {
  LucideAngularModule,
  Clock,
  Play,
  Pause,
  Square,
  Plus,
  Calendar,
  TrendingUp,
  Zap,
  Target,
  ChevronRight,
  Sparkles,
  Coffee,
  LucideIconData,
} from 'lucide-angular';
import { RouterLink } from '@angular/router';
import { TimeService } from 'services/time.service';
import { AuthService } from 'services/auth.service';
import { ProjectService } from 'services/project.service';
import { distinctUntilChanged, Subject, takeUntil } from 'rxjs';
import { EntryType, Project, TimeEntry } from '../../../core/models';
import { formatSecondsHm } from '../../../core/time-format';
import { ReportService } from '../../../core/services/report.service';
import { ErrorModalService } from '../../../core/services/error-modal.service';
import { apiErrorMessage } from '../../../core/api-error';
import { browserTimeZone } from '../../../core/time-zone.interceptor';
import { RecentItem, localToday, panelData, panelWindow } from './panel-data';
import { UpcomingBirthdays } from './components/upcoming-birthdays/upcoming-birthdays';
import { WorkWeekService, weekdayIndex } from '../../../core/services/work-week.service';
import { BreakdownPeriod, BreakDownDialog } from './components/break-down-dialog/break-down-dialog';
import {
  AssignActivityDialog,
  AssignSelection,
} from './components/assign-activity-dialog/assign-activity-dialog';

interface Stat {
  label: string;
  value: string;
  icon: LucideIconData;
  color: string;
  period?: BreakdownPeriod;
  emoji: string;
}

type TimerStatus = 'idle' | 'working' | 'paused';

/** «10 h 05 min» (o «2 días y 3 h»), como en el aviso por email. */
export function forgottenElapsed(seconds: number): string {
  const minutes = Math.floor(seconds / 60);
  const hours = Math.floor(minutes / 60);
  if (hours >= 48) return `${Math.floor(hours / 24)} días y ${hours % 24} h`;
  return `${hours} h ${String(minutes % 60).padStart(2, '0')} min`;
}

@Component({
  selector: 'app-timer',
  imports: [HoursHmPipe, LucideAngularModule, BreakDownDialog, AssignActivityDialog, RouterLink, UpcomingBirthdays, NgTemplateOutlet],
  templateUrl: './timer.html',
  styleUrl: './timer.scss',
})
export class Timer implements OnInit, OnDestroy {
  private time = inject(TimeService);
  protected auth = inject(AuthService);
  private projectService = inject(ProjectService);
  private workWeek = inject(WorkWeekService);
  private reports = inject(ReportService);
  private errorModal = inject(ErrorModalService);

  private destroy$ = new Subject<void>();
  private intervalId: number | null = null;

  // ===== STATE =====
  status = signal<TimerStatus>('idle');
  elapsed = signal(0); // segundos sesión actual
  entries = signal<TimeEntry[]>([]);
  todayWorkSeconds = signal(0); // total trabajo cerrado hoy (segundos)

  // ===== DERIVED =====
  isRunning = computed(() => this.status() === 'working');

  workElapsed = computed(() => {
    const currentSession = this.isRunning() ? this.elapsed() : 0;
    return this.todayWorkSeconds() + currentSession; // Sesión actual (work o break)
  });
  // Icons
  icons = {
    Clock,
    Play,
    Pause,
    Square,
    Plus,
    Calendar,
    TrendingUp,
    Zap,
    Target,
    ChevronRight,
    Sparkles,
    Coffee,
  };

  // State signals
  isTimerRunning = signal(false);
  breakdownPeriod = signal<BreakdownPeriod | null>(null);
  currentTask = signal('Sin actividad');
  assignOpen = signal(false);

  // Proyectos reales del usuario (para "Proyectos Activos" y el diálogo de asociación)
  projects = signal<Project[]>([]);
  // Actividad asociada a la próxima sesión (id real o null si es texto libre)
  currentActivity = signal<{ id: string | null; name: string } | null>(null);

  // Proyectos en el formato que espera el diálogo de asociación
  dialogProjects = computed(() =>
    this.projects().map((p) => ({ id: p.id, name: p.name, color: p.color })),
  );

  // Meta del día: la jornada prevista para hoy (de la persona o de su organización).
  // null mientras carga; 0 = hoy no hay jornada prevista.
  readonly goalSeconds = signal<number | null>(null);
  readonly goalLabel = computed(() => this.formatHm(this.goalSeconds() ?? 0));
  readonly goalProgress = computed(() => {
    const goal = this.goalSeconds();
    if (!goal) return this.workElapsed() > 0 ? 100 : 0;
    return Math.min(100, Math.round((this.workElapsed() / goal) * 100));
  });
  /** Perímetro del anillo de la meta (r = 52 en el SVG). */
  readonly goalCircumference = 2 * Math.PI * 52;
  readonly workedTodayLabel = computed(() => this.formatHm(this.workElapsed()));
  readonly goalRemainingLabel = computed(() => {
    const remaining = (this.goalSeconds() ?? 0) - this.workElapsed();
    return remaining > 0 ? this.formatHm(remaining) : null;
  });

  // Totales reales (segundos de trabajo cerrados; la sesión en curso se suma aparte)
  weekWorkSeconds = signal(0);
  monthWorkSeconds = signal(0);
  todayBreakSeconds = signal(0);
  recentActivity = signal<RecentItem[]>([]);

  private readonly currentWork = computed(() => (this.isRunning() ? this.elapsed() : 0));
  private readonly currentBreak = computed(() => (this.status() === 'paused' ? this.elapsed() : 0));

  // Stats computados automáticamente (incluyen la sesión en curso)
  stats = computed<Stat[]>(() => [
    {
      label: 'Hoy',
      value: formatSecondsHm(this.workElapsed()),
      icon: Clock,
      color: 'coral',
      period: 'day',
      emoji: '⏱️',
    },
    {
      label: 'Esta semana',
      value: formatSecondsHm(this.weekWorkSeconds() + this.currentWork()),
      icon: Calendar,
      color: 'cyan',
      period: 'week',
      emoji: '📅',
    },
    {
      label: 'Este mes',
      value: formatSecondsHm(this.monthWorkSeconds() + this.currentWork()),
      icon: TrendingUp,
      color: 'yellow',
      period: 'month',
      emoji: '📈',
    },
    {
      label: 'Pausas hoy (no cuentan)',
      value: formatSecondsHm(this.todayBreakSeconds() + this.currentBreak()),
      icon: Coffee,
      color: 'lime',
      emoji: '☕',
    },
  ]);

  currentProject = signal<Project | null>(null);

  ngOnInit(): void {
    this.subscribeToTimer();
    this.loadToday();
    this.loadProjects();
    this.loadGoal();
    this.time.reminders().subscribe({
      next: (r) => this.forgottenHours.set(r.forgottenTimerHours),
      error: () => {},
    });
  }

  // ===== BL-31: temporizador olvidado =====
  /** Horas con el mismo registro abierto a partir de las que se avisa (lo dice la API). */
  readonly forgottenHours = signal(10);
  /** Inicio del registro abierto (trabajo o pausa). */
  private readonly openSince = signal<string | null>(null);
  /** Registro para el que la persona dijo «Sigo trabajando». */
  private readonly keptRunning = signal<string | null>(null);
  readonly forgotten = computed(
    () =>
      this.status() !== 'idle' &&
      this.elapsed() >= this.forgottenHours() * 3600 &&
      this.keptRunning() !== this.openSince(),
  );
  readonly forgottenLabel = computed(() => forgottenElapsed(this.elapsed()));

  keepRunning(): void {
    this.keptRunning.set(this.openSince());
  }

  private loadGoal(): void {
    this.workWeek.mine().subscribe({
      next: (w) => this.goalSeconds.set((w.days[weekdayIndex(new Date())] ?? 0) * 60),
      error: () => this.goalSeconds.set(0),
    });
  }

  private loadProjects(): void {
    this.projectService.list().subscribe({
      next: (list) => {
        this.projects.set(list);
        if (!this.currentProject() && list.length > 0) {
          this.currentProject.set(list[0]);
        }
      },
      error: (err) => console.error('Error cargando proyectos:', err),
    });
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
    this.clearInterval();
  }

  private subscribeToTimer(): void {
    this.time.current$
      .pipe(
        takeUntil(this.destroy$),
        distinctUntilChanged((a, b) => a?.id === b?.id && a?.endTime === b?.endTime),
      )
      .subscribe((entry) => {
        this.clearInterval();
        // Refresca el trabajo cerrado de hoy en cada transición (start/pausa/reanudar/stop)
        this.loadToday();

        this.openSince.set(entry?.startTime ?? null);
        if (!entry) {
          this.status.set('idle');
          this.elapsed.set(0);
          this.isTimerRunning.set(false);
          return;
        }

        if (entry.type === EntryType.Break) {
          // En pausa el contador de trabajo se congela; el tiempo de pausa se cuenta aparte.
          this.status.set('paused');
          this.isTimerRunning.set(false);
          this.startTick(entry.startTime);
          return;
        }

        this.status.set('working');
        this.isTimerRunning.set(true);
        this.startTick(entry.startTime);
      });
  }

  private startTick(startTime: string): void {
    this.updateElapsed(startTime);
    this.intervalId = window.setInterval(() => this.updateElapsed(startTime), 1000);
  }

  private updateElapsed(startTime: string): void {
    const seconds = Math.floor((Date.now() - new Date(startTime).getTime()) / 1000);
    this.elapsed.set(seconds);
  }

  private clearInterval(): void {
    if (this.intervalId !== null) {
      clearInterval(this.intervalId);
      this.intervalId = null;
    }
  }

  private loadToday(): void {
    this.time.listToday().subscribe({
      next: (list) => {
        this.entries.set(list);
        this.recalculateTodayWork(list);
      },
      error: (err) => console.error('Error cargando entradas:', err),
    });
    this.loadTotals();
  }

  /**
   * Semana (lunes a domingo), mes natural y actividad reciente de los últimos 7 días, con las
   * mismas cuentas que Reportes (BL-28): una sola consulta al informe por rango, en días
   * locales de la zona del perfil. Las fechas se calculan primero con la zona del navegador;
   * si la API responde con otra (la del perfil), se repite una vez con esa.
   */
  private loadTotals(zone: string | null = browserTimeZone(), retried = false): void {
    const today = localToday(zone);
    const w = panelWindow(today);
    this.reports.getRange(w.from, w.to).subscribe({
      next: (report) => {
        if (!retried && report.timeZone && report.timeZone !== zone) {
          this.loadTotals(report.timeZone, true);
          return;
        }
        const data = panelData(report, today);
        this.weekWorkSeconds.set(data.weekSeconds);
        this.monthWorkSeconds.set(data.monthSeconds);
        this.recentActivity.set(data.recent);
      },
      error: (err) => console.error('Error cargando totales:', err),
    });
  }

  private closedSeconds(list: TimeEntry[], type: EntryType): number {
    return list
      .filter((e) => e.type === type && e.endTime)
      .reduce((sum, e) => sum + this.entrySeconds(e), 0);
  }

  private entrySeconds(e: TimeEntry): number {
    return Math.max(0, Math.floor((new Date(e.endTime!).getTime() - new Date(e.startTime).getTime()) / 1000));
  }

  recentDuration(item: RecentItem): string {
    return this.formatHm(item.minutes * 60);
  }

  /** «Continuar»: arranca el temporizador con el mismo proyecto y la misma tarea. */
  continueActivity(item: RecentItem): void {
    if (this.status() !== 'idle') return;
    this.currentProject.set(this.projects().find((p) => p.id === item.projectId) ?? null);
    this.currentActivity.set({ id: item.activityId, name: item.task });
    this.currentTask.set(item.task);
    this.time
      .start(item.startDescription ?? undefined, item.projectId ?? undefined, item.activityId ?? undefined)
      .subscribe({
        error: (err) =>
          this.errorModal.open({
            title: 'No se pudo continuar',
            message: apiErrorMessage(err, 'No se pudo iniciar el temporizador. Inténtalo de nuevo.'),
          }),
      });
  }

  openBreakdown(period?: BreakdownPeriod) {
    if (period) {
      this.breakdownPeriod.set(period);
    }
  }

  closeBreakdown() {
    this.breakdownPeriod.set(null);
  }

  openAssign() {
    this.assignOpen.set(true);
  }

  closeAssign() {
    this.assignOpen.set(false);
  }

  onAssign(event: AssignSelection) {
    const project = this.projects().find((p) => p.id === event.projectId);
    if (project) this.currentProject.set(project);
    this.currentActivity.set({ id: event.activityId, name: event.activityName });
    this.currentTask.set(event.activityName);
  }

  private recalculateTodayWork(list: TimeEntry[]): void {
    let totalSeconds = 0;

    // Solo entradas de trabajo YA CERRADAS. La sesión en curso se suma aparte
    // (workElapsed), así el contador acumula a través de las pausas sin reiniciarse.
    for (const entry of list) {
      if (entry.type !== 0) continue;
      if (!entry.endTime) continue;

      const start = new Date(entry.startTime).getTime();
      const end = new Date(entry.endTime).getTime();
      totalSeconds += Math.floor((end - start) / 1000);
    }

    this.todayWorkSeconds.set(totalSeconds);
    this.todayBreakSeconds.set(this.closedSeconds(list, EntryType.Break));
  }

  start(): void {
    const project = this.currentProject();
    const activity = this.currentActivity();
    this.time.start(activity?.name, project?.id, activity?.id ?? undefined).subscribe();
  }

  pause(): void {
    this.time.pause().subscribe();
  }

  resume(): void {
    this.time.resume().subscribe();
  }

  stop(): void {
    this.time.stop().subscribe({
      next: () => {
        this.status.set('idle');
        this.elapsed.set(0);
        this.clearInterval();
        this.loadToday();
      },
    });
  }

  format(totalSeconds: number): string {
    const h = Math.floor(totalSeconds / 3600)
      .toString()
      .padStart(2, '0');
    const m = Math.floor((totalSeconds % 3600) / 60)
      .toString()
      .padStart(2, '0');
    const s = (totalSeconds % 60).toString().padStart(2, '0');
    return `${h}:${m}:${s}`;
  }

  // Formato "Xh YYm" (para la meta del día)
  formatHm(totalSeconds: number): string {
    const h = Math.floor(totalSeconds / 3600);
    const m = Math.floor((totalSeconds % 3600) / 60);
    return h > 0 ? `${h}h ${m.toString().padStart(2, '0')}m` : `${m}m`;
  }
}

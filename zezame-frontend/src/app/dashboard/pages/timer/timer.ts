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
import { WorkWeekService, weekdayIndex } from '../../../core/services/work-week.service';
import { BreakdownPeriod, BreakDownDialog } from './components/break-down-dialog/break-down-dialog';
import {
  AssignActivityDialog,
  AssignSelection,
} from './components/assign-activity-dialog/assign-activity-dialog';

interface RecentActivity {
  id: string;
  project: string;
  task: string;
  duration: string;
  time: string;
}

interface Stat {
  label: string;
  value: string;
  icon: LucideIconData;
  color: string;
  period?: BreakdownPeriod;
  emoji: string;
}

type TimerStatus = 'idle' | 'working' | 'paused';

@Component({
  selector: 'app-timer',
  imports: [HoursHmPipe, LucideAngularModule, BreakDownDialog, AssignActivityDialog, RouterLink],
  templateUrl: './timer.html',
  styleUrl: './timer.scss',
})
export class Timer implements OnInit, OnDestroy {
  private time = inject(TimeService);
  protected auth = inject(AuthService);
  private projectService = inject(ProjectService);
  private workWeek = inject(WorkWeekService);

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
  readonly workedTodayLabel = computed(() => this.formatHm(this.workElapsed()));
  readonly goalRemainingLabel = computed(() => {
    const remaining = (this.goalSeconds() ?? 0) - this.workElapsed();
    return remaining > 0 ? this.formatHm(remaining) : null;
  });

  // Totales reales (segundos de trabajo cerrados; la sesión en curso se suma aparte)
  weekWorkSeconds = signal(0);
  monthWorkSeconds = signal(0);
  todayBreakSeconds = signal(0);
  recentActivity = signal<RecentActivity[]>([]);

  private readonly currentWork = computed(() => (this.isRunning() ? this.elapsed() : 0));
  private readonly currentBreak = computed(() => (this.status() === 'paused' ? this.elapsed() : 0));

  // Stats computados automáticamente (incluyen la sesión en curso)
  stats = computed<Stat[]>(() => [
    {
      label: 'Hoy',
      value: this.format(this.workElapsed()),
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
        this.loadTotals();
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

  /** Semana (lunes a domingo), mes natural y actividad reciente de los últimos 7 días. */
  private loadTotals(): void {
    const now = new Date();
    const weekStart = new Date(now);
    weekStart.setHours(0, 0, 0, 0);
    weekStart.setDate(weekStart.getDate() - ((weekStart.getDay() + 6) % 7));
    const weekEnd = new Date(weekStart);
    weekEnd.setDate(weekEnd.getDate() + 7);
    weekEnd.setMilliseconds(-1);

    const monthStart = new Date(now.getFullYear(), now.getMonth(), 1);
    const monthEnd = new Date(now.getFullYear(), now.getMonth() + 1, 1);
    monthEnd.setMilliseconds(-1);

    this.time.list(weekStart, weekEnd).subscribe((list) => this.weekWorkSeconds.set(this.closedSeconds(list, EntryType.Work)));
    this.time.list(monthStart, monthEnd).subscribe((list) => this.monthWorkSeconds.set(this.closedSeconds(list, EntryType.Work)));

    const recentFrom = new Date(now);
    recentFrom.setHours(0, 0, 0, 0);
    recentFrom.setDate(recentFrom.getDate() - 6);
    const todayEnd = new Date(now);
    todayEnd.setHours(23, 59, 59, 999);
    this.time.list(recentFrom, todayEnd).subscribe((list) => this.buildRecent(list));
  }

  private closedSeconds(list: TimeEntry[], type: EntryType): number {
    return list
      .filter((e) => e.type === type && e.endTime)
      .reduce((sum, e) => sum + this.entrySeconds(e), 0);
  }

  private entrySeconds(e: TimeEntry): number {
    return Math.max(0, Math.floor((new Date(e.endTime!).getTime() - new Date(e.startTime).getTime()) / 1000));
  }

  private buildRecent(list: TimeEntry[]): void {
    const projectName = (id?: string | null) =>
      (id && this.projects().find((p) => p.id === id)?.name) || 'Sin proyecto';
    const today = new Date().toDateString();
    const yesterday = new Date(Date.now() - 86_400_000).toDateString();
    const dayLabel = (d: Date) =>
      d.toDateString() === today
        ? 'Hoy'
        : d.toDateString() === yesterday
          ? 'Ayer'
          : d.toLocaleDateString('es-ES', { weekday: 'short', day: 'numeric' });

    this.recentActivity.set(
      list
        .filter((e) => e.type === EntryType.Work && e.endTime)
        .sort((a, b) => new Date(b.startTime).getTime() - new Date(a.startTime).getTime())
        .slice(0, 5)
        .map((e) => {
          const start = new Date(e.startTime);
          return {
            id: e.id,
            project: projectName(e.projectId),
            task: e.description || 'Sin descripción',
            duration: this.formatHm(this.entrySeconds(e)),
            time: `${dayLabel(start)}, ${start.toLocaleTimeString('es-ES', { hour: '2-digit', minute: '2-digit' })}`,
          };
        }),
    );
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

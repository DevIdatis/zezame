import {
  Component,
  EventEmitter,
  Input,
  OnChanges,
  Output,
  SimpleChanges,
  computed,
  inject,
  signal,
} from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { LucideAngularModule, Search, Plus, Check, Folder, Sparkles, X, User } from 'lucide-angular';
import { ActivityService } from 'services/activity.service';
import { AuthService } from 'services/auth.service';
import { AuthorizationService } from 'services/authorization.service';
import { OrganizationRole } from '../../../../../core/enum/organization-role.enum';
import { apiErrorMessage } from '../../../../../core/api-error';
import { ACTIVITY_STATUS_LABELS, Activity, ActivityStatus } from '../../../../../core/models';

export interface ProjectOption {
  id: string;
  name: string;
  color: string;
}

export interface AssignSelection {
  projectId: string | null;
  activityId: string | null;
  activityName: string;
}

/** Tareas con las que tiene sentido registrar tiempo (ni hechas ni canceladas). */
const isOpen = (a: Activity) => a.status === 'Todo' || a.status === 'InProgress';

/**
 * Diálogo del «+» del temporizador (BL-19): mis tareas asignadas, tareas del proyecto,
 * creación real de tareas (quien gestiona proyectos) o una nota libre.
 */
@Component({
  selector: 'app-assign-activity-dialog',
  imports: [LucideAngularModule],
  templateUrl: './assign-activity-dialog.html',
  styleUrl: './assign-activity-dialog.scss',
})
export class AssignActivityDialog implements OnChanges {
  private activityService = inject(ActivityService);
  private authorization = inject(AuthorizationService);
  private readonly me = toSignal(inject(AuthService).currentUser$);

  @Input() open = false;
  @Input() projects: ProjectOption[] = [];
  @Input() initialProjectId?: string;

  @Output() openChange = new EventEmitter<boolean>();
  @Output() assign = new EventEmitter<AssignSelection>();

  Search = Search;
  Plus = Plus;
  Check = Check;
  Folder = Folder;
  Sparkles = Sparkles;
  X = X;
  User = User;

  selectedProjectId = signal<string | null>(null);
  /** Tarea elegida (de «Mis tareas» o del proyecto). */
  selectedActivity = signal<Activity | null>(null);
  customActivity = signal('');
  search = signal('');

  activities = signal<Activity[]>([]);
  loadingActivities = signal(false);
  myTasks = signal<Activity[]>([]);
  creating = signal(false);
  error = signal<string | null>(null);

  /** Managers, admins y owners pueden crear tareas (la API comprueba además el proyecto). */
  readonly canCreate = computed(() => this.authorization.hasMinimumRole(OrganizationRole.Manager));

  filtered = computed<Activity[]>(() => {
    const q = this.search().toLowerCase();
    return this.activities().filter((a) => isOpen(a) && a.name.toLowerCase().includes(q));
  });

  selectedProject = computed<ProjectOption | undefined>(() =>
    this.projects.find((p) => p.id === this.selectedProjectId()),
  );

  selectedActivityId = computed(() => this.selectedActivity()?.id ?? null);

  ngOnChanges(changes: SimpleChanges): void {
    // Al abrirse, inicializa la selección, carga mis tareas y las del proyecto
    if (changes['open'] && this.open) {
      const projectId = this.initialProjectId ?? this.projects[0]?.id ?? null;
      this.selectedActivity.set(null);
      this.customActivity.set('');
      this.search.set('');
      this.error.set(null);
      this.setProject(projectId);
      this.activityService.mine().subscribe({
        next: (list) => this.myTasks.set(list.filter(isOpen)),
        error: () => this.myTasks.set([]),
      });
    }
  }

  statusLabel(a: Activity): string {
    return ACTIVITY_STATUS_LABELS[a.status as ActivityStatus] ?? a.status;
  }

  selectProject(id: string): void {
    this.selectedActivity.set(null);
    this.setProject(id);
  }

  private setProject(id: string | null): void {
    this.selectedProjectId.set(id);
    this.activities.set([]);
    if (!id) return;

    this.loadingActivities.set(true);
    this.activityService.byProject(id).subscribe({
      next: (list) => {
        // Si en el intervalo se cambió de proyecto, se descarta la respuesta.
        if (this.selectedProjectId() !== id) return;
        this.activities.set(list);
        this.loadingActivities.set(false);
      },
      error: (err) => {
        this.error.set(apiErrorMessage(err, 'No se pudieron cargar las tareas del proyecto.'));
        this.loadingActivities.set(false);
      },
    });
  }

  selectActivity(a: Activity): void {
    this.selectedActivity.set(a);
    this.customActivity.set('');
  }

  /** Mis tareas: elige a la vez su proyecto y la tarea. */
  selectMyTask(a: Activity): void {
    if (a.projectId !== this.selectedProjectId()) this.setProject(a.projectId);
    this.selectActivity(a);
  }

  onSearchInput(value: string): void {
    this.search.set(value);
  }

  onCustomInput(value: string): void {
    this.customActivity.set(value);
    if (value) this.selectedActivity.set(null);
  }

  /** Crea la tarea en el proyecto elegido, asignada a mí, y la deja seleccionada. */
  createTask(): void {
    const name = this.customActivity().trim();
    const projectId = this.selectedProjectId();
    if (!name || !projectId || !this.canCreate() || this.creating()) return;
    this.creating.set(true);
    this.error.set(null);
    this.activityService.create({ name, projectId, assignedToId: this.me()?.id ?? null }).subscribe({
      next: (created) => {
        this.activities.update((list) => [...list, created]);
        this.myTasks.update((list) => [...list, created]);
        this.customActivity.set('');
        this.selectActivity(created);
        this.creating.set(false);
      },
      error: (err) => {
        this.error.set(apiErrorMessage(err, 'No se pudo crear la tarea.'));
        this.creating.set(false);
      },
    });
  }

  get canAssign(): boolean {
    return !!this.customActivity().trim() || this.selectedActivity() !== null;
  }

  handleAssign(): void {
    const custom = this.customActivity().trim();
    const selected = this.selectedActivity();
    if (!custom && !selected) return;

    // Nota libre: sin tarea, con el proyecto elegido (opcional).
    this.assign.emit(
      custom
        ? { projectId: this.selectedProject()?.id ?? null, activityId: null, activityName: custom }
        : { projectId: selected!.projectId, activityId: selected!.id, activityName: selected!.name },
    );
    this.close();
  }

  close(): void {
    this.openChange.emit(false);
  }
}

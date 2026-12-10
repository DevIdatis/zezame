import { Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { LucideAngularModule, X, Plus, Pencil, Trash2, Check, Clock, User as UserIcon } from 'lucide-angular';
import { ActivityService } from '../../../../../core/services/activity.service';
import { ProjectService } from 'services/project.service';
import { AuthService } from 'services/auth.service';
import { AuthorizationService } from 'services/authorization.service';
import { OrganizationRole } from '../../../../../core/enum/organization-role.enum';
import { apiErrorMessage } from '../../../../../core/api-error';
import { ConfirmDialog } from '../../../../../shared/confirm-dialog/confirm-dialog';
import {
  ACTIVITY_STATUS_LABELS,
  Activity,
  ActivityStatus,
  Project,
  UpdateActivityRequest,
  UserOrgDto,
} from '../../../../../core/models';
import { SelectField, type SelectOption } from '../../../../../shared/form-controls';

const STATUS_ORDER: ActivityStatus[] = ['InProgress', 'Todo', 'Done', 'Cancelled'];

/** Borrador del formulario de alta/edición (horas estimadas como texto, p. ej. «1,5»). */
interface Draft {
  name: string;
  description: string;
  assignedToId: string;
  estimateHours: string;
}

const EMPTY_DRAFT: Draft = { name: '', description: '', assignedToId: '', estimateHours: '' };

/**
 * Tareas de un proyecto (BL-20): alta, edición, asignación, estado y borrado.
 * Quien gestiona el proyecto (Manager o superior con acceso) puede todo; la persona
 * asignada puede cambiar el estado de su tarea. El resto solo la ve.
 */
@Component({
  selector: 'app-project-tasks-dialog',
  imports: [LucideAngularModule, ConfirmDialog, SelectField],
  templateUrl: './project-tasks-dialog.html',
})
export class ProjectTasksDialog {
  private activities = inject(ActivityService);
  private projects = inject(ProjectService);
  private authorization = inject(AuthorizationService);
  private readonly me = toSignal(inject(AuthService).currentUser$);

  readonly open = input(false);
  readonly project = input<Project | null>(null);
  readonly closed = output<void>();
  /** Algo cambió (para refrescar el progreso del proyecto). */
  readonly changed = output<void>();

  readonly icons = { X, Plus, Pencil, Trash2, Check, Clock, UserIcon };
  readonly statuses = STATUS_ORDER;
  readonly statusLabel = ACTIVITY_STATUS_LABELS;
  readonly statusOptions: SelectOption[] = STATUS_ORDER.map((s) => ({ value: s, label: ACTIVITY_STATUS_LABELS[s] }));

  readonly tasks = signal<Activity[]>([]);
  readonly members = signal<UserOrgDto[]>([]);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly busyId = signal<string | null>(null);
  readonly hideCancelled = signal(true);

  /** null = cerrado; 'new' = alta; id = edición. */
  readonly editing = signal<'new' | string | null>(null);
  readonly draft = signal<Draft>({ ...EMPTY_DRAFT });
  readonly saving = signal(false);
  readonly toDelete = signal<Activity | null>(null);

  readonly canManage = computed(() => this.authorization.hasMinimumRole(OrganizationRole.Manager));

  readonly sorted = computed(() =>
    [...this.tasks()]
      .filter((t) => !(this.hideCancelled() && t.status === 'Cancelled'))
      .sort((a, b) => STATUS_ORDER.indexOf(a.status as ActivityStatus) - STATUS_ORDER.indexOf(b.status as ActivityStatus)),
  );
  readonly counts = computed(() => {
    const list = this.tasks();
    const active = list.filter((t) => t.status !== 'Cancelled');
    return {
      done: active.filter((t) => t.status === 'Done').length,
      total: active.length,
      cancelled: list.length - active.length,
    };
  });

  constructor() {
    effect(() => {
      const p = this.project();
      if (this.open() && p) untracked(() => this.load(p.id));
    });
  }

  canChangeStatus(t: Activity): boolean {
    return this.canManage() || (!!t.assignedToId && t.assignedToId === this.me()?.id);
  }

  private load(projectId: string): void {
    this.loading.set(true);
    this.error.set(null);
    this.editing.set(null);
    this.activities.byProject(projectId).subscribe({
      next: (list) => {
        this.tasks.set(list);
        this.loading.set(false);
      },
      error: (e) => {
        this.error.set(apiErrorMessage(e, 'No se pudieron cargar las tareas.'));
        this.loading.set(false);
      },
    });
    if (this.canManage()) {
      this.projects.getProjectMembers(projectId).subscribe({
        next: (m) => this.members.set(m),
        error: () => this.members.set([]),
      });
    }
  }

  // ===== Alta y edición =====
  startNew(): void {
    this.draft.set({ ...EMPTY_DRAFT });
    this.editing.set('new');
  }

  startEdit(t: Activity): void {
    this.draft.set({
      name: t.name,
      description: t.description ?? '',
      assignedToId: t.assignedToId ?? '',
      estimateHours: t.estimatedMinutes ? String(Math.round((t.estimatedMinutes / 60) * 100) / 100).replace('.', ',') : '',
    });
    this.editing.set(t.id);
  }

  setDraft<K extends keyof Draft>(key: K, value: Draft[K]): void {
    this.draft.update((d) => ({ ...d, [key]: value }));
  }

  /** Personas asignables: miembros del proyecto (y la asignada actual aunque ya no lo sea). */
  readonly assignees = computed(() => {
    const list = this.members().map((m) => ({ id: m.id, name: m.fullName }));
    const id = this.editing();
    const current = id && id !== 'new' ? this.tasks().find((t) => t.id === id) : null;
    if (current?.assignedToId && !list.some((m) => m.id === current.assignedToId))
      list.push({ id: current.assignedToId, name: current.assignedToName ?? 'Persona asignada' });
    return list.sort((a, b) => a.name.localeCompare(b.name, 'es'));
  });
  readonly assigneeOptions = computed<SelectOption[]>(() => [
    { value: '', label: 'Sin asignar' },
    ...this.assignees().map((m) => ({ value: m.id, label: m.name })),
  ]);

  /** «1,5» → 90 minutos; vacío → null; valor no válido → NaN. */
  private estimateMinutes(): number | null {
    const raw = this.draft().estimateHours.trim().replace(',', '.');
    if (!raw) return null;
    const hours = Number(raw);
    return Number.isFinite(hours) && hours > 0 ? Math.round(hours * 60) : NaN;
  }

  save(): void {
    const p = this.project();
    const d = this.draft();
    const editing = this.editing();
    if (!p || !editing) return;
    if (!d.name.trim()) {
      this.error.set('Pon un nombre a la tarea.');
      return;
    }
    const estimatedMinutes = this.estimateMinutes();
    if (Number.isNaN(estimatedMinutes)) {
      this.error.set('La estimación debe ser un número de horas mayor que cero (por ejemplo 1,5).');
      return;
    }
    const body: UpdateActivityRequest = {
      name: d.name.trim(),
      description: d.description.trim() || null,
      assignedToId: d.assignedToId || null,
      estimatedMinutes,
    };
    this.saving.set(true);
    this.error.set(null);
    const request =
      editing === 'new' ? this.activities.create({ ...body, projectId: p.id }) : this.activities.update(editing, body);
    request.subscribe({
      next: (saved) => {
        this.tasks.update((list) =>
          editing === 'new' ? [...list, saved] : list.map((t) => (t.id === saved.id ? saved : t)),
        );
        this.saving.set(false);
        this.editing.set(null);
        this.changed.emit();
      },
      error: (e) => {
        this.error.set(apiErrorMessage(e, 'No se pudo guardar la tarea.'));
        this.saving.set(false);
      },
    });
  }

  // ===== Estado =====
  setStatus(t: Activity, status: string): void {
    if (status === t.status) return;
    this.busyId.set(t.id);
    this.error.set(null);
    this.activities.setStatus(t.id, status as ActivityStatus).subscribe({
      next: (saved) => {
        this.tasks.update((list) => list.map((x) => (x.id === saved.id ? saved : x)));
        this.busyId.set(null);
        this.changed.emit();
      },
      error: (e) => {
        this.error.set(apiErrorMessage(e, 'No se pudo cambiar el estado.'));
        this.busyId.set(null);
        // Devuelve el select a su valor real.
        this.tasks.update((list) => [...list]);
      },
    });
  }

  // ===== Borrado =====
  confirmDelete(): void {
    const t = this.toDelete();
    if (!t) return;
    this.busyId.set(t.id);
    this.activities.remove(t.id).subscribe({
      next: () => {
        this.tasks.update((list) => list.filter((x) => x.id !== t.id));
        this.toDelete.set(null);
        this.busyId.set(null);
        this.changed.emit();
      },
      error: (e) => {
        this.toDelete.set(null);
        this.busyId.set(null);
        this.error.set(apiErrorMessage(e, 'No se pudo borrar la tarea.'));
      },
    });
  }

  label(status: string): string {
    return ACTIVITY_STATUS_LABELS[status as ActivityStatus] ?? status;
  }

  hm(minutes: number | null): string {
    const m = minutes ?? 0;
    return `${Math.floor(m / 60)}:${String(m % 60).padStart(2, '0')}`;
  }

  close(): void {
    this.editing.set(null);
    this.toDelete.set(null);
    this.closed.emit();
  }
}

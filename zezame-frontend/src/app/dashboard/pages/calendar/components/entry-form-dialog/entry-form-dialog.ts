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
import { DatePipe } from '@angular/common';
import { LucideAngularModule, X, Clock, Trash2, History } from 'lucide-angular';
import { TimeService } from '../../../../../core/services/time.service';
import { ProjectService } from 'services/project.service';
import { DayEntry, EntryAudit, Project, isPendingCorrection } from '../../../../../core/models';
import { CorrectionsService } from '../../../../../core/services/corrections.service';
import { AuthorizationService } from '../../../../../core/services/authorization.service';
import { apiErrorMessage } from '../../../../../core/api-error';
import { SelectField, DatePicker, TimeInput, type SelectOption } from '../../../../../shared/form-controls';

/** HH:mm local de una fecha ISO. */
function localTime(iso: string): string {
  const d = new Date(iso);
  return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
}

/** YYYY-MM-DD local de una fecha ISO. */
function localDate(iso: string): string {
  const d = new Date(iso);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/**
 * Alta manual de tiempo o, con `entry`, corrección y borrado de un registro cerrado.
 * Corregir o borrar exige un motivo, que queda en el historial del registro.
 * Si la hora de fin es anterior a la de inicio se entiende que termina al día siguiente.
 */
@Component({
  selector: 'app-entry-form-dialog',
  imports: [LucideAngularModule, DatePipe, SelectField, DatePicker, TimeInput],
  templateUrl: './entry-form-dialog.html',
  styleUrl: './entry-form-dialog.scss',
})
export class EntryFormDialog implements OnChanges {
  private time = inject(TimeService);
  private projectService = inject(ProjectService);
  private corrections = inject(CorrectionsService);
  private authorization = inject(AuthorizationService);

  @Input() open = false;
  @Input() date = ''; // YYYY-MM-DD
  /** Registro a corregir; null para crear uno nuevo. */
  @Input() entry: DayEntry | null = null;

  @Output() openChange = new EventEmitter<boolean>();
  @Output() created = new EventEmitter<void>();

  readonly icons = { X, Clock, Trash2, History };

  dateStr = signal('');
  start = signal('09:00');
  end = signal('10:00');
  description = signal('');
  projectId = signal('');
  reason = signal('');
  projects = signal<Project[]>([]);
  readonly projectOptions = computed<SelectOption[]>(() => [
    { value: '', label: 'Sin proyecto' },
    ...this.projects().map((p) => ({ value: p.id, label: p.name })),
  ]);
  saving = signal(false);
  error = signal('');
  confirmDelete = signal(false);
  history = signal<EntryAudit[] | null>(null);
  /** BL-30: la organización revisa las correcciones de esta persona antes de aplicarlas. */
  readonly needsApproval = signal(false);
  /** Mensaje tras enviar una corrección que queda pendiente de aprobar. */
  readonly sent = signal<string | null>(null);

  readonly editing = signal(false);
  readonly isBreak = signal(false);
  readonly endsNextDay = computed(() => this.end() <= this.start());

  readonly actionLabels: Partial<Record<string, string>> = {
    created_manual: 'Creado a mano',
    updated: 'Corregido',
    deleted: 'Borrado',
  };

  ngOnChanges(changes: SimpleChanges): void {
    if (changes['open'] && this.open) {
      const e = this.entry;
      this.editing.set(!!e);
      this.isBreak.set(e?.type === 'Break');
      this.error.set('');
      this.reason.set('');
      this.confirmDelete.set(false);
      this.history.set(null);
      this.sent.set(null);
      this.loadApprovalSetting();
      if (e) {
        this.dateStr.set(localDate(e.startTime));
        this.start.set(localTime(e.startTime));
        this.end.set(e.endTime ? localTime(e.endTime) : this.start());
        this.description.set(e.description ?? '');
        this.projectId.set(e.projectId ?? '');
      } else {
        this.dateStr.set(this.date || new Date().toISOString().slice(0, 10));
        this.start.set('09:00');
        this.end.set('10:00');
        this.description.set('');
        this.projectId.set('');
      }
      if (this.projects().length === 0) {
        this.projectService.list().subscribe({
          next: (list) => this.projects.set(list),
          error: () => {},
        });
      }
    }
  }

  /** Owner y Admin aplican sus cambios al momento; el resto, según el ajuste de la organización. */
  private loadApprovalSetting(): void {
    if (this.authorization.canManageUsers()) {
      this.needsApproval.set(false);
      return;
    }
    this.corrections.settings().subscribe({
      next: (s) => this.needsApproval.set(s.requireApproval),
      error: () => this.needsApproval.set(false),
    });
  }

  private range(): { startIso: string; endIso: string } | null {
    const d = this.dateStr();
    if (!d) {
      this.error.set('Indica la fecha');
      return null;
    }
    const start = new Date(`${d}T${this.start()}:00`);
    const end = new Date(`${d}T${this.end()}:00`);
    if (end <= start) end.setDate(end.getDate() + 1); // termina al día siguiente
    return { startIso: start.toISOString(), endIso: end.toISOString() };
  }

  private validReason(): string | null {
    const r = this.reason().trim();
    if (r.length < 3) {
      this.error.set('Indica el motivo del cambio (mínimo 3 caracteres).');
      return null;
    }
    return r;
  }

  submit(): void {
    const range = this.range();
    if (!range) return;
    const e = this.entry;
    const projectId = this.isBreak() ? null : this.projectId() || null;
    const body = {
      startTime: range.startIso,
      endTime: range.endIso,
      description: this.description().trim() || null,
      projectId,
    };

    let request;
    if (e) {
      const reason = this.validReason();
      if (!reason) return;
      // La tarea solo se conserva si no cambia el proyecto (el diálogo no permite elegirla).
      const activityId = projectId && projectId === (e.projectId ?? null) ? (e.activityId ?? null) : null;
      request = this.time.update(e.id, { ...body, activityId, reason });
    } else {
      request = this.time.createManual({ ...body, reason: this.reason().trim() || null });
    }

    this.saving.set(true);
    this.error.set('');
    request.subscribe({
      next: (res) => this.done(res),
      error: (err) => this.fail(err, e ? 'No se pudo guardar la corrección' : 'No se pudo crear la entrada'),
    });
  }

  remove(): void {
    const e = this.entry;
    if (!e) return;
    if (!this.confirmDelete()) {
      this.confirmDelete.set(true);
      return;
    }
    const reason = this.validReason();
    if (!reason) return;
    this.saving.set(true);
    this.error.set('');
    this.time.remove(e.id, reason).subscribe({
      next: (res) => this.done(res),
      error: (err) => this.fail(err, 'No se pudo borrar el registro'),
    });
  }

  toggleHistory(): void {
    const e = this.entry;
    if (!e) return;
    if (this.history()) {
      this.history.set(null);
      return;
    }
    this.time.history(e.id).subscribe({
      next: (h) => this.history.set(h),
      error: (err) => this.error.set(apiErrorMessage(err, 'No se pudo cargar el historial')),
    });
  }

  private done(res?: unknown): void {
    this.saving.set(false);
    this.created.emit();
    if (isPendingCorrection(res)) {
      // BL-30: no cambia nada hasta que se apruebe; se queda abierto con el aviso.
      this.sent.set(
        'Corrección enviada para aprobación. Tus horas no cambian hasta que un responsable la apruebe; te avisaremos con una notificación.',
      );
      return;
    }
    this.close();
  }

  private fail(err: unknown, fallback: string): void {
    this.saving.set(false);
    this.error.set(apiErrorMessage(err, fallback));
  }

  close(): void {
    this.openChange.emit(false);
  }
}

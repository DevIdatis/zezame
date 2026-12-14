import { Component, OnInit, computed, inject, output, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { LucideAngularModule, Check, X, ArrowRight } from 'lucide-angular';
import { CorrectionsService } from '../../../../../core/services/corrections.service';
import { ProjectService } from 'services/project.service';
import { CorrectionRequest, Project } from '../../../../../core/models';
import { apiErrorMessage } from '../../../../../core/api-error';

/** Lo que muestra cada lado (antes / después) de una corrección. */
export interface CorrectionSide {
  date: string;
  range: string;
  minutes: number;
  project: string;
  description: string;
}

interface Snapshot {
  start: string;
  end: string | null;
  projectId: string | null;
  description: string | null;
}

const two = (n: number) => String(n).padStart(2, '0');
const dmy = (d: Date) => `${two(d.getDate())}/${two(d.getMonth() + 1)}/${d.getFullYear()}`;
const hm = (d: Date) => `${two(d.getHours())}:${two(d.getMinutes())}`;

export function formatMinutes(min: number): string {
  return `${Math.floor(min / 60)} h ${two(min % 60)} min`;
}

/**
 * Pantalla de un lado de la corrección, en la hora local de quien revisa.
 * Devuelve null si no hay datos (p. ej. el «antes» de una entrada nueva).
 */
export function describeSide(
  start: string | null,
  end: string | null,
  projectId: string | null,
  description: string | null,
  projectName: (id: string | null) => string,
): CorrectionSide | null {
  if (!start || !end) return null;
  const s = new Date(start);
  const e = new Date(end);
  return {
    date: dmy(s),
    range: `${hm(s)}–${hm(e)}`,
    minutes: Math.max(0, Math.round((e.getTime() - s.getTime()) / 60000)),
    project: projectName(projectId),
    description: description?.trim() || 'Sin descripción',
  };
}

export const KIND_LABELS: Record<CorrectionRequest['kind'], string> = {
  create: 'Añadir entrada manual',
  update: 'Corregir registro',
  delete: 'Borrar registro',
};

/**
 * BL-30: bandeja de correcciones pendientes para Owner, Admin y Manager (de las personas que
 * comparten proyecto con él). La API nunca devuelve las propias, y es quien decide.
 */
@Component({
  selector: 'app-team-corrections',
  host: { class: 'block' },
  imports: [LucideAngularModule, DatePipe],
  templateUrl: './team-corrections.html',
})
export class TeamCorrections implements OnInit {
  private corrections = inject(CorrectionsService);
  private projectService = inject(ProjectService);

  readonly countChange = output<number>();
  readonly icons = { Check, X, ArrowRight };
  readonly kindLabels = KIND_LABELS;
  readonly formatMinutes = formatMinutes;

  readonly items = signal<CorrectionRequest[]>([]);
  readonly loading = signal(true);
  readonly error = signal('');
  private readonly projects = signal<Project[]>([]);
  /** Solicitud en la que se está escribiendo el motivo del rechazo. */
  readonly rejecting = signal<string | null>(null);
  readonly rejectComment = signal('');
  readonly busy = signal<string | null>(null);
  readonly rowError = signal<{ id: string; message: string } | null>(null);

  private readonly projectNames = computed(() => new Map(this.projects().map((p) => [p.id, p.name])));

  ngOnInit(): void {
    this.projectService.list().subscribe({ next: (list) => this.projects.set(list), error: () => {} });
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.corrections.pending().subscribe({
      next: (list) => {
        this.items.set(list);
        this.loading.set(false);
        this.error.set('');
        this.countChange.emit(list.length);
      },
      error: (err) => {
        this.loading.set(false);
        this.error.set(apiErrorMessage(err, 'No se pudieron cargar las correcciones'));
      },
    });
  }

  private projectName = (id: string | null): string =>
    id ? (this.projectNames().get(id) ?? 'Otro proyecto') : 'Sin proyecto';

  before(c: CorrectionRequest): CorrectionSide | null {
    if (!c.before) return null;
    try {
      const s = JSON.parse(c.before) as Snapshot;
      return describeSide(s.start, s.end, s.projectId, s.description, this.projectName);
    } catch {
      return null;
    }
  }

  after(c: CorrectionRequest): CorrectionSide | null {
    if (c.kind === 'delete') return null;
    return describeSide(c.startTime, c.endTime, c.projectId, c.description, this.projectName);
  }

  approve(c: CorrectionRequest): void {
    this.decide(c, this.corrections.approve(c.id));
  }

  startReject(c: CorrectionRequest): void {
    this.rejecting.set(c.id);
    this.rejectComment.set('');
    this.rowError.set(null);
  }

  confirmReject(c: CorrectionRequest): void {
    const comment = this.rejectComment().trim();
    if (comment.length < 3) {
      this.rowError.set({ id: c.id, message: 'Indica el motivo del rechazo (mínimo 3 caracteres).' });
      return;
    }
    this.decide(c, this.corrections.reject(c.id, comment));
  }

  private decide(c: CorrectionRequest, request: ReturnType<CorrectionsService['approve']>): void {
    this.busy.set(c.id);
    this.rowError.set(null);
    request.subscribe({
      next: () => {
        this.busy.set(null);
        this.rejecting.set(null);
        this.load();
      },
      error: (err) => {
        this.busy.set(null);
        this.rowError.set({ id: c.id, message: apiErrorMessage(err, 'No se pudo guardar la decisión') });
      },
    });
  }
}

import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe, registerLocaleData } from '@angular/common';
import localeEs from '@angular/common/locales/es';

registerLocaleData(localeEs);
import { RouterLink } from '@angular/router';
import {
  LucideAngularModule,
  ArrowLeft,
  Calendar,
  Clock,
  Coffee,
  Download,
  FileSpreadsheet,
  FileText,
  BarChart3,
  User,
} from 'lucide-angular';
import { ReportService } from '../../../core/services/report.service';
import { RangeReport, ReportPerson } from '../../../core/models';
import { formatMinutesHm } from '../../../core/time-format';
import { apiErrorMessage } from '../../../core/api-error';
import { SelectField, DatePicker, type SelectOption } from '../../../shared/form-controls';

type PeriodId = 'today' | 'thisWeek' | 'lastWeek' | 'thisMonth' | 'lastMonth' | 'thisQuarter' | 'thisYear' | 'custom';

/** Fecha local en formato YYYY-MM-DD (sin pasar por UTC). */
export function isoDate(d: Date): string {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

/** Rango [desde, hasta] (incluidos) de cada periodo rápido. Las semanas van de lunes a domingo. */
export function periodRange(id: Exclude<PeriodId, 'custom'>, today = new Date()): [string, string] {
  const d = new Date(today.getFullYear(), today.getMonth(), today.getDate());
  const monday = new Date(d);
  monday.setDate(d.getDate() - ((d.getDay() + 6) % 7));
  const add = (base: Date, days: number) => {
    const r = new Date(base);
    r.setDate(r.getDate() + days);
    return r;
  };
  switch (id) {
    case 'today':
      return [isoDate(d), isoDate(d)];
    case 'thisWeek':
      return [isoDate(monday), isoDate(add(monday, 6))];
    case 'lastWeek':
      return [isoDate(add(monday, -7)), isoDate(add(monday, -1))];
    case 'thisMonth':
      return [isoDate(new Date(d.getFullYear(), d.getMonth(), 1)), isoDate(new Date(d.getFullYear(), d.getMonth() + 1, 0))];
    case 'lastMonth':
      return [isoDate(new Date(d.getFullYear(), d.getMonth() - 1, 1)), isoDate(new Date(d.getFullYear(), d.getMonth(), 0))];
    case 'thisQuarter': {
      const q = Math.floor(d.getMonth() / 3) * 3;
      return [isoDate(new Date(d.getFullYear(), q, 1)), isoDate(new Date(d.getFullYear(), q + 3, 0))];
    }
    case 'thisYear':
      return [isoDate(new Date(d.getFullYear(), 0, 1)), isoDate(new Date(d.getFullYear(), 11, 31))];
  }
}

/**
 * Informe de horas por persona y rango de fechas: resumen, detalle diario (entrada,
 * salida, trabajo y pausas), reparto por proyecto, registros y exportación CSV.
 * Cada rol ve lo que la API le permite: su propio tiempo, su equipo o toda la organización.
 */
@Component({
  selector: 'app-time-report',
  imports: [LucideAngularModule, RouterLink, DatePipe, SelectField, DatePicker],
  templateUrl: './time-report.html',
})
export class TimeReport implements OnInit {
  private readonly reports = inject(ReportService);

  readonly icons = { ArrowLeft, Calendar, Clock, Coffee, Download, FileText, FileSpreadsheet, BarChart3, User };
  readonly periods: { id: PeriodId; label: string }[] = [
    { id: 'today', label: 'Hoy' },
    { id: 'thisWeek', label: 'Esta semana' },
    { id: 'lastWeek', label: 'Semana pasada' },
    { id: 'thisMonth', label: 'Este mes' },
    { id: 'lastMonth', label: 'Mes pasado' },
    { id: 'thisQuarter', label: 'Este trimestre' },
    { id: 'thisYear', label: 'Este año' },
    { id: 'custom', label: 'Personalizado' },
  ];

  readonly people = signal<ReportPerson[]>([]);
  readonly userId = signal<string | null>(null);
  readonly period = signal<PeriodId>('thisMonth');
  readonly from = signal(periodRange('thisMonth')[0]);
  readonly to = signal(periodRange('thisMonth')[1]);

  readonly report = signal<RangeReport | null>(null);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly showEntries = signal(false);
  /** Formato que se está generando ahora mismo (uno a la vez). */
  readonly exporting = signal<'xlsx' | 'pdf' | null>(null);

  readonly canChoosePerson = computed(() => this.people().length > 1);
  readonly personOptions = computed<SelectOption[]>(() => [
    { value: '', label: 'Yo' },
    ...this.people().map((p) => ({
      value: p.id,
      label: p.fullName + (p.isActive || p.removed ? '' : ' (desactivado)'),
    })),
  ]);

  readonly cards = computed(() => {
    const r = this.report();
    return [
      { label: 'Horas trabajadas', value: this.hm(r?.workMinutes), icon: Clock, color: 'coral' },
      { label: 'Media por día trabajado', value: this.hm(r?.avgDailyMinutes), icon: BarChart3, color: 'cyan' },
      { label: 'Días trabajados', value: `${r?.daysWorked ?? 0}`, icon: Calendar, color: 'yellow' },
      { label: 'Pausas (no cuentan)', value: this.hm(r?.breakMinutes), icon: Coffee, color: 'lime' },
    ];
  });

  /** Objetivo según la jornada y diferencia (horas extra / déficit). */
  readonly target = computed(() => {
    const r = this.report();
    if (!r) return null;
    const until = r.targetUntil;
    const label =
      until === null
        ? 'Objetivo (el periodo aún no ha empezado)'
        : until < r.to
          ? `Objetivo hasta el ${until.slice(8, 10)}/${until.slice(5, 7)}`
          : 'Objetivo según jornada';
    const b = r.balanceMinutes;
    return {
      label,
      value: this.hm(r.targetMinutes),
      balance: b > 0 ? `+${this.hm(b)}` : b < 0 ? `-${this.hm(-b)}` : this.hm(0),
      balanceWord: b > 0 ? 'horas extra' : b < 0 ? 'déficit' : 'en objetivo',
      tone: b > 0 ? 'positive' : b < 0 ? 'negative' : 'neutral',
      weekly: this.hm(r.weeklyTargetMinutes),
    };
  });

  ngOnInit(): void {
    this.reports.getPeople().subscribe({
      next: (list) => this.people.set(list),
      error: () => this.people.set([]),
    });
    this.load();
  }

  hm(minutes: number | null | undefined): string {
    return formatMinutesHm(minutes);
  }

  selectPeriod(id: PeriodId): void {
    this.period.set(id);
    if (id === 'custom') return;
    const [f, t] = periodRange(id);
    this.from.set(f);
    this.to.set(t);
    this.load();
  }

  setCustom(which: 'from' | 'to', value: string): void {
    if (!value) return;
    this.period.set('custom');
    (which === 'from' ? this.from : this.to).set(value);
    if (this.from() <= this.to()) this.load();
    else this.error.set('La fecha final debe ser igual o posterior a la inicial.');
  }

  selectPerson(id: string): void {
    this.userId.set(id || null);
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set('');
    this.reports.getRange(this.from(), this.to(), this.userId()).subscribe({
      next: (r) => {
        this.report.set(r);
        this.loading.set(false);
      },
      error: (e) => {
        this.report.set(null);
        this.error.set(apiErrorMessage(e, 'No se pudo cargar el informe.'));
        this.loading.set(false);
      },
    });
  }

  /**
   * Descarga generada por la API: Excel (duraciones [h]:mm sumables, fechas y horas reales)
   * o PDF (registro de jornada con detalle diario, totales y espacio de firma).
   */
  exportFile(format: 'xlsx' | 'pdf'): void {
    const r = this.report();
    if (!r || this.exporting()) return;
    this.exporting.set(format);
    this.reports.exportRange(format, this.from(), this.to(), this.userId()).subscribe({
      next: (blob) => {
        this.download(blob, `${this.fileBase(r)}.${format}`);
        this.exporting.set(null);
      },
      error: (e) => {
        this.error.set(apiErrorMessage(e, format === 'pdf' ? 'No se pudo generar el PDF.' : 'No se pudo generar el Excel.'));
        this.exporting.set(null);
      },
    });
  }

  private fileBase(r: RangeReport): string {
    const name = r.fullName
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '') // quita tildes
      .replace(/[^A-Za-z0-9]+/g, '-')
      .replace(/^-|-$/g, '')
      .toLowerCase();
    return `zezame-horas-${name || 'informe'}-${r.from}_${r.to}`;
  }

  private download(blob: Blob, fileName: string): void {
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = fileName;
    a.click();
    URL.revokeObjectURL(url);
  }

  /** CSV con «;» y duraciones H:MM, que Excel en español abre en columnas. */
  exportCsv(): void {
    const r = this.report();
    if (!r) return;
    const cell = (v: string | null | undefined) =>
      `"${(v ?? '').replace(/"/g, '""').replace(/^([=+\-@])/, "'$1")}"`;
    const time = (iso: string | null) =>
      iso ? new Date(iso).toLocaleTimeString('es-ES', { hour: '2-digit', minute: '2-digit' }) : '';

    const rows = [
      `Informe de horas;${cell(r.fullName)}`,
      `Periodo;${r.from};${r.to}`,
      `Zona horaria;${cell(r.timeZone)}`,
      '',
      `Horas trabajadas;${this.hm(r.workMinutes)}`,
      `Pausas;${this.hm(r.breakMinutes)}`,
      `Días trabajados;${r.daysWorked}`,
      `Media por día trabajado;${this.hm(r.avgDailyMinutes)}`,
      `${this.target()?.label};${this.hm(r.targetMinutes)}`,
      `Diferencia con el objetivo;${this.target()?.balance};${this.target()?.balanceWord}`,
      '',
      'Fecha;Entrada;Salida;Trabajo;Pausas;Objetivo',
      ...r.days.map(
        (d) =>
          `${d.date};${time(d.firstStart)};${time(d.lastEnd)};${this.hm(d.workMinutes)};${this.hm(d.breakMinutes)};${this.hm(d.targetMinutes)}`,
      ),
      '',
      'Proyecto;Horas;Porcentaje',
      ...r.projects.map((p) => `${cell(p.name)};${this.hm(p.minutes)};${p.percentage}%`),
      '',
      'Fecha;Inicio;Fin;Duración;Tipo;Proyecto;Tarea;Descripción',
      ...r.entries.map(
        (e) =>
          `${e.date};${time(e.startTime)};${time(e.endTime)};${this.hm(e.minutes)};${e.type === 'Work' ? 'Trabajo' : 'Pausa'};${cell(e.projectName)};${cell(e.activityName)};${cell(e.description)}`,
      ),
    ];
    const blob = new Blob(['\uFEFF' + rows.join('\r\n')], { type: 'text/csv;charset=utf-8;' });
    this.download(blob, `${this.fileBase(r)}.csv`);
  }
}

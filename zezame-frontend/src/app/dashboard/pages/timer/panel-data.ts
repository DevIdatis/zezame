import { RangeReport } from '../../../core/models';
import { addDays, weekdayMon0 } from '../../../shared/form-controls/date-utils';

/** Fecha local 'AAAA-MM-DD' de `now` en la zona IANA indicada (o la del navegador). */
export function localToday(timeZone: string | null, now = new Date()): string {
  try {
    return new Intl.DateTimeFormat('en-CA', {
      timeZone: timeZone || undefined,
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
    }).format(now);
  } catch {
    return new Intl.DateTimeFormat('en-CA', { year: 'numeric', month: '2-digit', day: '2-digit' }).format(now);
  }
}

/** Ventana que necesita el panel: semana (lunes), mes natural y los últimos 7 días. */
export function panelWindow(today: string) {
  const weekStart = addDays(today, -weekdayMon0(today));
  const monthStart = today.slice(0, 8) + '01';
  const recentStart = addDays(today, -6);
  const from = [weekStart, monthStart, recentStart].sort()[0];
  return { from, to: today, weekStart, monthStart };
}

export interface RecentItem {
  id: string;
  projectId: string | null;
  projectName: string;
  activityId: string | null;
  /** Lo que se muestra: la tarea o, si no hay, la descripción. */
  task: string;
  /** Texto con el que se arranca de nuevo («continuar»). */
  startDescription: string | null;
  minutes: number;
  when: string;
}

/**
 * Totales del panel a partir del informe por rango (BL-28). Mismas cuentas que Reportes:
 * días locales de la zona del perfil, entradas que cruzan medianoche repartidas. La
 * sesión en curso se descuenta porque el panel la suma aparte, segundo a segundo.
 */
export function panelData(report: RangeReport, today: string) {
  const w = panelWindow(today);
  const sumDays = (from: string) =>
    report.days.filter((d) => d.date >= from && d.date <= today).reduce((s, d) => s + d.workMinutes, 0);
  const open = report.entries.filter((e) => e.type === 'Work' && !e.endTime);
  const openIn = (from: string) => open.filter((e) => e.date >= from).reduce((s, e) => s + e.minutes, 0);

  const weekSeconds = Math.max(0, sumDays(w.weekStart) - openIn(w.weekStart)) * 60;
  const monthSeconds = Math.max(0, sumDays(w.monthStart) - openIn(w.monthStart)) * 60;

  const recentStart = addDays(today, -6);
  const yesterday = addDays(today, -1);
  const tz = report.timeZone || undefined;
  const time = (iso: string) =>
    new Date(iso).toLocaleTimeString('es-ES', { hour: '2-digit', minute: '2-digit', timeZone: tz });
  const dayLabel = (date: string, iso: string) =>
    date === today
      ? 'Hoy'
      : date === yesterday
        ? 'Ayer'
        : new Date(iso).toLocaleDateString('es-ES', { weekday: 'short', day: 'numeric', timeZone: tz });

  const recent: RecentItem[] = report.entries
    .filter((e) => e.type === 'Work' && e.endTime && e.date >= recentStart)
    .sort((a, b) => b.startTime.localeCompare(a.startTime))
    .slice(0, 5)
    .map((e) => ({
      id: e.id,
      projectId: e.projectId,
      projectName: e.projectName ?? 'Sin proyecto',
      activityId: e.activityId,
      task: e.activityName || e.description || 'Sin descripción',
      startDescription: e.activityName || e.description || null,
      minutes: e.minutes,
      when: `${dayLabel(e.date, e.startTime)}, ${time(e.startTime)}`,
    }));
  return { weekSeconds, monthSeconds, recent };
}

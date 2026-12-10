/** Fechas como texto 'AAAA-MM-DD' (lo que usan los formularios y la API), sin zonas horarias. */
export const pad = (n: number) => String(n).padStart(2, '0');

export function toIso(y: number, m: number, d: number): string {
  return `${y}-${pad(m)}-${pad(d)}`;
}

export function isoParts(iso: string): [number, number, number] | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso ?? '');
  if (!m) return null;
  const [y, mo, d] = [+m[1], +m[2], +m[3]];
  return isValidDate(y, mo, d) ? [y, mo, d] : null;
}

export function isValidDate(y: number, m: number, d: number): boolean {
  if (m < 1 || m > 12 || d < 1 || y < 1000 || y > 9999) return false;
  return d <= daysInMonth(y, m);
}

export function daysInMonth(y: number, m: number): number {
  return new Date(Date.UTC(y, m, 0)).getUTCDate();
}

/** Suma días a una fecha ISO (en UTC, sin saltos por cambio de hora). */
export function addDays(iso: string, days: number): string {
  const [y, m, d] = isoParts(iso)!;
  const t = new Date(Date.UTC(y, m - 1, d + days));
  return toIso(t.getUTCFullYear(), t.getUTCMonth() + 1, t.getUTCDate());
}

/** Suma meses manteniendo el día si existe (31 ene + 1 mes = 28/29 feb). */
export function addMonths(iso: string, months: number): string {
  const [y, m, d] = isoParts(iso)!;
  const idx = y * 12 + (m - 1) + months;
  const ny = Math.floor(idx / 12);
  const nm = (idx % 12) + 1;
  return toIso(ny, nm, Math.min(d, daysInMonth(ny, nm)));
}

/** Día de la semana con el lunes como 0. */
export function weekdayMon0(iso: string): number {
  const [y, m, d] = isoParts(iso)!;
  return (new Date(Date.UTC(y, m - 1, d)).getUTCDay() + 6) % 7;
}

export function todayIso(): string {
  const n = new Date();
  return toIso(n.getFullYear(), n.getMonth() + 1, n.getDate());
}

export function formatDmy(iso: string): string {
  const p = isoParts(iso);
  return p ? `${pad(p[2])}/${pad(p[1])}/${p[0]}` : '';
}

/**
 * Lee lo que escribe la persona: 'd/m/aaaa', 'd-m-aaaa', 'd.m.aaaa', 'd/m/aa' (20aa)
 * o 'aaaa-mm-dd'. Devuelve la fecha ISO o null si no es una fecha válida.
 */
export function parseDate(text: string): string | null {
  const t = (text ?? '').trim();
  let m = /^(\d{4})-(\d{1,2})-(\d{1,2})$/.exec(t);
  if (m) return isValidDate(+m[1], +m[2], +m[3]) ? toIso(+m[1], +m[2], +m[3]) : null;
  m = /^(\d{1,2})[/.-](\d{1,2})[/.-](\d{2}|\d{4})$/.exec(t);
  if (!m) return null;
  const y = m[3].length === 2 ? 2000 + +m[3] : +m[3];
  return isValidDate(y, +m[2], +m[1]) ? toIso(y, +m[2], +m[1]) : null;
}

const MONTHS = [
  'enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio',
  'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre',
];
export const WEEKDAYS = [
  { short: 'L', long: 'lunes' },
  { short: 'M', long: 'martes' },
  { short: 'X', long: 'miércoles' },
  { short: 'J', long: 'jueves' },
  { short: 'V', long: 'viernes' },
  { short: 'S', long: 'sábado' },
  { short: 'D', long: 'domingo' },
];

export function monthTitle(iso: string): string {
  const [y, m] = isoParts(iso)!;
  return `${MONTHS[m - 1]} de ${y}`;
}

export function longDate(iso: string): string {
  const [y, m, d] = isoParts(iso)!;
  return `${WEEKDAYS[weekdayMon0(iso)].long}, ${d} de ${MONTHS[m - 1]} de ${y}`;
}

/** 'hh:mm' válido o null. Acepta '9', '930', '0930', '9:30', '09.30'. */
export function parseTime(text: string): string | null {
  const t = (text ?? '').trim().replace('.', ':');
  let m = /^(\d{1,2}):(\d{1,2})$/.exec(t);
  if (!m) {
    const digits = /^\d{1,4}$/.test(t) ? t : '';
    if (!digits) return null;
    m = digits.length <= 2 ? ['', digits, '0'] as unknown as RegExpExecArray
      : ['', digits.slice(0, digits.length - 2), digits.slice(-2)] as unknown as RegExpExecArray;
  }
  const h = +m[1];
  const min = +m[2];
  if (h > 23 || min > 59) return null;
  if (t.includes(':') && m[2].length !== 2) return null;
  return `${pad(h)}:${pad(min)}`;
}

export const toMinutes = (hhmm: string) => +hhmm.slice(0, 2) * 60 + +hhmm.slice(3, 5);
export const fromMinutes = (min: number) => {
  const v = ((min % 1440) + 1440) % 1440;
  return `${pad(Math.floor(v / 60))}:${pad(v % 60)}`;
};

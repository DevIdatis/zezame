/**
 * Formato de duraciones como horas y minutos («11:15»), que es como se lee una jornada.
 * Las horas decimales (11,25) confundían y el CSV/Excel no las sumaba como tiempo.
 */
export function formatHoursHm(hours: number | null | undefined): string {
  const totalMinutes = Math.round((hours ?? 0) * 60);
  return formatMinutesHm(totalMinutes);
}

export function formatMinutesHm(minutes: number | null | undefined): string {
  const total = Math.max(0, Math.round(minutes ?? 0));
  const h = Math.floor(total / 60);
  const m = total % 60;
  return `${h}:${m.toString().padStart(2, '0')}`;
}

export function formatSecondsHm(seconds: number): string {
  return formatMinutesHm(Math.floor(seconds / 60));
}

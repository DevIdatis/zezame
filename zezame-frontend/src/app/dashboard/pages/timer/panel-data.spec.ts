import { RangeEntry, RangeReport } from '../../../core/models';
import { localToday, panelData, panelWindow } from './panel-data';

function entry(over: Partial<RangeEntry>): RangeEntry {
  return {
    id: 'e',
    date: '2026-12-09',
    startTime: '2026-12-09T08:00:00Z',
    endTime: '2026-12-09T09:00:00Z',
    minutes: 60,
    type: 'Work',
    projectId: null,
    projectName: null,
    activityId: null,
    activityName: null,
    description: null,
    ...over,
  };
}

function report(days: [string, number][], entries: RangeEntry[], timeZone = 'Europe/Madrid'): RangeReport {
  return {
    userId: 'u',
    fullName: 'Lucía',
    from: '2026-11-30',
    to: '2026-12-10',
    timeZone,
    workMinutes: 0,
    breakMinutes: 0,
    daysWorked: 0,
    avgDailyMinutes: 0,
    days: days.map(([date, workMinutes]) => ({ date, workMinutes, breakMinutes: 0, firstStart: null, lastEnd: null, targetMinutes: 0 })),
    projects: [],
    entries,
    targetMinutes: 0,
    balanceMinutes: 0,
    targetUntil: null,
    weeklyTargetMinutes: 0,
  } as RangeReport;
}

describe('Datos del panel (BL-28)', () => {
  it('la fecha de hoy depende de la zona del perfil', () => {
    const now = new Date('2026-12-09T23:30:00Z');
    expect(localToday('Europe/Madrid', now)).toBe('2026-12-10');
    expect(localToday('America/New_York', now)).toBe('2026-12-09');
  });

  it('pide desde el lunes aunque sea del mes anterior', () => {
    // Martes 1 de diciembre: la semana empieza el lunes 30 de noviembre.
    expect(panelWindow('2026-12-01')).toEqual({ from: '2026-11-25', to: '2026-12-01', weekStart: '2026-11-30', monthStart: '2026-12-01' });
    expect(panelWindow('2026-12-20').from).toBe('2026-12-01');
  });

  it('semana y mes con las cuentas de Reportes y sin contar dos veces la sesión en curso', () => {
    // Hoy jueves 10/12. Semana: lunes 7. Mes: desde el 1.
    const r = report(
      [
        ['2026-11-30', 600], // semana anterior, fuera del mes
        ['2026-12-02', 120], // mes, no semana
        ['2026-12-07', 90],
        ['2026-12-10', 75], // 45 cerrados + 30 de la sesión abierta
      ],
      [entry({ id: 'abierta', date: '2026-12-10', endTime: null, minutes: 30 })],
    );
    const d = panelData(r, '2026-12-10');
    expect(d.weekSeconds).toBe((90 + 45) * 60);
    expect(d.monthSeconds).toBe((120 + 90 + 45) * 60);
    expect(d.recent.map((x) => x.id)).not.toContain('abierta');
  });

  it('actividad reciente: últimas 5 de trabajo de 7 días, con tarea y proyecto de la API', () => {
    const entries = [
      entry({ id: 'vieja', date: '2026-12-02', startTime: '2026-12-02T08:00:00Z' }),
      entry({ id: 'pausa', type: 'Break', startTime: '2026-12-10T10:00:00Z', date: '2026-12-10' }),
      entry({
        id: 'tarea',
        date: '2026-12-10',
        startTime: '2026-12-10T08:30:00Z',
        endTime: '2026-12-10T09:15:00Z',
        minutes: 45,
        projectId: 'p1',
        projectName: 'Campaña Ñandú',
        activityId: 'a1',
        activityName: 'Diseño',
        description: 'Diseño',
      }),
      entry({ id: 'libre', date: '2026-12-09', startTime: '2026-12-09T15:00:00Z', description: 'Llamadas' }),
      ...['04', '05', '06', '07'].map((d) => entry({ id: 'd' + d, date: `2026-12-${d}`, startTime: `2026-12-${d}T08:00:00Z` })),
    ];
    const recent = panelData(report([], entries), '2026-12-10').recent;
    expect(recent.map((r) => r.id)).toEqual(['tarea', 'libre', 'd07', 'd06', 'd05']);
    expect(recent[0]).toEqual(
      jasmine.objectContaining({ task: 'Diseño', projectName: 'Campaña Ñandú', projectId: 'p1', activityId: 'a1', when: 'Hoy, 09:30' }),
    );
    expect(recent[1]).toEqual(jasmine.objectContaining({ task: 'Llamadas', projectName: 'Sin proyecto', when: 'Ayer, 16:00' }));
  });
});

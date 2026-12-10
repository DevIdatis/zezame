import { periodRange } from './time-report';

describe('periodRange', () => {
  // Miércoles 9 de diciembre de 2026
  const today = new Date(2026, 11, 9);

  it('calcula semanas de lunes a domingo', () => {
    expect(periodRange('thisWeek', today)).toEqual(['2026-12-07', '2026-12-13']);
    expect(periodRange('lastWeek', today)).toEqual(['2026-11-30', '2026-12-06']);
  });

  it('calcula meses, trimestre y año completos', () => {
    expect(periodRange('thisMonth', today)).toEqual(['2026-12-01', '2026-12-31']);
    expect(periodRange('lastMonth', today)).toEqual(['2026-11-01', '2026-11-30']);
    expect(periodRange('thisQuarter', today)).toEqual(['2026-10-01', '2026-12-31']);
    expect(periodRange('thisYear', today)).toEqual(['2026-01-01', '2026-12-31']);
    expect(periodRange('today', today)).toEqual(['2026-12-09', '2026-12-09']);
  });

  it('el domingo pertenece a la semana que empezó el lunes anterior', () => {
    expect(periodRange('thisWeek', new Date(2026, 11, 13))).toEqual(['2026-12-07', '2026-12-13']);
  });
});

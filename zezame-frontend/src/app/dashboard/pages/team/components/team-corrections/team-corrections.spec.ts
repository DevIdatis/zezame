import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { testProviders } from '../../../../../../testing/test-providers';
import { TeamCorrections } from './team-corrections';
import { CorrectionRequest } from '../../../../../core/models';

describe('Correcciones pendientes (BL-30)', () => {
  let http: HttpTestingController;

  const local = (h: number, m = 0) => new Date(2026, 11, 3, h, m).toISOString();
  const request = (over: Partial<CorrectionRequest>): CorrectionRequest => ({
    id: 'r1',
    userId: 'u1',
    userName: 'Lucía Peñalver',
    kind: 'update',
    timeEntryId: 'e1',
    startTime: local(9),
    endTime: local(12),
    description: 'Atención al público',
    projectId: 'p1',
    activityId: null,
    before: JSON.stringify({ start: local(9), end: local(10), projectId: 'p1', description: 'Atención al público' }),
    reason: 'Olvidé parar a tiempo',
    status: 'pending',
    createdAt: local(18),
    reviewedByName: null,
    reviewedAt: null,
    reviewComment: null,
    ...over,
  });

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [...testProviders] });
    http = TestBed.inject(HttpTestingController);
  });

  function render(list: CorrectionRequest[]) {
    const fixture = TestBed.createComponent(TeamCorrections);
    const counts: number[] = [];
    fixture.componentInstance.countChange.subscribe((n) => counts.push(n));
    fixture.detectChanges();
    http.expectOne((r) => r.url.endsWith('/projects')).flush([{ id: 'p1', name: 'Campaña de Navidad — Ñandú' }]);
    http.expectOne((r) => r.url.endsWith('/corrections/pending')).flush(list);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement, counts };
  }

  it('muestra antes y después, el motivo y quién lo pide', () => {
    const { el, counts } = render([request({}), request({ id: 'r2', kind: 'delete', startTime: null, endTime: null })]);
    const [edit, del] = Array.from(el.querySelectorAll('li'));
    expect(edit.textContent).toContain('Lucía Peñalver');
    expect(edit.textContent).toContain('Corregir registro');
    expect(edit.querySelector('[data-side="before"]')!.textContent).toContain('03/12/2026 · 09:00–10:00 (1 h 00 min)');
    expect(edit.querySelector('[data-side="after"]')!.textContent).toContain('09:00–12:00 (3 h 00 min)');
    expect(edit.querySelector('[data-side="after"]')!.textContent).toContain('Campaña de Navidad — Ñandú');
    expect(edit.textContent).toContain('Olvidé parar a tiempo');
    expect(del.querySelector('[data-side="after"]')!.textContent).toContain('Se borra el registro');
    expect(counts).toEqual([2]);
  });

  it('aprueba y recarga la bandeja', () => {
    const { fixture, el, counts } = render([request({})]);
    const approve = Array.from(el.querySelectorAll('button')).find((b) => b.textContent!.includes('Aprobar'))!;
    approve.click();
    const req = http.expectOne((r) => r.url.endsWith('/corrections/r1/approve'));
    expect(req.request.method).toBe('POST');
    req.flush(request({ status: 'approved' }));
    http.expectOne((r) => r.url.endsWith('/corrections/pending')).flush([]);
    fixture.detectChanges();
    expect(el.textContent).toContain('No hay correcciones pendientes');
    expect(counts).toEqual([1, 0]);
  });

  it('rechazar exige un motivo y lo envía', () => {
    const { fixture, el } = render([request({})]);
    const button = (text: string) => Array.from(el.querySelectorAll('button')).find((b) => b.textContent!.includes(text))!;
    button('Rechazar').click();
    fixture.detectChanges();
    button('Confirmar rechazo').click();
    fixture.detectChanges();
    http.expectNone((r) => r.url.includes('/reject'));
    expect(el.querySelector('[role="alert"]')!.textContent).toContain('motivo del rechazo');

    const input = el.querySelector<HTMLInputElement>('#reject-r1')!;
    input.value = 'No consta en el cuadrante';
    input.dispatchEvent(new Event('input'));
    button('Confirmar rechazo').click();
    const req = http.expectOne((r) => r.url.endsWith('/corrections/r1/reject'));
    expect(req.request.body).toEqual({ comment: 'No consta en el cuadrante' });
  });

  it('muestra el error de la API sin quitar la solicitud', () => {
    const { fixture, el } = render([request({})]);
    Array.from(el.querySelectorAll('button')).find((b) => b.textContent!.includes('Aprobar'))!.click();
    http
      .expectOne((r) => r.url.endsWith('/corrections/r1/approve'))
      .flush({ message: 'El intervalo se solapa con otro registro.' }, { status: 409, statusText: 'Conflict' });
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')!.textContent).toContain('se solapa');
    expect(el.querySelectorAll('li').length).toBe(1);
  });
});

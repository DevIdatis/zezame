import { TestBed } from '@angular/core/testing';
import { SimpleChange } from '@angular/core';
import { HttpTestingController } from '@angular/common/http/testing';
import { testProviders } from '../../../../../../testing/test-providers';
import { EntryFormDialog } from './entry-form-dialog';
import { AuthorizationService } from '../../../../../core/services/authorization.service';

describe('Diálogo de entrada con aprobación de correcciones (BL-30)', () => {
  let http: HttpTestingController;

  function render(admin: boolean, requireApproval: boolean) {
    TestBed.configureTestingModule({
      providers: [...testProviders, { provide: AuthorizationService, useValue: { canManageUsers: () => admin } }],
    });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(EntryFormDialog);
    const dialog = fixture.componentInstance;
    dialog.open = true;
    dialog.date = '2026-12-03';
    dialog.ngOnChanges({ open: new SimpleChange(false, true, true) });
    if (!admin) http.expectOne((r) => r.url.endsWith('/corrections/settings')).flush({ requireApproval });
    else http.expectNone((r) => r.url.endsWith('/corrections/settings'));
    http.expectOne((r) => r.url.endsWith('/projects')).flush([]);
    fixture.detectChanges();
    return { fixture, dialog, el: fixture.nativeElement as HTMLElement };
  }

  it('avisa de que se revisará, pide motivo y, si queda pendiente, lo dice sin cerrarse', () => {
    const { fixture, dialog, el } = render(false, true);
    let closed = false;
    let created = 0;
    dialog.openChange.subscribe(() => (closed = true));
    dialog.created.subscribe(() => created++);
    expect(el.textContent).toContain('Tu organización revisa las correcciones');
    expect(el.textContent).toContain('Enviar para aprobación');

    dialog.reason.set('Olvidé fichar la reunión');
    dialog.submit();
    const req = http.expectOne((r) => r.url.endsWith('/timeEntries/createManual'));
    expect(req.request.body.reason).toBe('Olvidé fichar la reunión');
    req.flush({ pending: true, request: { id: 'r1', status: 'pending' } }, { status: 202, statusText: 'Accepted' });
    fixture.detectChanges();

    expect(closed).toBeFalse();
    expect(created).toBe(1);
    expect(el.querySelector('[role="status"]')!.textContent).toContain('Corrección enviada para aprobación');
  });

  it('sin aprobación (o para Owner/Admin) guarda y se cierra como siempre', () => {
    const { dialog, el } = render(true, false);
    let closed = false;
    dialog.openChange.subscribe(() => (closed = true));
    expect(el.textContent).not.toContain('Tu organización revisa');
    dialog.submit();
    http.expectOne((r) => r.url.endsWith('/timeEntries/createManual')).flush({ id: 'e1' });
    expect(closed).toBeTrue();
  });
});

import { testProviders } from '../../../../testing/test-providers';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';

import { Settings } from './settings';
import { AuthService } from 'services/auth.service';

describe('Settings', () => {
  let component: Settings;
  let fixture: ComponentFixture<Settings>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Settings],
      providers: [...testProviders],
    }).compileComponents();

    fixture = TestBed.createComponent(Settings);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  describe('foto de perfil (BL-34)', () => {
    let http: HttpTestingController;
    const el = () => fixture.nativeElement as HTMLElement;

    beforeEach(() => {
      http = TestBed.inject(HttpTestingController);
      http.expectOne((r) => r.url.endsWith('/users/me')).flush({
        id: 'u1', email: 'ana@example.test', fullName: 'Ana Pérez', role: 'Owner',
        timezone: null, language: null, avatarKey: null,
      });
      fixture.detectChanges();
    });

    async function choose(file: File) {
      const input = el().querySelector<HTMLInputElement>('[data-testid="avatar-input"]')!;
      const dt = new DataTransfer();
      dt.items.add(file);
      input.files = dt.files;
      await component.onAvatarFile({ target: input } as unknown as Event);
      fixture.detectChanges();
    }

    it('sin foto muestra las iniciales y «Subir foto»', () => {
      expect(el().querySelector('[data-testid="profile-avatar"]')!.textContent!.trim()).toBe('AP');
      expect(el().textContent).toContain('Subir foto');
      expect(el().textContent).not.toContain('Quitar foto');
    });

    it('rechaza otros formatos sin llamar a la API', async () => {
      await choose(new File(['GIF89a'], 'foto.gif', { type: 'image/gif' }));
      expect(el().querySelector('[role="alert"]')!.textContent).toContain('JPG, PNG o WebP');
      http.expectNone((r) => r.url.endsWith('/users/me/avatar'));
    });

    it('sube la foto recortada, la muestra y la pasa a la sesión; luego la quita', async () => {
      const patch = spyOn(TestBed.inject(AuthService), 'patchUser');
      const canvas = document.createElement('canvas');
      canvas.width = 80;
      canvas.height = 40;
      const png = await new Promise<Blob>((r) => canvas.toBlob((b) => r(b!), 'image/png'));
      await choose(new File([png], 'vacaciones.png', { type: 'image/png' }));

      const req = http.expectOne((r) => r.url.endsWith('/users/me/avatar') && r.method === 'PUT');
      const sent = (req.request.body as FormData).get('file') as File;
      expect(sent.name).toMatch(/^foto\.(webp|png)$/); // ni el nombre original sale del navegador
      const bitmap = await createImageBitmap(sent);
      expect([bitmap.width, bitmap.height]).toEqual([40, 40]);
      req.flush({ avatarKey: 'clave-nueva-00000000' });
      fixture.detectChanges();

      expect(el().querySelector('[data-testid="profile-avatar"] img')!.getAttribute('src')).toContain('/avatars/clave-nueva-00000000');
      expect(patch).toHaveBeenCalledWith({ avatarKey: 'clave-nueva-00000000' });
      expect(el().textContent).toContain('Foto de perfil actualizada');

      const remove = Array.from(el().querySelectorAll('button')).find((b) => b.textContent!.includes('Quitar foto'))!;
      remove.click();
      http.expectOne((r) => r.url.endsWith('/users/me/avatar') && r.method === 'DELETE').flush(null);
      fixture.detectChanges();
      expect(el().querySelector('[data-testid="profile-avatar"] img')).toBeNull();
      expect(patch).toHaveBeenCalledWith({ avatarKey: null });
    });

    it('explica el error de la API', async () => {
      const canvas = document.createElement('canvas');
      canvas.width = canvas.height = 10;
      const png = await new Promise<Blob>((r) => canvas.toBlob((b) => r(b!), 'image/png'));
      await choose(new File([png], 'f.png', { type: 'image/png' }));
      http
        .expectOne((r) => r.url.endsWith('/users/me/avatar'))
        .flush({ message: 'La imagen ocupa más de 2 MB.' }, { status: 400, statusText: 'Bad Request' });
      fixture.detectChanges();
      expect(el().querySelector('[role="alert"]')!.textContent).toContain('más de 2 MB');
    });
  });

  it('abre la pestaña que indica el enlace (?tab=notifications, BL-35)', async () => {
    TestBed.resetTestingModule();
    const { ActivatedRoute, convertToParamMap } = await import('@angular/router');
    await TestBed.configureTestingModule({
      imports: [Settings],
      providers: [
        ...testProviders,
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap({ tab: 'notifications' }) } } },
      ],
    }).compileComponents();
    const f = TestBed.createComponent(Settings);
    f.detectChanges();
    expect(f.componentInstance.activeTab()).toBe('notifications');
    expect((f.nativeElement as HTMLElement).querySelector('app-notification-settings')).not.toBeNull();
  });

  it('cierra la sesión en los demás dispositivos y lo confirma (BL-36)', () => {
    const http = TestBed.inject(HttpTestingController);
    component.setTab('security');
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const button = Array.from(el.querySelectorAll('button')).find((b) => b.textContent!.includes('Cerrar las demás sesiones'))!;
    button.click();
    fixture.detectChanges();
    expect(button.disabled).toBeTrue();
    const req = http.expectOne((r) => r.url.endsWith('/auth/logout-others'));
    expect(req.request.method).toBe('POST');
    req.flush(null);
    fixture.detectChanges();
    expect(el.textContent).toContain('se ha cerrado la sesión en todos tus demás dispositivos');

    button.click();
    http.expectOne((r) => r.url.endsWith('/auth/logout-others')).flush(null, { status: 500, statusText: 'Error' });
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')!.textContent).toContain('No se han podido cerrar');
  });
});

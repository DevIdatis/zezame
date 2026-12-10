import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { authTokenInterceptor } from '../auth-token.interceptor';
import { HttpTestingController } from '@angular/common/http/testing';
import { testProviders } from '../../../testing/test-providers';
import { environment } from '../../../environments/environment';
import { AuthService, decodeJwtPayload } from './auth.service';

/** JWT sin firmar, suficiente para que el servicio lea los claims. */
function fakeJwt(claims: Record<string, unknown>): string {
  const b64 = (o: unknown) => btoa(JSON.stringify(o)).replace(/=+$/, '');
  return `${b64({ alg: 'none' })}.${b64(claims)}.x`;
}
const token = fakeJwt({ sub: 'u1', email: 'o@x.com', name: 'Olivia', org_id: 'org', role: '3', is_platform_admin: 'false' });

describe('AuthService (sesión con cookie HttpOnly)', () => {
  let http: HttpTestingController;

  // Con el interceptor real: inyecta AuthService, así que se comprueba también que
  // la recuperación de la sesión no cae en una dependencia circular.
  async function create(): Promise<AuthService> {
    TestBed.configureTestingModule({
      providers: [
        ...testProviders,
        provideHttpClient(withInterceptors([authTokenInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
    const auth = TestBed.inject(AuthService);
    await Promise.resolve(); // la recuperación se lanza en un microtask
    return auth;
  }

  beforeEach(() => localStorage.clear());
  afterEach(() => {
    http.verify();
    localStorage.clear();
  });

  it('restores the session with the cookie and keeps the access token only in memory', async () => {
    const auth = await create();
    let ready = false;
    auth.ready$.subscribe((r) => (ready = r));

    const req = http.expectOne(`${environment.apiUrl}/auth/refresh`);
    expect(req.request.withCredentials).toBeTrue();
    expect(req.request.headers.get('X-Requested-With')).toBe('XMLHttpRequest');
    expect(req.request.body).toBeNull();
    req.flush({ token, expires: new Date(Date.now() + 60_000).toISOString(), refreshToken: null });

    expect(ready).toBeTrue();
    expect(auth.getToken()).toBe(token);
    expect(localStorage.length).toBe(0);
  });

  it('migrates an old localStorage session into the cookie once and removes it', async () => {
    localStorage.setItem('token', 'viejo');
    localStorage.setItem('refreshToken', 'rt-antiguo');
    await create();

    const req = http.expectOne(`${environment.apiUrl}/auth/refresh`);
    expect(req.request.body).toEqual({ refreshToken: 'rt-antiguo' });
    expect(localStorage.getItem('refreshToken')).toBeNull();
    expect(localStorage.getItem('token')).toBeNull();
    req.flush({ token, expires: new Date().toISOString() });
  });

  it('is ready without a user when there is no valid cookie', async () => {
    const auth = await create();
    let user: unknown = 'pendiente';
    auth.resolvedUser$.subscribe((u) => (user = u));
    expect(user).toBe('pendiente');

    http.expectOne(`${environment.apiUrl}/auth/refresh`).flush({ message: 'no' }, { status: 401, statusText: 'Unauthorized' });
    expect(user).toBeNull();
    expect(auth.getToken()).toBeNull();
  });

  it('switchOrganization renueva el access token caducado y reintenta una vez (BL-37)', async () => {
    const auth = await create();
    http.expectOne(`${environment.apiUrl}/auth/refresh`).flush({ token, expires: '2099-01-01', user: null });

    let result: unknown;
    auth.switchOrganization('org-2').subscribe((r) => (result = r));
    const first = http.expectOne(`${environment.apiUrl}/auth/switch-organization`);
    expect(first.request.body).toEqual({ organizationId: 'org-2' });
    expect(first.request.withCredentials).toBeTrue();
    first.flush({ message: 'Sesión no válida.' }, { status: 401, statusText: 'Unauthorized' });

    http.expectOne(`${environment.apiUrl}/auth/refresh`).flush({ token, expires: '2099-01-01', user: null });
    http.expectOne(`${environment.apiUrl}/auth/switch-organization`).flush({ twoFactorRequired: true, challenge: 'r' });
    expect(result).toEqual({ twoFactorRequired: true, challenge: 'r' });
  });

  it('login con varias organizaciones no abre sesión hasta elegir (BL-37)', async () => {
    const auth = await create();
    http.expectOne(`${environment.apiUrl}/auth/refresh`).flush({}, { status: 401, statusText: 'Unauthorized' });

    auth.login({ email: 'o@x.com', password: 'x' }).subscribe();
    http.expectOne(`${environment.apiUrl}/auth/login`).flush({
      organizationRequired: true,
      organizations: [{ organizationId: 'a', organizationName: 'A', role: 'Owner' }],
    });
    expect(auth.getToken()).toBeNull();
  });
});

describe('decodeJwtPayload', () => {
  /** Codifica como un servidor real: JSON en UTF-8 y base64url sin relleno. */
  function utf8Jwt(claims: Record<string, unknown>): string {
    const bytes = new TextEncoder().encode(JSON.stringify(claims));
    const b64 = btoa(String.fromCharCode(...bytes)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
    return `eyJhbGciOiJub25lIn0.${b64}.x`;
  }

  it('conserva tildes, eñes y diéresis (antes salía «JosÃ©»)', () => {
    const payload = decodeJwtPayload(
      utf8Jwt({ name: 'José Núñez Güell', org_name: 'Fundación Ñandú' }),
    ) as { name: string; org_name: string };
    expect(payload.name).toBe('José Núñez Güell');
    expect(payload.org_name).toBe('Fundación Ñandú');
  });

});

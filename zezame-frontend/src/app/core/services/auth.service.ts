import { Injectable, PLATFORM_ID, inject } from '@angular/core';
import { Router } from '@angular/router';
import {
  BehaviorSubject,
  catchError,
  filter,
  finalize,
  map,
  Observable,
  of,
  shareReplay,
  switchMap,
  take,
  tap,
} from 'rxjs';
import { HttpClient, HttpHeaders } from '@angular/common/http';
import { environment } from '../../../environments/environment';
import { LoginRequest, RegisterRequest, TokenResponse, TwoFactorChallenge, User, isTwoFactorChallenge } from '../models';
import { isPlatformBrowser } from '@angular/common';
import { OrganizationRole } from '../enum/organization-role.enum';

/** Cabecera anti-CSRF que la API exige cuando el refresh token llega en la cookie. */
const CSRF_HEADERS = new HttpHeaders({ 'X-Requested-With': 'XMLHttpRequest' });
/** Claves de versiones anteriores, que guardaban los tokens en localStorage. */
const LEGACY_KEYS = ['token', 'expires', 'refreshToken'];

/**
 * Decodifica el payload de un JWT respetando UTF-8.
 * `atob` devuelve bytes como caracteres Latin-1, así que «José» salía como «JosÃ©»;
 * hay que pasar esos bytes por TextDecoder.
 */
export function decodeJwtPayload(token: string): unknown {
  const b64 = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
  const padded = b64 + '='.repeat((4 - (b64.length % 4)) % 4);
  const binary = atob(padded);
  const bytes = Uint8Array.from(binary, (c) => c.charCodeAt(0));
  return JSON.parse(new TextDecoder('utf-8').decode(bytes));
}

/**
 * Sesión del usuario.
 *
 * - El access token (15 min) vive solo en memoria: no se guarda en localStorage.
 * - El refresh token está en una cookie HttpOnly que pone la API: JavaScript no puede leerlo,
 *   así que un XSS no puede robar la sesión. Al cargar la página se pide un access token
 *   nuevo con esa cookie (restoreSession).
 * - `ready$` indica que ya se sabe si hay sesión; los guards esperan a esa señal.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly api = environment.apiUrl;
  private platformId = inject(PLATFORM_ID);
  private isBrowser = isPlatformBrowser(this.platformId);

  private accessToken: string | null = null;

  private user$ = new BehaviorSubject<User | null>(null);
  public currentUser$ = this.user$.asObservable();
  private ready = new BehaviorSubject<boolean>(false);
  public readonly ready$ = this.ready.asObservable();

  /** Usuario una vez resuelta la sesión inicial (para guards). */
  public readonly resolvedUser$: Observable<User | null> = this.ready.pipe(
    filter((r) => r),
    take(1),
    switchMap(() => this.user$.pipe(take(1))),
  );

  public isLoggedIn$ = this.user$.pipe(map((user) => !!user));

  private loading$ = new BehaviorSubject<boolean>(false);
  public isLoading$ = this.loading$.asObservable();

  // Llamada de refresco en curso, compartida entre peticiones concurrentes.
  private refreshInFlight: Observable<string | null> | null = null;

  constructor() {
    this.restoreSession();
  }

  /** Con verificación en dos pasos devuelve el reto: la sesión llega con loginTwoFactor. */
  login(body: LoginRequest): Observable<TokenResponse | TwoFactorChallenge> {
    this.loading$.next(true);
    return this.http
      .post<TokenResponse | TwoFactorChallenge>(`${this.api}/auth/login`, body, { withCredentials: true })
      .pipe(
        tap((res) => {
          if (!isTwoFactorChallenge(res)) this.handleAuth(res);
        }),
        tap({ finalize: () => this.loading$.next(false) }),
      );
  }

  /** BL-32: segundo paso del login (código de la app o de recuperación). */
  loginTwoFactor(challenge: string, code: string): Observable<TokenResponse> {
    this.loading$.next(true);
    return this.http
      .post<TokenResponse>(`${this.api}/auth/login/2fa`, { challenge, code }, { withCredentials: true })
      .pipe(
        tap((res) => this.handleAuth(res)),
        tap({ finalize: () => this.loading$.next(false) }),
      );
  }

  register(body: RegisterRequest): Observable<TokenResponse> {
    this.loading$.next(true);
    return this.http
      .post<TokenResponse>(`${this.api}/auth/register`, body, { withCredentials: true })
      .pipe(
        tap((res) => this.handleAuth(res)),
        tap({ finalize: () => this.loading$.next(false) }),
      );
  }

  /** Cierre iniciado por el usuario: revoca el refresh token y borra la cookie en el backend. */
  logout(): void {
    if (this.isBrowser) {
      this.http
        .post(`${this.api}/auth/logout`, null, { withCredentials: true, headers: CSRF_HEADERS })
        .subscribe({ next: () => {}, error: () => {} });
    }
    this.forceLogout();
  }

  /** BL-36: cierra la sesión en los demás dispositivos; esta sigue abierta. */
  logoutOtherSessions(): Observable<void> {
    return this.http.post<void>(`${this.api}/auth/logout-others`, null, { headers: CSRF_HEADERS });
  }

  /** Cierre local (sesión caducada o refresco fallido): limpia y redirige. */
  forceLogout(): void {
    this.clearSession();
    this.router.navigate(['/main']);
  }

  private clearSession(): void {
    this.accessToken = null;
    this.user$.next(null);
  }

  /**
   * Renueva el access token con la cookie del refresh token. Comparte una única llamada
   * en curso entre peticiones concurrentes. Devuelve el nuevo access token o null.
   */
  refreshAccessToken(legacyRefreshToken?: string): Observable<string | null> {
    if (!this.isBrowser) return of(null);
    if (this.refreshInFlight) return this.refreshInFlight;

    // Solo para migrar sesiones antiguas: el token del localStorage va una vez en el cuerpo
    // y la API responde poniéndolo en la cookie.
    const body = legacyRefreshToken ? { refreshToken: legacyRefreshToken } : null;
    this.refreshInFlight = this.http
      .post<TokenResponse>(`${this.api}/auth/refresh`, body, { withCredentials: true, headers: CSRF_HEADERS })
      .pipe(
        tap((res) => this.handleAuth(res)),
        map((res) => res.token as string | null),
        catchError(() => {
          this.clearSession();
          return of(null);
        }),
        finalize(() => (this.refreshInFlight = null)),
        shareReplay(1),
      );

    return this.refreshInFlight;
  }

  private handleAuth(res: TokenResponse): void {
    this.accessToken = res.token;
    this.setUserFromToken(res.token, res.user?.avatarKey ?? null);
  }

  private setUserFromToken(token: string, avatarKey: string | null = null): void {
    try {
      const payload = decodeJwtPayload(token) as any;
      this.user$.next({
        id: payload.sub || payload.nameidentifier,
        email: payload.email,
        fullName: payload.name,
        organizationId: payload.org_id,
        organizationName: payload.org_name,
        role: Number(payload.role) as OrganizationRole,
        isPlatformAdmin: payload.is_platform_admin === 'true',
        avatarKey,
      });
    } catch {
      this.user$.next(null);
    }
  }

  /** Recupera la sesión al cargar la app usando la cookie (o migrando una sesión antigua). */
  private restoreSession(): void {
    if (!this.isBrowser) {
      // En SSR no hay sesión; la validación real la hace el cliente.
      this.ready.next(true);
      return;
    }
    const legacy = localStorage.getItem('refreshToken') ?? undefined;
    LEGACY_KEYS.forEach((k) => localStorage.removeItem(k));
    // Aplazado: la petición pasa por los interceptores, que inyectan este mismo servicio.
    // Desde el constructor sería una dependencia circular (NG0200) y la sesión se perdería.
    queueMicrotask(() => this.refreshAccessToken(legacy).subscribe(() => this.ready.next(true)));
  }

  /** Access token actual (solo en memoria). */
  getToken(): string | null {
    return this.accessToken;
  }

  verifyEmail(token: string): Observable<unknown> {
    return this.http.post(`${this.api}/auth/verify-email`, { token });
  }

  forgotPassword(email: string): Observable<unknown> {
    return this.http.post(`${this.api}/auth/forgot-password`, { email });
  }

  resetPassword(token: string, newPassword: string): Observable<unknown> {
    return this.http.post(`${this.api}/auth/reset-password`, { token, newPassword });
  }

  // La persona invitada crea su cuenta y queda logueada (la API pone la cookie de sesión).
  acceptInvitation(token: string, fullName: string, password: string): Observable<TokenResponse> {
    return this.http
      .post<TokenResponse>(
        `${this.api}/auth/accept-invitation`,
        { token, fullName, password },
        { withCredentials: true },
      )
      .pipe(tap((res) => this.handleAuth(res)));
  }

  // Actualiza en memoria el usuario actual (p. ej. tras editar el perfil)
  patchUser(patch: Partial<User>): void {
    const current = this.user$.value;
    if (current) this.user$.next({ ...current, ...patch });
  }
}

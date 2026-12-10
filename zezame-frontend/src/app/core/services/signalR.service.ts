import { inject, Injectable, PLATFORM_ID } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { AuthService } from 'services/auth.service';
import { distinctUntilChanged, map, Subject } from 'rxjs';
import { environment } from '../../../environments/environment';
import { HubConnection, HubConnectionBuilder, HubConnectionState } from '@microsoft/signalr';

@Injectable({ providedIn: 'root' })
export class SignalRService {
  private hub: HubConnection;
  private auth = inject(AuthService);
  private isBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  private start$ = new Subject<void>();
  private pause$ = new Subject<void>();
  private stop$ = new Subject<void>();
  private resume$ = new Subject<void>();
  private teamStatus$ = new Subject<void>();

  constructor() {
    this.hub = new HubConnectionBuilder()
      .withUrl(environment.hubUrl, {
        accessTokenFactory: () => this.auth.getToken() ?? '',
      })
      .withAutomaticReconnect()
      .build();

    this.hub.on('TimerStarted', () => this.start$.next());
    this.hub.on('TimerPaused', () => this.pause$.next());
    this.hub.on('TimerStopped', () => this.stop$.next());
    this.hub.on('TimerResumed', () => this.resume$.next());
    // BL-29: aviso sin datos de que el estado del equipo ha cambiado (solo responsables).
    this.hub.on('TeamStatusChanged', () => this.teamStatus$.next());
    // Tras una reconexión pudo cambiar algo sin aviso: que se vuelva a pedir.
    this.hub.onreconnected(() => this.teamStatus$.next());

    if (!this.isBrowser) return;

    // La conexión pertenece al usuario con sesión: al cerrar sesión o cambiar de usuario
    // se cierra y se abre otra, para no recibir eventos de la persona anterior.
    this.auth.currentUser$
      .pipe(
        map((u) => u?.id ?? null),
        distinctUntilChanged(),
      )
      .subscribe((userId) => void this.reconnect(userId));
  }

  private async reconnect(userId: string | null): Promise<void> {
    try {
      if (this.hub.state !== HubConnectionState.Disconnected) await this.hub.stop();
      if (userId) await this.hub.start();
    } catch (err) {
      console.error(err);
    }
  }

  onTimerStarted(fn: () => void) {
    return this.start$.subscribe(fn);
  }

  onTimerStopped(fn: () => void) {
    return this.stop$.subscribe(fn);
  }

  onTimerPaused(fn: () => void) {
    return this.pause$.subscribe(fn);
  }

  onTimerResumed(fn: () => void) {
    return this.resume$.subscribe(fn);
  }

  onTeamStatusChanged(fn: () => void) {
    return this.teamStatus$.subscribe(fn);
  }
}

import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
  provideZoneChangeDetection,
} from '@angular/core';
import { provideRouter } from '@angular/router';

import { routes } from './app.routes';
import { provideClientHydration, withEventReplay } from '@angular/platform-browser';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { authTokenInterceptor } from './core/auth-token.interceptor';
import { authErrorInterceptor } from './core/auth-error.interceptor';
import { timeZoneInterceptor } from './core/time-zone.interceptor';
import { InstallPrompt } from './core/pwa';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideRouter(routes),
    provideClientHydration(withEventReplay()),
    provideHttpClient(withInterceptors([authTokenInterceptor, timeZoneInterceptor, authErrorInterceptor]), withFetch()),
    // BL-39: escuchar desde el arranque, porque el navegador ofrece la instalación muy pronto.
    provideAppInitializer(() => void inject(InstallPrompt)),
  ],
};

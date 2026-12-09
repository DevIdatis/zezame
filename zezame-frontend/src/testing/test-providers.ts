import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';

/** Providers comunes para los specs de componentes: HTTP simulado y router vacío. */
export const testProviders = [provideHttpClient(), provideHttpClientTesting(), provideRouter([])];

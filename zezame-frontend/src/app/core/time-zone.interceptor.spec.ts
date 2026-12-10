import { TestBed } from '@angular/core/testing';
import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { browserTimeZone, timeZoneInterceptor } from './time-zone.interceptor';
import { environment } from '../../environments/environment';

describe('timeZoneInterceptor', () => {
  let http: HttpClient;
  let ctrl: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors([timeZoneInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    ctrl = TestBed.inject(HttpTestingController);
  });
  afterEach(() => ctrl.verify());

  it('envía la zona del navegador solo a la API propia', () => {
    http.get(`${environment.apiUrl}/reports/day`).subscribe();
    http.get('https://otro.example.com/x').subscribe();

    const api = ctrl.expectOne(`${environment.apiUrl}/reports/day`);
    expect(api.request.headers.get('X-Time-Zone')).toBe(browserTimeZone());
    const other = ctrl.expectOne('https://otro.example.com/x');
    expect(other.request.headers.has('X-Time-Zone')).toBeFalse();
    api.flush({});
    other.flush({});
  });
});

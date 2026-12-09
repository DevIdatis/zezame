import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { COOKIE_NOTICE_KEY, CookieNotice } from './cookie-notice';

describe('CookieNotice', () => {
  beforeEach(() => {
    localStorage.removeItem(COOKIE_NOTICE_KEY);
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });
  afterEach(() => localStorage.removeItem(COOKIE_NOTICE_KEY));

  it('se muestra hasta que se cierra y recuerda el cierre', async () => {
    const f = TestBed.createComponent(CookieNotice);
    f.detectChanges();
    await f.whenStable();
    expect(f.componentInstance.visible()).toBeTrue();

    f.componentInstance.dismiss();
    expect(localStorage.getItem(COOKIE_NOTICE_KEY)).toBe('1');

    const again = TestBed.createComponent(CookieNotice);
    again.detectChanges();
    await again.whenStable();
    expect(again.componentInstance.visible()).toBeFalse();
  });
});

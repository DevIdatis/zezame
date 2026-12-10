import { TestBed } from '@angular/core/testing';
import { OnlineStatus } from '../../core/pwa';
import { OfflineBanner } from './offline-banner';

describe('Aviso sin conexión (BL-39)', () => {
  it('solo aparece sin red y se anuncia a lectores de pantalla', () => {
    const fixture = TestBed.createComponent(OfflineBanner);
    const status = TestBed.inject(OnlineStatus);
    status.online.set(true);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[role="status"]')!.textContent!.trim()).toBe('');

    status.online.set(false);
    fixture.detectChanges();
    expect(el.querySelector('[role="status"]')!.textContent).toContain('Sin conexión.');
  });
});

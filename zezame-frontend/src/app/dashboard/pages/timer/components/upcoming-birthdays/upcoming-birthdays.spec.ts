import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { testProviders } from '../../../../../../testing/test-providers';
import { UpcomingBirthdays } from './upcoming-birthdays';

describe('Cumpleaños esta semana (BL-38)', () => {
  let http: HttpTestingController;

  function render(items: unknown[]) {
    TestBed.configureTestingModule({ providers: [...testProviders] });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(UpcomingBirthdays);
    fixture.detectChanges();
    http.expectOne((r) => r.url.endsWith('/birthdays/upcoming')).flush(items);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  afterEach(() => http.verify());

  it('no se muestra si no hay cumpleaños', () => {
    expect(render([]).querySelector('section')).toBeNull();
  });

  it('lista hoy, mañana y los siguientes días', () => {
    const el = render([
      { userId: '1', fullName: 'Lucía Peñalver', avatarKey: null, month: 12, day: 10, daysUntil: 0, isMe: false },
      { userId: '2', fullName: 'Íñigo Ramírez', avatarKey: null, month: 12, day: 11, daysUntil: 1, isMe: true },
      { userId: '3', fullName: 'José Núñez Güell', avatarKey: null, month: 12, day: 14, daysUntil: 4, isMe: false },
    ]);
    expect(el.querySelector('h3')!.textContent).toContain('Cumpleaños esta semana');
    const rows = Array.from(el.querySelectorAll('li')).map((li) => li.textContent!.replace(/\s+/g, ' ').trim());
    expect(rows[0]).toContain('Lucía Peñalver');
    expect(rows[0]).toContain('Hoy');
    expect(rows[1]).toContain('Tú');
    expect(rows[1]).toContain('Mañana');
    expect(rows[2]).toContain('El 14 de diciembre');
  });
});

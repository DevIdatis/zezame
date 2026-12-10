import { TestBed } from '@angular/core/testing';
import { UserAvatar, avatarSrc, initialsOf } from './user-avatar';

describe('Foto de perfil o iniciales (BL-34)', () => {
  function render(inputs: { name?: string; avatarKey?: string | null; decorative?: boolean }) {
    const fixture = TestBed.createComponent(UserAvatar);
    for (const [k, v] of Object.entries(inputs)) fixture.componentRef.setInput(k, v);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('saca las iniciales con acentos y eñes', () => {
    expect(initialsOf('José Núñez Güell')).toBe('JG');
    expect(initialsOf('íñigo')).toBe('Í');
    expect(initialsOf('  ')).toBe('?');
  });

  it('sin foto pinta las iniciales con nombre accesible; con foto, la imagen de la API', () => {
    const { el } = render({ name: 'Lucía Peñalver' });
    expect(el.querySelector('img')).toBeNull();
    const initials = el.querySelector('[role="img"]')!;
    expect(initials.textContent!.trim()).toBe('LP');
    expect(initials.getAttribute('aria-label')).toBe('Lucía Peñalver');

    const withPhoto = render({ name: 'Lucía Peñalver', avatarKey: 'abc_DEF-123' }).el.querySelector('img')!;
    expect(withPhoto.getAttribute('src')).toBe(avatarSrc('abc_DEF-123')!);
    expect(withPhoto.getAttribute('src')).toMatch(/\/api\/avatars\/abc_DEF-123$/);
    expect(withPhoto.getAttribute('alt')).toBe('Lucía Peñalver');
  });

  it('junto a un nombre visible no se repite al lector de pantalla', () => {
    const { el } = render({ name: 'Íñigo Ramírez', decorative: true });
    expect(el.querySelector('[role="img"]')).toBeNull();
    expect(el.querySelector('span')!.getAttribute('aria-hidden')).toBe('true');
  });

  it('si la foto no carga vuelve a las iniciales, y lo reintenta con otra clave', () => {
    const { fixture, el } = render({ name: 'Ana Pérez', avatarKey: 'borrada-0000000000' });
    el.querySelector('img')!.dispatchEvent(new Event('error'));
    fixture.detectChanges();
    expect(el.querySelector('img')).toBeNull();
    expect(el.textContent!.trim()).toBe('AP');

    fixture.componentRef.setInput('avatarKey', 'nueva-000000000000');
    fixture.detectChanges();
    expect(el.querySelector('img')).not.toBeNull();
  });
});

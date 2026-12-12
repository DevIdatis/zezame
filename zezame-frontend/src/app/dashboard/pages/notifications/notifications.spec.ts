import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { of } from 'rxjs';
import { testProviders } from '../../../../testing/test-providers';
import { NotificationService } from 'services/notification.service';
import { AppNotification, NotificationPage } from '../../../core/models';
import { Notifications } from './notifications';

const n = (over: Partial<AppNotification>): AppNotification => ({
  id: 'n', title: 'Aviso', message: 'Texto', type: 'Info', isRead: false, createdAt: new Date().toISOString(),
  category: 'General', link: null, ...over,
});

describe('Notifications (página)', () => {
  let fixture: ComponentFixture<Notifications>;
  let c: Notifications;
  let service: jasmine.SpyObj<NotificationService>;
  let page: NotificationPage;

  beforeEach(async () => {
    page = {
      items: [
        n({ id: 'a', title: 'Te han añadido a un proyecto', category: 'Tasks', link: '/dashboard/projects' }),
        n({ id: 'b', title: 'Corrección aprobada', category: 'Corrections', isRead: true, link: '/dashboard/calendar' }),
      ],
      total: 2, page: 1, pageSize: 20, unread: 1,
    };
    service = jasmine.createSpyObj('NotificationService', ['page', 'markRead', 'markUnread', 'markAllRead', 'bulk', 'delete']);
    service.page.and.callFake(() => of(page));
    service.markRead.and.returnValue(of(void 0));
    service.markUnread.and.returnValue(of(void 0));
    service.bulk.and.returnValue(of(2));
    await TestBed.configureTestingModule({
      imports: [Notifications],
      providers: [...testProviders, { provide: NotificationService, useValue: service }],
    }).compileComponents();
    fixture = TestBed.createComponent(Notifications);
    c = fixture.componentInstance;
    fixture.detectChanges();
  });

  const text = () => (fixture.nativeElement as HTMLElement).textContent ?? '';

  it('lista las notificaciones con su tipo y cuántas quedan sin leer', () => {
    expect(service.page).toHaveBeenCalledWith({ page: 1, pageSize: 20, unread: false, category: null });
    expect(text()).toContain('Tienes 1 sin leer');
    expect(text()).toContain('Te han añadido a un proyecto');
    expect(text()).toContain('Tareas y proyectos');
    expect(text()).toContain('Correcciones');
  });

  it('los filtros vuelven a pedir la primera página', () => {
    c.goTo(1);
    c.setUnreadOnly(true);
    expect(service.page).toHaveBeenCalledWith({ page: 1, pageSize: 20, unread: true, category: null });
    c.setCategory('Tasks');
    expect(service.page).toHaveBeenCalledWith({ page: 1, pageSize: 20, unread: true, category: 'Tasks' });
    c.setCategory('');
    expect(c.category()).toBeNull();
  });

  it('al abrir una, se marca como leída y lleva a lo que avisa', () => {
    const router = TestBed.inject(Router);
    const nav = spyOn(router, 'navigateByUrl').and.resolveTo(true);
    c.open(c.items()[0]);
    expect(service.markRead).toHaveBeenCalledWith('a');
    expect(nav).toHaveBeenCalledWith('/dashboard/projects');
    expect(c.unread()).toBe(0);
    expect(c.items()[0].isRead).toBeTrue();
  });

  it('marca como no leída una leída', () => {
    c.toggleRead(c.items()[1]);
    expect(service.markUnread).toHaveBeenCalledWith('b');
    expect(c.unread()).toBe(2);
  });

  it('acciones sobre varias: seleccionar todas y borrar tras confirmar', () => {
    c.toggleAll();
    expect(c.selectedCount()).toBe(2);
    c.confirmDelete.set(true);
    fixture.detectChanges();
    expect(text()).toContain('¿Borrar 2? No se puede deshacer.');
    c.bulk('delete');
    expect(service.bulk).toHaveBeenCalledWith('delete', ['a', 'b']);
    expect(c.selectedCount()).toBe(0);
  });
});

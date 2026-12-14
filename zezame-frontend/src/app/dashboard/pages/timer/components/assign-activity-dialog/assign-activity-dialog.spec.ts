import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SimpleChange } from '@angular/core';
import { BehaviorSubject, of } from 'rxjs';
import { testProviders } from '../../../../../../testing/test-providers';
import { AssignActivityDialog, AssignSelection } from './assign-activity-dialog';
import { ActivityService } from 'services/activity.service';
import { AuthService } from 'services/auth.service';
import { AuthorizationService } from 'services/authorization.service';
import { Activity } from '../../../../../core/models';

const task = (over: Partial<Activity>): Activity => ({
  id: 't', name: 'Tarea', description: null, emoji: null, status: 'Todo', projectId: 'p1', projectName: 'Campaña',
  assignedToName: null, assignedToId: null, estimatedMinutes: null, actualMinutes: 0, createdAt: '', ...over,
});

describe('AssignActivityDialog («+» del temporizador)', () => {
  let fixture: ComponentFixture<AssignActivityDialog>;
  let c: AssignActivityDialog;
  let activities: jasmine.SpyObj<ActivityService>;
  // Rol en la organización (null = sin organización).
  let role: string | null = 'Employee';
  let emitted: AssignSelection[];

  async function setup(mine: Activity[], byProject: Record<string, Activity[]>) {
    activities = jasmine.createSpyObj('ActivityService', ['mine', 'byProject', 'create']);
    activities.mine.and.returnValue(of(mine));
    activities.byProject.and.callFake((id: string) => of(byProject[id] ?? []));
    await TestBed.configureTestingModule({
      imports: [AssignActivityDialog],
      providers: [
        ...testProviders,
        { provide: ActivityService, useValue: activities },
        { provide: AuthService, useValue: { currentUser$: new BehaviorSubject({ id: 'me' }) } },
        { provide: AuthorizationService, useValue: { getRole: () => role } },
      ],
    }).compileComponents();
    fixture = TestBed.createComponent(AssignActivityDialog);
    c = fixture.componentInstance;
    c.projects = [
      { id: 'p1', name: 'Campaña', color: '' },
      { id: 'p2', name: 'Web', color: '' },
    ];
    c.open = true;
    emitted = [];
    c.assign.subscribe((e) => emitted.push(e));
    c.ngOnChanges({ open: new SimpleChange(false, true, true) });
    fixture.detectChanges();
  }

  const text = () => (fixture.nativeElement as HTMLElement).textContent ?? '';

  beforeEach(() => (role = 'Employee'));

  it('muestra mis tareas abiertas y al elegir una asocia su proyecto y su tarea', async () => {
    await setup(
      [
        task({ id: 'm1', name: 'Diseñar cartelería', projectId: 'p2', projectName: 'Web', status: 'InProgress' }),
        task({ id: 'm2', name: 'Ya hecha', status: 'Done' }),
      ],
      {},
    );
    expect(text()).toContain('Mis tareas');
    expect(text()).toContain('Diseñar cartelería');
    expect(text()).toContain('Web · En curso');
    expect(text()).not.toContain('Ya hecha');

    c.selectMyTask(c.myTasks()[0]);
    expect(c.selectedProjectId()).toBe('p2');
    c.handleAssign();
    expect(emitted).toEqual([{ projectId: 'p2', activityId: 'm1', activityName: 'Diseñar cartelería' }]);
  });

  it('las tareas del proyecto excluyen hechas y canceladas', async () => {
    await setup([], {
      p1: [task({ id: 'a', name: 'Abierta' }), task({ id: 'b', name: 'Cerrada', status: 'Done' }), task({ id: 'x', name: 'Anulada', status: 'Cancelled' })],
    });
    expect(c.filtered().map((a) => a.name)).toEqual(['Abierta']);
  });

  it('BL-19: un empleado crea una tarea real asignada a sí mismo y queda elegida', async () => {
    await setup([], { p1: [] });
    activities.create.and.returnValue(of(task({ id: 'n', name: 'Reunión de planning', assignedToId: 'me' })));
    expect(text()).toContain('Nueva tarea en Campaña');
    c.onCustomInput('  Reunión de planning ');
    c.createTask();
    expect(activities.create).toHaveBeenCalledWith({ name: 'Reunión de planning', projectId: 'p1', assignedToId: 'me' });
    expect(c.selectedActivityId()).toBe('n');
    expect(c.customActivity()).toBe('');
    c.handleAssign();
    expect(emitted[0]).toEqual({ projectId: 'p1', activityId: 'n', activityName: 'Reunión de planning' });
  });

  it('sin organización no se crean tareas: el texto queda como nota sin tarea', async () => {
    role = null;
    await setup([], { p1: [] });
    fixture.detectChanges();
    expect(text()).not.toContain('Crear tarea');
    expect(text()).toContain('Se guarda como nota');
    c.onCustomInput('Llamada con cliente');
    c.createTask();
    expect(activities.create).not.toHaveBeenCalled();
    c.handleAssign();
    expect(emitted[0]).toEqual({ projectId: 'p1', activityId: null, activityName: 'Llamada con cliente' });
  });
});

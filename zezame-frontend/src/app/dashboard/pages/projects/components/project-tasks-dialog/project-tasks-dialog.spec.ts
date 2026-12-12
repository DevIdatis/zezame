import { ComponentFixture, TestBed } from '@angular/core/testing';
import { BehaviorSubject, of } from 'rxjs';
import { testProviders } from '../../../../../../testing/test-providers';
import { ProjectTasksDialog } from './project-tasks-dialog';
import { ActivityService } from '../../../../../core/services/activity.service';
import { ProjectService } from 'services/project.service';
import { AuthService } from 'services/auth.service';
import { ACTIVITY_STATUS_LABELS, Activity, Project } from '../../../../../core/models';

const project = { id: 'p1', name: 'Campaña', emoji: null } as Project;
const task = (over: Partial<Activity>): Activity => ({
  id: 't', name: 'Tarea', description: null, emoji: null, status: 'Todo', projectId: 'p1', projectName: 'Campaña',
  assignedToName: null, assignedToId: null, estimatedMinutes: null, actualMinutes: 0, createdAt: '', ...over,
});

describe('ProjectTasksDialog', () => {
  let fixture: ComponentFixture<ProjectTasksDialog>;
  let activities: jasmine.SpyObj<ActivityService>;
  let manager = true;

  async function setup(list: Activity[]) {
    activities = jasmine.createSpyObj('ActivityService', ['byProject', 'create', 'update', 'setStatus', 'remove']);
    activities.byProject.and.returnValue(of(list));
    await TestBed.configureTestingModule({
      imports: [ProjectTasksDialog],
      providers: [
        ...testProviders,
        { provide: ActivityService, useValue: activities },
        { provide: ProjectService, useValue: { getProjectMembers: () => of([{ id: 'u2', fullName: 'Lucía Peñalver' }]) } },
        { provide: AuthService, useValue: { currentUser$: new BehaviorSubject({ id: 'me' }) } },
      ],
    }).compileComponents();
    fixture = TestBed.createComponent(ProjectTasksDialog);
    // Lo que puede hacer cada persona viene en el proyecto (canManage).
    fixture.componentRef.setInput('project', { ...project, canManage: manager });
    fixture.componentRef.setInput('open', true);
    fixture.detectChanges();
  }

  const text = () => (fixture.nativeElement as HTMLElement).textContent ?? '';

  beforeEach(() => (manager = true));

  it('lista las tareas (en curso primero), oculta canceladas y cuenta el progreso sin ellas', async () => {
    await setup([
      task({ id: 'a', name: 'Hecha', status: 'Done' }),
      task({ id: 'b', name: 'En marcha', status: 'InProgress' }),
      task({ id: 'c', name: 'Anulada', status: 'Cancelled' }),
    ]);
    const names = Array.from(fixture.nativeElement.querySelectorAll('li p.font-medium')).map((p) => (p as HTMLElement).textContent!.trim());
    expect(names).toEqual(['En marcha', 'Hecha']);
    expect(text()).toContain('1/2 hechas');
    expect(text()).toContain('Mostrar canceladas (1)');
  });

  it('cambia el estado con PATCH y avisa del cambio', async () => {
    await setup([task({ id: 'a', name: 'Diseñar' })]);
    activities.setStatus.and.returnValue(of(task({ id: 'a', name: 'Diseñar', status: 'Done' })));
    let changed = 0;
    fixture.componentInstance.changed.subscribe(() => changed++);
    const select = fixture.nativeElement.querySelector('[role=combobox][aria-label="Estado de Diseñar"]') as HTMLElement;
    select.click();
    fixture.detectChanges();
    const done = Array.from(fixture.nativeElement.querySelectorAll('[role=option]') as NodeListOf<HTMLElement>)
      .find((o) => o.textContent?.trim() === ACTIVITY_STATUS_LABELS.Done)!;
    done.click();
    fixture.detectChanges();
    expect(activities.setStatus).toHaveBeenCalledWith('a', 'Done');
    expect(changed).toBe(1);
    expect(text()).toContain('1/1 hechas');
  });

  it('crea una tarea con estimación en horas decimales (1,5 h = 90 min)', async () => {
    await setup([]);
    const c = fixture.componentInstance;
    activities.create.and.returnValue(of(task({ id: 'n', name: 'Nueva' })));
    c.startNew();
    c.setDraft('name', '  Nueva ');
    c.setDraft('estimateHours', '1,5');
    c.setDraft('assignedToId', 'u2');
    c.save();
    expect(activities.create).toHaveBeenCalledWith({
      name: 'Nueva', description: null, assignedToId: 'u2', estimatedMinutes: 90, projectId: 'p1',
    });
    expect(c.tasks().length).toBe(1);
    c.startNew();
    c.setDraft('name', 'Otra');
    c.setDraft('estimateHours', 'mucho');
    c.save();
    expect(activities.create).toHaveBeenCalledTimes(1);
    expect(c.error()).toContain('estimación');
  });

  it('un empleado solo cambia el estado de sus tareas, no ve editar ni borrar, y crea las suyas (BL-19)', async () => {
    manager = false;
    await setup([task({ id: 'mine', name: 'Mía', assignedToId: 'me' }), task({ id: 'other', name: 'Ajena', assignedToId: 'u2' })]);
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[role=combobox][aria-label="Estado de Mía"]')).not.toBeNull();
    expect(el.querySelector('[role=combobox][aria-label="Estado de Ajena"]')).toBeNull();
    expect(el.querySelector('[aria-label^="Editar"]')).toBeNull();
    expect(el.querySelector('[aria-label^="Borrar"]')).toBeNull();
    // BL-19: puede crear tareas, que se le asignan a ella (sin elegir persona).
    expect(text()).toContain('Nueva tarea');
    const c = fixture.componentInstance;
    c.startNew();
    fixture.detectChanges();
    expect(text()).toContain('Se asignará a ti.');
    expect(el.querySelector('#task-assignee')).toBeNull();
  });
});

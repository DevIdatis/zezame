import { CommonModule } from '@angular/common';
import { Component, computed, EventEmitter, inject, Input, Output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { LucideAngularModule, X, Loader2, Plus } from 'lucide-angular';
import { Project, UpdateProjectRequest, UserOrgDto } from '../../../../../core/models';
import { apiErrorMessage } from '../../../../../core/api-error';
import { DatePicker } from '../../../../../shared/form-controls';
import { ProjectService } from 'services/project.service';
import { UserService } from 'services/user.service';
import { UserAvatar } from '../../../../../shared/user-avatar/user-avatar';

@Component({
  selector: 'app-project-manage-dialog',
  imports: [CommonModule, FormsModule, LucideAngularModule, UserAvatar, DatePicker],
  templateUrl: './project-manage-dialog.html',
  styleUrl: './project-manage-dialog.scss',
})
export class ProjectManageDialog {
  @Input() open = false;
  @Input() project: Project | null = null;
  @Output() openChange = new EventEmitter<boolean>();
  @Output() updated = new EventEmitter<Project>();

  private projectService = inject(ProjectService);
  private userService = inject(UserService);
  icons = { X, Loader2, Plus };
  // Estado editable del proyecto
  selectedStatus = signal<'Active' | 'Paused' | 'Completed'>('Active');
  editableName = signal('');
  editableDescription = signal('');
  /** Fecha de finalización en formato YYYY-MM-DD ('' = sin fecha). */
  editableDeadline = signal('');
  error = signal<string | null>(null);
  members = signal<UserOrgDto[]>([]);
  availableUsers = signal<UserOrgDto[]>([]);
  searchUser = signal('');
  saving = signal(false);

  statuses = [
    { value: 'Active', label: 'Activo', color: 'bg-success/10 text-success border-success/30' },
    { value: 'Paused', label: 'Pausado', color: 'bg-yellow/20 text-warning border-yellow/40' },
    { value: 'Completed', label: 'Completado', color: 'bg-cyan/15 text-coral border-cyan/30' },
  ];

  /** Sin permiso, el diálogo solo muestra el proyecto (la API rechazaría los cambios). */
  get canManage(): boolean {
    return this.project?.canManage ?? false;
  }

  ngOnInit(): void {
    // La lista de la organización solo hace falta para añadir miembros.
    if (this.canManage) this.loadAvailableUsers();
  }

  ngOnChanges(): void {
    if (this.open && this.project) {
      this.selectedStatus.set(this.project.status as any);
      this.editableName.set(this.project.name);
      this.editableDescription.set(this.project.description || '');
      this.editableDeadline.set(this.project.deadline?.slice(0, 10) ?? '');
      this.error.set(null);
      if (this.canManage && this.availableUsers().length === 0) this.loadAvailableUsers();
      this.loadMembers();
    }
  }

  // Usuarios filtrados: coinciden con la búsqueda y aún no son miembros
  filteredAvailableUsers = computed(() => {
    const query = this.searchUser().toLowerCase().trim();
    if (!query) return [];

    const memberIds = new Set(this.members().map((m) => m.id));

    return this.availableUsers()
      .filter((u) => !memberIds.has(u.id))
      .filter((u) => (u.fullName ?? '').toLowerCase().includes(query));
  });

  private loadMembers(): void {
    if (!this.project) return;
    this.projectService.getProjectMembers(this.project.id).subscribe({
      next: (members) => this.members.set(members),
      error: (err) => console.error('Error cargando miembros:', err),
    });
  }

  private loadAvailableUsers(): void {
    this.projectService.getMembersOrganization().subscribe({
      next: (users) => this.availableUsers.set(users),
      error: (err) => console.error('Error cargando usuarios org:', err),
    });
  }

  // Cambiar estado
  changeStatus(status: 'Active' | 'Paused' | 'Completed'): void {
    this.selectedStatus.set(status);
  }

  addMember(user: UserOrgDto): void {
    if (!this.project || this.members().some((m) => m.id === user.id)) return;

    this.projectService.addMember(this.project.id, user.id).subscribe({
      next: () => {
        // Actualiza localmente sin recargar (más rápido)
        this.members.update((list) => [...list, user]);
      },
      error: (err) => console.error('Error añadiendo miembro:', err),
    });
  }

  onAddMemberClick(user: UserOrgDto): void {
    this.addMember(user);
    this.searchUser.set('');
  }

  // Quitar miembro
  removeMember(user: UserOrgDto): void {
    if (!this.project) return;

    this.projectService.removeMember(this.project.id, user.id).subscribe({
      next: () => {
        this.members.update((list) => list.filter((m) => m.id !== user.id));
      },
      error: (err) => console.error('Error quitando miembro:', err),
    });
  }

  // Guardar cambios
  save(): void {
    if (!this.project || !this.canManage) return;
    const name = this.editableName().trim();
    if (!name) {
      this.error.set('El proyecto necesita un nombre.');
      return;
    }
    this.saving.set(true);
    this.error.set(null);

    const deadline = this.editableDeadline();
    const payload: UpdateProjectRequest = {
      name,
      description: this.editableDescription(),
      status: this.selectedStatus(),
      deadline: deadline ? new Date(deadline).toISOString() : null,
      clearDeadline: !deadline,
    };

    this.projectService.update(this.project.id, payload).subscribe({
      next: (updated) => {
        this.saving.set(false);
        this.updated.emit(updated);
        this.close();
      },
      error: (err) => {
        this.error.set(apiErrorMessage(err, 'No se pudieron guardar los cambios.'));
        this.saving.set(false);
      },
    });
  }

  close(): void {
    this.openChange.emit(false);
  }
}

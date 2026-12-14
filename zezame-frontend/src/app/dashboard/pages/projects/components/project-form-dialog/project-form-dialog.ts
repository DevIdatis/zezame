import { Component, EventEmitter, Input, Output, inject, signal } from '@angular/core';
import { LucideAngularModule, X, FolderPlus } from 'lucide-angular';
import { ProjectService } from 'services/project.service';
import { Project } from '../../../../../core/models';
import { DatePicker } from '../../../../../shared/form-controls';

@Component({
  selector: 'app-project-form-dialog',
  imports: [LucideAngularModule, DatePicker],
  templateUrl: './project-form-dialog.html',
  styleUrl: './project-form-dialog.scss',
})
export class ProjectFormDialog {
  private projectService = inject(ProjectService);

  @Input() open = false;
  @Output() openChange = new EventEmitter<boolean>();
  @Output() created = new EventEmitter<Project>();

  X = X;
  FolderPlus = FolderPlus;

  name = signal('');
  description = signal('');
  emoji = signal('');
  color = signal('from-coral to-cyan');
  deadline = signal('');
  saving = signal(false);
  error = signal('');

  // Pares de tonos vecinos; el ámbar va solo (mezclado con petróleo o verde da grises).
  readonly colors = [
    'from-coral to-cyan',
    'from-cyan to-lime',
    'from-lime to-cyan',
    'from-purple to-cyan',
    'from-coral to-purple',
    'from-yellow to-amber-500',
  ];
  readonly emojiOptions = ['🎨', '📱', '📊', '⚙️', '📣', '📚', '🚀', '💡'];

  submit(): void {
    const name = this.name().trim();
    if (!name) {
      this.error.set('El nombre es obligatorio');
      return;
    }
    this.saving.set(true);
    this.error.set('');
    this.projectService
      .create({
        name,
        description: this.description().trim() || null,
        color: this.color(),
        emoji: this.emoji() || null,
        deadline: this.deadline() ? new Date(this.deadline()).toISOString() : null,
      })
      .subscribe({
        next: (project) => {
          this.saving.set(false);
          this.created.emit(project);
          this.reset();
          this.close();
        },
        error: (e) => {
          this.saving.set(false);
          this.error.set(e.error?.message ?? 'No se pudo crear el proyecto');
        },
      });
  }

  private reset(): void {
    this.name.set('');
    this.description.set('');
    this.emoji.set('');
    this.color.set('from-coral to-cyan');
    this.deadline.set('');
  }

  close(): void {
    this.openChange.emit(false);
  }
}

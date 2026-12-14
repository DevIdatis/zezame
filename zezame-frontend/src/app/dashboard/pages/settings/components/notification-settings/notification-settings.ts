import { Component, OnInit, inject, signal } from '@angular/core';
import { LucideAngularModule, Bell, Lock, Timer, ClipboardCheck, FolderKanban, Users } from 'lucide-angular';
import type { LucideIconData } from 'lucide-angular';
import { UserService } from 'services/user.service';
import type { NotificationPreferences } from '../../../../../core/models';

type Key = keyof NotificationPreferences;

/**
 * BL-35: qué avisos llegan también por email. Se guarda en la cuenta (sirve en cualquier
 * dispositivo); la campana muestra siempre todos. Seguridad va siempre por email.
 */
@Component({
  selector: 'app-notification-settings',
  host: { class: 'block' },
  imports: [LucideAngularModule],
  templateUrl: './notification-settings.html',
})
export class NotificationSettings implements OnInit {
  private users = inject(UserService);

  readonly icons = { Bell, Lock };
  readonly options: { key: Key; label: string; hint: string; icon: LucideIconData }[] = [
    { key: 'timer', label: 'Temporizador olvidado', hint: 'Si llevas muchas horas con el temporizador en marcha.', icon: Timer },
    {
      key: 'corrections',
      label: 'Correcciones de tiempo',
      hint: 'Correcciones por aprobar, aprobadas o rechazadas, y cambios que un responsable hace en tus registros.',
      icon: ClipboardCheck,
    },
    { key: 'tasks', label: 'Tareas y proyectos', hint: 'Tareas que te asignan y proyectos a los que te añaden o te quitan.', icon: FolderKanban },
    { key: 'team', label: 'Equipo', hint: 'Invitaciones aceptadas, cambios de rol y de propietario.', icon: Users },
  ];

  readonly prefs = signal<NotificationPreferences | null>(null);
  readonly saving = signal<Key | null>(null);
  readonly status = signal('');
  readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.users.getNotificationPreferences().subscribe({
      next: (p) => this.prefs.set(p),
      error: () => this.error.set('No se han podido cargar tus preferencias.'),
    });
  }

  toggle(key: Key, input: HTMLInputElement): void {
    const on = input.checked;
    const before = this.prefs();
    if (!before) return;
    const next = { ...before, [key]: on };
    this.prefs.set(next); // se ve al instante; si falla, vuelve atrás
    this.saving.set(key);
    this.error.set(null);
    this.status.set('');
    this.users.updateNotificationPreferences(next).subscribe({
      next: (saved) => {
        this.prefs.set(saved);
        this.saving.set(null);
        const label = this.options.find((o) => o.key === key)!.label;
        this.status.set(`${label}: ${on ? 'te lo enviaremos por email' : 'solo en la campana'}.`);
      },
      error: () => {
        this.prefs.set(before);
        input.checked = before[key]; // el valor enlazado no cambió: se corrige a mano
        this.saving.set(null);
        this.error.set('No se ha podido guardar. Inténtalo de nuevo.');
      },
    });
  }
}

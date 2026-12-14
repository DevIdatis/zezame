import { Component, OnInit, inject, signal } from '@angular/core';
import { LucideAngularModule, Cake } from 'lucide-angular';
import { UserService } from 'services/user.service';
import type { UpcomingBirthday } from '../../../../../core/models';
import { UserAvatar } from '../../../../../shared/user-avatar/user-avatar';
import { birthdayLabel } from '../../../settings/components/birthday-settings/birthday-settings';

/** BL-38: «Cumpleaños esta semana» en el inicio. No se muestra si no hay ninguno. */
@Component({
  selector: 'app-upcoming-birthdays',
  host: { class: 'block' },
  imports: [LucideAngularModule, UserAvatar],
  templateUrl: './upcoming-birthdays.html',
})
export class UpcomingBirthdays implements OnInit {
  private users = inject(UserService);
  readonly icons = { Cake };
  readonly items = signal<UpcomingBirthday[]>([]);

  ngOnInit(): void {
    this.users.getUpcomingBirthdays().subscribe({ next: (b) => this.items.set(b), error: () => this.items.set([]) });
  }

  when(b: UpcomingBirthday): string {
    if (b.daysUntil === 0) return 'Hoy 🎉';
    if (b.daysUntil === 1) return 'Mañana';
    return `El ${birthdayLabel(b.month, b.day)}`;
  }
}

import { Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { LucideAngularModule, Clock, LogOut, Building2, ScrollText, ShieldCheck } from 'lucide-angular';
import { AuthService } from '../core/services/auth.service';

/** Layout del panel de administración de plataforma. */
@Component({
  selector: 'app-platform',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, LucideAngularModule],
  templateUrl: './platform.html',
})
export class Platform {
  private readonly auth = inject(AuthService);
  readonly user = toSignal(this.auth.currentUser$);
  readonly icons = { Clock, LogOut, Building2, ScrollText, ShieldCheck };

  readonly nav = [
    { path: '/platform', label: 'Organizaciones', icon: Building2, exact: true },
    { path: '/platform/audit', label: 'Auditoría', icon: ScrollText, exact: false },
  ];

  logout(): void {
    this.auth.logout();
  }
}

import { browserTimeZone } from '../../../core/time-zone.interceptor';
import { Component, OnInit, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  PasswordInput,
  PasswordMatch,
  passwordsMatch,
  strongPassword,
} from '../../../shared/password-input/password-input';
import {
  LucideAngularModule,
  Settings as SettingsIcon,
  User,
  Bell,
  Palette,
  Shield,
  CreditCard,
  Globe,
  Moon,
  Sun,
  Monitor,
  Check,
  ChevronRight,
  Mail,
  Lock,
  Smartphone,
  Briefcase,
  Download,
  UserX,
  LucideIconData,
} from 'lucide-angular';
import { UserService } from 'services/user.service';
import { AuthService } from 'services/auth.service';
import { ThemeService, Theme } from 'services/theme.service';
import { ErrorModalService } from 'services/error-modal.service';
import { AuthorizationService } from 'services/authorization.service';
import { WorkWeekService } from '../../../core/services/work-week.service';
import { WorkWeekEditor } from '../../../shared/work-week-editor/work-week-editor';

type TabId = 'profile' | 'workweek' | 'notifications' | 'appearance' | 'security' | 'billing';

interface Tab {
  id: TabId;
  label: string;
  icon: LucideIconData;
  canSee?: boolean;
}

interface NotificationPrefs {
  email: boolean;
  push: boolean;
  weekly: boolean;
  mentions: boolean;
}

@Component({
  selector: 'app-settings',
  imports: [LucideAngularModule, RouterLink, WorkWeekEditor, ReactiveFormsModule, PasswordInput, PasswordMatch],
  templateUrl: './settings.html',
  styleUrl: './settings.scss',
})
export class Settings implements OnInit {
  private authorization = inject(AuthorizationService);
  private userService = inject(UserService);
  private auth = inject(AuthService);
  private themeService = inject(ThemeService);
  private errorModal = inject(ErrorModalService);
  private platformId = inject(PLATFORM_ID);
  private workWeekService = inject(WorkWeekService);
  private isBrowser = isPlatformBrowser(this.platformId);

  icons = {
    SettingsIcon,
    Briefcase,
    User,
    Bell,
    Palette,
    Shield,
    CreditCard,
    Globe,
    Moon,
    Sun,
    Monitor,
    Check,
    ChevronRight,
    Mail,
    Lock,
    Smartphone,
    Download,
    UserX,
  };

  activeTab = signal<TabId>('profile');
  readonly isOwner = computed(() => this.authorization.isOwner());
  readonly isAdmin = computed(() => this.authorization.isAdmin());
  readonly tabs: Tab[] = [
    { id: 'profile', label: 'Perfil', icon: User, canSee: true },
    { id: 'workweek', label: 'Jornada', icon: Briefcase, canSee: true },
    { id: 'notifications', label: 'Notificaciones', icon: Bell, canSee: true },
    { id: 'appearance', label: 'Apariencia', icon: Palette, canSee: true },
    { id: 'security', label: 'Seguridad', icon: Shield, canSee: true },
    { id: 'billing', label: 'Facturación', icon: CreditCard, canSee: this.isOwner() || this.isAdmin() },
  ];

  // ===== Perfil =====
  name = signal('');
  email = signal('');
  /** '' = automática (la del navegador). */
  timezone = signal('');
  readonly browserZone = browserTimeZone();
  readonly timeZones: string[] = (() => {
    try {
      return (Intl as unknown as { supportedValuesOf(k: string): string[] }).supportedValuesOf('timeZone');
    } catch {
      return [];
    }
  })();
  language = signal('');
  savingProfile = signal(false);
  profileSaved = signal(false);

  avatarUrl = signal(
    'https://api.dicebear.com/7.x/avataaars/svg?seed=zezame&backgroundColor=ffdfbf',
  );

  // ===== Apariencia =====
  readonly themeOptions: { id: Theme; label: string; icon: LucideIconData }[] = [
    { id: 'light', label: 'Claro', icon: Sun },
    { id: 'dark', label: 'Oscuro', icon: Moon },
    { id: 'system', label: 'Sistema', icon: Monitor },
  ];
  theme = this.themeService.theme;
  readonly accents: { name: string; class: string; ring: string }[] = [
    { name: 'coral', class: 'bg-coral', ring: 'ring-coral' },
    { name: 'cyan', class: 'bg-cyan', ring: 'ring-cyan' },
    { name: 'yellow', class: 'bg-yellow', ring: 'ring-yellow' },
    { name: 'lime', class: 'bg-lime', ring: 'ring-lime' },
    { name: 'purple', class: 'bg-purple', ring: 'ring-purple' },
    { name: 'pink', class: 'bg-pink-400', ring: 'ring-pink-400' },
  ];
  accent = signal('coral');
  accentLabel(name: string): string {
    const labels: Record<string, string> = {
      coral: 'coral', cyan: 'cian', yellow: 'amarillo', lime: 'lima', purple: 'morado', pink: 'rosa',
    };
    return labels[name] ?? name;
  }

  // ===== Notificaciones =====
  notifications = signal<NotificationPrefs>({
    email: true,
    push: true,
    weekly: true,
    mentions: false,
  });
  readonly notificationItems: {
    id: keyof NotificationPrefs;
    label: string;
    description: string;
    icon: LucideIconData;
  }[] = [
    {
      id: 'email',
      label: 'Notificaciones por email',
      description: 'Recibe un resumen diario de tu actividad',
      icon: Mail,
    },
    {
      id: 'push',
      label: 'Notificaciones push',
      description: 'Recibe alertas en tiempo real en tu navegador',
      icon: Bell,
    },
    {
      id: 'weekly',
      label: 'Resumen semanal',
      description: 'Recibe un informe cada lunes con tus estadísticas',
      icon: Globe,
    },
    {
      id: 'mentions',
      label: 'Solo menciones',
      description: 'Solo notificar cuando alguien te mencione',
      icon: Smartphone,
    },
  ];

  // ===== Seguridad =====
  showPasswordForm = signal(false);
  private fb = inject(FormBuilder);
  /** Cambio de contraseña: misma política y confirmación que en el registro. */
  readonly passwordForm = this.fb.nonNullable.group(
    {
      currentPassword: ['', Validators.required],
      newPassword: ['', [Validators.required, strongPassword]],
      confirmPassword: ['', Validators.required],
    },
    { validators: passwordsMatch('newPassword', 'confirmPassword') },
  );
  changingPassword = signal(false);

  ngOnInit(): void {
    this.userService.getMe().subscribe({
      next: (p) => {
        this.name.set(p.fullName);
        this.email.set(p.email);
        this.timezone.set(p.timezone ?? '');
        this.language.set(p.language ?? 'Español');
        this.avatarUrl.set(
          `https://api.dicebear.com/7.x/avataaars/svg?seed=${encodeURIComponent(p.id)}&backgroundColor=ffdfbf`,
        );
      },
      error: (err) => console.error('Error cargando perfil:', err),
    });

    if (this.isBrowser) {
      try {
        const notif = localStorage.getItem('notif_prefs');
        if (notif) this.notifications.set(JSON.parse(notif));
        this.accent.set(localStorage.getItem('accent') ?? 'coral');
      } catch {
        /* ignore */
      }
    }
  }

  setTab(id: TabId): void {
    this.activeTab.set(id);
    if (id === 'workweek' && !this.myWorkWeek()) this.loadWorkWeek();
  }

  // ===== Jornada (BL-17) =====
  /** La jornada que se me aplica (propia o de la organización). */
  readonly myWorkWeek = signal<number[] | null>(null);
  readonly myWorkWeekCustom = signal(false);
  /** Jornada de la organización (editable por Owner/Admin). */
  readonly orgWorkWeek = signal<number[]>([480, 480, 480, 480, 480, 0, 0]);
  readonly savingWorkWeek = signal(false);
  readonly workWeekSaved = signal(false);

  private loadWorkWeek(): void {
    this.workWeekService.mine().subscribe({
      next: (w) => {
        this.myWorkWeek.set(w.days);
        this.myWorkWeekCustom.set(w.custom);
        this.orgWorkWeek.set(w.organizationDays);
      },
      error: () => this.myWorkWeek.set(null),
    });
  }

  setOrgWorkWeek(days: number[]): void {
    this.orgWorkWeek.set(days);
    this.workWeekSaved.set(false);
  }

  saveOrgWorkWeek(): void {
    this.savingWorkWeek.set(true);
    this.workWeekService.setOrganization(this.orgWorkWeek()).subscribe({
      next: (w) => {
        this.orgWorkWeek.set(w.days);
        if (!this.myWorkWeekCustom()) this.myWorkWeek.set(w.days);
        this.savingWorkWeek.set(false);
        this.workWeekSaved.set(true);
      },
      error: (e) => {
        this.savingWorkWeek.set(false);
        this.errorModal.open({
          title: 'No se pudo guardar la jornada',
          message: e.error?.message ?? 'Inténtalo de nuevo',
        });
      },
    });
  }

  // ===== Perfil =====
  saveProfile(): void {
    this.savingProfile.set(true);
    this.profileSaved.set(false);
    this.userService
      .updateMe({
        fullName: this.name(),
        email: this.email(),
        timezone: this.timezone(),
        language: this.language(),
      })
      .subscribe({
        next: (p) => {
          this.auth.patchUser({ fullName: p.fullName, email: p.email });
          this.savingProfile.set(false);
          this.profileSaved.set(true);
        },
        error: (e) => {
          this.savingProfile.set(false);
          this.errorModal.open({
            title: 'No se pudo guardar el perfil',
            message: e.error?.message ?? 'Inténtalo de nuevo',
          });
        },
      });
  }

  // ===== Apariencia =====
  setTheme(theme: Theme): void {
    this.themeService.set(theme);
  }

  setAccent(color: string): void {
    this.accent.set(color);
    if (this.isBrowser) {
      try {
        localStorage.setItem('accent', color);
      } catch {
        /* ignore */
      }
    }
  }

  // ===== Notificaciones =====
  toggleNotification(id: keyof NotificationPrefs): void {
    this.notifications.update((n) => ({ ...n, [id]: !n[id] }));
    if (this.isBrowser) {
      try {
        localStorage.setItem('notif_prefs', JSON.stringify(this.notifications()));
      } catch {
        /* ignore */
      }
    }
  }

  // ===== Seguridad =====
  // ---------- Tus datos (RGPD) ----------
  readonly exporting = signal(false);
  readonly showLeave = signal(false);
  readonly leavePassword = signal('');
  readonly leaving = signal(false);
  readonly leaveError = signal<string | null>(null);

  downloadMyData(): void {
    if (!isPlatformBrowser(this.platformId)) return;
    this.exporting.set(true);
    this.userService.exportMyData().subscribe({
      next: (blob) => {
        this.exporting.set(false);
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `zezame-mis-datos-${new Date().toISOString().slice(0, 10)}.json`;
        a.click();
        URL.revokeObjectURL(url);
      },
      error: () => {
        this.exporting.set(false);
        this.errorModal.open({ title: 'No se pudieron descargar tus datos', message: 'Inténtalo de nuevo en unos minutos.' });
      },
    });
  }

  leaveAccount(): void {
    const password = this.leavePassword();
    if (!password) return;
    this.leaving.set(true);
    this.leaveError.set(null);
    this.userService.deleteMyAccount(password).subscribe({
      next: () => {
        this.leaving.set(false);
        this.showLeave.set(false);
        this.auth.forceLogout();
        this.errorModal.open({
          title: 'Te has dado de baja',
          tone: 'success',
          message:
            'Tu cuenta se ha cerrado y tus datos de contacto se han borrado. Tu registro de jornada lo conserva tu empresa el tiempo que exige la ley.',
        });
      },
      error: (e) => {
        this.leaving.set(false);
        this.leaveError.set(e.error?.message ?? 'No se pudo completar la baja.');
      },
    });
  }

  submitPassword(): void {
    if (this.passwordForm.invalid) {
      this.passwordForm.markAllAsTouched();
      return;
    }
    const { currentPassword, newPassword } = this.passwordForm.getRawValue();
    this.changingPassword.set(true);
    this.userService
      .changePassword({ currentPassword, newPassword })
      .subscribe({
        next: () => {
          this.changingPassword.set(false);
          this.showPasswordForm.set(false);
          this.passwordForm.reset();
          this.errorModal.open({
            title: 'Contraseña actualizada',
            message: 'Tu contraseña se ha cambiado correctamente.',
            tone: 'success',
          });
        },
        error: (e) => {
          this.changingPassword.set(false);
          this.errorModal.open({
            title: 'No se pudo cambiar la contraseña',
            message: e.error?.message ?? 'Revisa la contraseña actual',
          });
        },
      });
  }
}

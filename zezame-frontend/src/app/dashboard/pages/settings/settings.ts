import { browserTimeZone } from '../../../core/time-zone.interceptor';
import { Component, OnInit, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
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
  Palette,
  Shield,
  CreditCard,
  Moon,
  Sun,
  Monitor,
  Check,
  ChevronRight,
  Lock,
  Briefcase,
  Download,
  UserX,
  Camera,
  Trash2,
  Bell,
  MonitorSmartphone,
  LucideIconData,
} from 'lucide-angular';
import { avatarProblem, squareAvatar } from '../../../core/avatar-image';
import { UserService } from 'services/user.service';
import { AuthService } from 'services/auth.service';
import { ThemeService, Theme } from 'services/theme.service';
import { ErrorModalService } from 'services/error-modal.service';
import { AuthorizationService } from 'services/authorization.service';
import { TwoFactorSettings } from './components/two-factor-settings/two-factor-settings';
import { NotificationSettings } from './components/notification-settings/notification-settings';
import { BirthdaySettings } from './components/birthday-settings/birthday-settings';
import { InstallApp } from './components/install-app/install-app';
import { CorrectionsService } from '../../../core/services/corrections.service';
import { WorkWeekService } from '../../../core/services/work-week.service';
import { WorkWeekEditor } from '../../../shared/work-week-editor/work-week-editor';
import { SelectField, type SelectOption } from '../../../shared/form-controls';
import { UserAvatar } from '../../../shared/user-avatar/user-avatar';

type TabId = 'profile' | 'workweek' | 'notifications' | 'appearance' | 'security' | 'billing';

interface Tab {
  id: TabId;
  label: string;
  icon: LucideIconData;
  canSee?: boolean;
}

@Component({
  selector: 'app-settings',
  imports: [LucideAngularModule, RouterLink, WorkWeekEditor, ReactiveFormsModule, PasswordInput, PasswordMatch, SelectField, TwoFactorSettings, UserAvatar, NotificationSettings, BirthdaySettings, InstallApp],
  templateUrl: './settings.html',
  styleUrl: './settings.scss',
})
export class Settings implements OnInit {
  private authorization = inject(AuthorizationService);
  private userService = inject(UserService);
  private auth = inject(AuthService);
  private route = inject(ActivatedRoute);
  private themeService = inject(ThemeService);
  private errorModal = inject(ErrorModalService);
  private platformId = inject(PLATFORM_ID);
  private workWeekService = inject(WorkWeekService);
  private correctionsService = inject(CorrectionsService);
  private isBrowser = isPlatformBrowser(this.platformId);

  icons = {
    SettingsIcon,
    Briefcase,
    User,
    Palette,
    Shield,
    CreditCard,
    Moon,
    Sun,
    Monitor,
    Check,
    ChevronRight,
    Lock,
    Download,
    UserX,
    Camera,
    Trash2,
    MonitorSmartphone,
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
  /** Opciones de zona horaria; si la guardada no está en la lista del navegador, se añade. */
  readonly timeZoneOptions = computed<SelectOption[]>(() => {
    const current = this.timezone();
    const zones = current && !this.timeZones.includes(current) ? [current, ...this.timeZones] : this.timeZones;
    return [
      { value: '', label: 'Automática' + (this.browserZone ? ` (${this.browserZone})` : '') },
      ...zones.map((z) => ({ value: z, label: z })),
    ];
  });
  savingProfile = signal(false);
  profileSaved = signal(false);

  // ===== Foto de perfil (BL-34) =====
  avatarKey = signal<string | null>(null);
  avatarBusy = signal(false);
  avatarError = signal<string | null>(null);
  avatarStatus = signal('');

  async onAvatarFile(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = ''; // permite volver a elegir la misma foto
    if (!file) return;
    this.avatarError.set(null);
    this.avatarStatus.set('');
    const problem = avatarProblem(file);
    if (problem) {
      this.avatarError.set(problem);
      return;
    }
    this.avatarBusy.set(true);
    let image: Blob;
    try {
      image = await squareAvatar(file);
    } catch {
      this.avatarBusy.set(false);
      this.avatarError.set('No se ha podido leer la foto. Prueba con otra.');
      return;
    }
    const ext = image.type === 'image/webp' ? 'webp' : image.type === 'image/jpeg' ? 'jpg' : 'png';
    this.userService.uploadAvatar(image, `foto.${ext}`).subscribe({
      next: ({ avatarKey }) => this.setAvatar(avatarKey, 'Foto de perfil actualizada.'),
      error: (err) => {
        this.avatarBusy.set(false);
        this.avatarError.set(err?.error?.message ?? 'No se ha podido subir la foto.');
      },
    });
  }

  removeAvatar(): void {
    this.avatarError.set(null);
    this.avatarBusy.set(true);
    this.userService.removeAvatar().subscribe({
      next: () => this.setAvatar(null, 'Foto quitada: se verán tus iniciales.'),
      error: (err) => {
        this.avatarBusy.set(false);
        this.avatarError.set(err?.error?.message ?? 'No se ha podido quitar la foto.');
      },
    });
  }

  private setAvatar(key: string | null, status: string): void {
    this.avatarBusy.set(false);
    this.avatarKey.set(key);
    this.avatarStatus.set(status);
    this.auth.patchUser({ avatarKey: key });
  }

  // ===== Apariencia =====
  readonly themeOptions: { id: Theme; label: string; icon: LucideIconData }[] = [
    { id: 'light', label: 'Claro', icon: Sun },
    { id: 'dark', label: 'Oscuro', icon: Moon },
    { id: 'system', label: 'Sistema', icon: Monitor },
  ];
  theme = this.themeService.theme;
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

  // ===== Sesiones en otros dispositivos (BL-36) =====
  closingSessions = signal(false);
  sessionsStatus = signal('');
  sessionsError = signal<string | null>(null);

  logoutOthers(): void {
    this.closingSessions.set(true);
    this.sessionsError.set(null);
    this.sessionsStatus.set('');
    this.auth.logoutOtherSessions().subscribe({
      next: () => {
        this.closingSessions.set(false);
        this.sessionsStatus.set('Listo: se ha cerrado la sesión en todos tus demás dispositivos.');
      },
      error: () => {
        this.closingSessions.set(false);
        this.sessionsError.set('No se han podido cerrar las demás sesiones. Inténtalo de nuevo.');
      },
    });
  }

  ngOnInit(): void {
    // Enlaces directos a una pestaña (p. ej. desde un email: ?tab=notifications).
    const tab = this.route.snapshot.queryParamMap.get('tab');
    if (tab && this.tabs.some((t) => t.id === tab && t.canSee)) this.setTab(tab as TabId);

    this.userService.getMe().subscribe({
      next: (p) => {
        this.name.set(p.fullName);
        this.email.set(p.email);
        this.timezone.set(p.timezone ?? '');
        this.avatarKey.set(p.avatarKey ?? null);
      },
      error: (err) => console.error('Error cargando perfil:', err),
    });

    if (this.isBrowser) {
      // Preferencias de versiones anteriores que no tenían efecto (BL-24): no guardar lo que no se usa.
      try {
        localStorage.removeItem('notif_prefs');
        localStorage.removeItem('accent');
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
    if (this.isOwner() || this.isAdmin()) {
      this.correctionsService.settings().subscribe({
        next: (s) => this.requireCorrectionApproval.set(s.requireApproval),
        error: () => {},
      });
    }
  }

  // ===== BL-30: aprobación de correcciones =====
  readonly requireCorrectionApproval = signal(false);
  readonly savingApproval = signal(false);

  toggleCorrectionApproval(value: boolean): void {
    this.savingApproval.set(true);
    this.correctionsService.setRequireApproval(value).subscribe({
      next: (s) => {
        this.requireCorrectionApproval.set(s.requireApproval);
        this.savingApproval.set(false);
      },
      error: (e) => {
        this.savingApproval.set(false);
        this.requireCorrectionApproval.set(!value);
        this.errorModal.open({
          title: 'No se pudo guardar el ajuste',
          message: e.error?.message ?? 'Inténtalo de nuevo',
        });
      },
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
            message: 'Tu contraseña se ha cambiado y se ha cerrado la sesión en tus demás dispositivos.',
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

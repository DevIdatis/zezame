import { Routes } from '@angular/router';
import { authGuard } from './core/auth.guard';
import { minRoleGuard } from './core/role.guard';
import { organizationMemberGuard, platformAdminGuard } from './core/platform.guard';
import { OrganizationRole } from './core/enum/organization-role.enum';
import { Main } from './main/main';
import { NotFound } from './shared/not-found/not-found';

export const routes: Routes = [
  { path: '', redirectTo: '/main', pathMatch: 'full' },

  { path: 'main', component: Main },
  { path: 'legal', redirectTo: '/legal/aviso-legal', pathMatch: 'full' },
  ...(['aviso-legal', 'privacidad', 'terminos', 'cookies'] as const).map((doc) => ({
    path: `legal/${doc}`,
    data: { doc },
    loadComponent: () => import('./legal/legal-page').then((m) => m.LegalPage),
  })),

  {
    path: 'verify-email',
    loadComponent: () => import('./auth/verify-email/verify-email').then((m) => m.VerifyEmail),
  },
  {
    path: 'forgot-password',
    loadComponent: () =>
      import('./auth/forgot-password/forgot-password').then((m) => m.ForgotPassword),
  },
  {
    path: 'reset-password',
    loadComponent: () =>
      import('./auth/reset-password/reset-password').then((m) => m.ResetPassword),
  },

  {
    path: 'accept-invitation',
    loadComponent: () =>
      import('./auth/accept-invitation/accept-invitation').then((m) => m.AcceptInvitation),
  },

  {
    path: 'dashboard',
    canActivate: [authGuard, organizationMemberGuard],
    loadComponent: () => import('./dashboard/dashboard').then((m) => m.Dashboard),
    children: [
      {
        path: '',
        loadComponent: () => import('./dashboard/pages/timer/timer').then((m) => m.Timer),
      },
      {
        path: 'projects',
        loadComponent: () => import('./dashboard/pages/projects/projects').then((m) => m.Projects),
      },
      {
        path: 'calendar',
        loadComponent: () => import('./dashboard/pages/calendar/calendar').then((m) => m.Calendar),
      },
      {
        path: 'reports',
        loadComponent: () => import('./dashboard/pages/reports/reports').then((m) => m.Reports),
      },
      {
        path: 'reports/detail',
        loadComponent: () =>
          import('./dashboard/pages/time-report/time-report').then((m) => m.TimeReport),
      },
      {
        path: 'team',
        canActivate: [minRoleGuard(OrganizationRole.Manager)],
        loadComponent: () => import('./dashboard/pages/team/team').then((m) => m.Team),
      },
      {
        path: 'billing',
        canActivate: [minRoleGuard(OrganizationRole.Admin)],
        loadComponent: () => import('./dashboard/pages/billing/billing').then((m) => m.Billing),
      },
      // Ruta antigua: el panel de invitaciones vive ahora dentro de Equipo.
      { path: 'invitations', redirectTo: 'team', pathMatch: 'full' },
      {
        path: 'settings',
        loadComponent: () => import('./dashboard/pages/settings/settings').then((m) => m.Settings),
      },
      {
        path: 'notifications',
        loadComponent: () =>
          import('./dashboard/pages/notifications/notifications').then((m) => m.Notifications),
      },
    ],
  },

  // Administración de plataforma (Fase 9). La API exige el permiso en cada petición.
  {
    path: 'platform',
    canActivate: [authGuard, platformAdminGuard],
    loadComponent: () => import('./platform/platform').then((m) => m.Platform),
    children: [
      {
        path: '',
        loadComponent: () => import('./platform/pages/overview/overview').then((m) => m.PlatformOverview),
      },
      {
        path: 'organizations/:id',
        loadComponent: () =>
          import('./platform/pages/organization/organization').then((m) => m.PlatformOrganizationPage),
      },
      {
        path: 'audit',
        loadComponent: () => import('./platform/pages/audit/audit').then((m) => m.PlatformAudit),
      },
    ],
  },

  { path: '**', component: NotFound },
];

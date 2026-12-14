import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { forkJoin, Observable, of } from 'rxjs';
import {
  LucideAngularModule,
  Users,
  UserPlus,
  Mail,
  RefreshCw,
  Ban,
  ShieldCheck,
  ShieldOff,
  UserX,
  RotateCcw,
  Crown,
  Search,
  Briefcase,
} from 'lucide-angular';
import { MemberService } from 'services/member.service';
import { InvitationService } from 'services/invitation.service';
import { AuthorizationService } from 'services/authorization.service';
import { AuthService } from 'services/auth.service';
import {
  AssignableRole,
  Invitation,
  InvitationSendResult,
  InvitationStatus,
  Member,
  SeatUsage,
} from '../../../core/models';
import { apiErrorMessage } from '../../../core/api-error';
import { ConfirmDialog } from '../../../shared/confirm-dialog/confirm-dialog';
import { InviteDialog } from './components/invite-dialog/invite-dialog';
import { WorkWeekService } from '../../../core/services/work-week.service';
import { WorkWeekEditor, minutesLabel } from '../../../shared/work-week-editor/work-week-editor';
import { INVITATION_STATUS_INFO, ROLE_INFO } from './team-labels';
import { SelectField, type SelectOption } from '../../../shared/form-controls';
import { TeamNow } from './components/team-now/team-now';
import { TeamCorrections } from './components/team-corrections/team-corrections';
import { CorrectionsService } from '../../../core/services/corrections.service';
import { UserAvatar } from '../../../shared/user-avatar/user-avatar';

type Tab = 'members' | 'invitations' | 'corrections';
type InvitationFilter = 'all' | InvitationStatus;

interface PendingConfirm {
  title: string;
  message: string;
  confirmLabel: string;
  tone: 'danger' | 'primary';
  action: () => Observable<unknown>;
  success: string;
  /** Renueva el JWT tras cambiar el rol propio (p. ej. al transferir la propiedad). */
  refreshSession?: boolean;
}

/**
 * Equipo: personas de la organización, invitaciones y plazas. Lo que se muestra
 * depende del rol (AuthorizationService), pero toda regla se valida en la API.
 */
@Component({
  selector: 'app-team',
  imports: [LucideAngularModule, DatePipe, RouterLink, ConfirmDialog, InviteDialog, WorkWeekEditor, SelectField, TeamNow, TeamCorrections, UserAvatar],
  templateUrl: './team.html',
})
export class Team implements OnInit {
  private readonly members$ = inject(MemberService);
  private readonly invitations$ = inject(InvitationService);
  private readonly authorization = inject(AuthorizationService);
  private readonly auth = inject(AuthService);
  private readonly workWeeks = inject(WorkWeekService);
  private readonly corrections = inject(CorrectionsService);
  private readonly route = inject(ActivatedRoute);

  readonly icons = { Users, UserPlus, Mail, RefreshCw, Ban, RotateCcw, Crown, Search, Briefcase, UserX, ShieldCheck, ShieldOff };
  readonly roleInfo = ROLE_INFO;
  readonly statusInfo = INVITATION_STATUS_INFO;

  readonly tab = signal<Tab>('members');
  /** BL-30: correcciones pendientes que puede revisar esta persona. */
  readonly correctionsCount = signal(0);
  readonly loading = signal(true);
  readonly loadError = signal('');
  readonly banner = signal<{ kind: 'success' | 'warning' | 'error'; text: string } | null>(null);

  readonly members = signal<Member[]>([]);
  readonly invitations = signal<Invitation[]>([]);
  readonly seats = signal<SeatUsage | null>(null);

  readonly search = signal('');
  readonly invitationFilter = signal<InvitationFilter>('all');
  readonly busyId = signal<string | null>(null);

  readonly inviteOpen = signal(false);
  readonly confirm = signal<PendingConfirm | null>(null);
  readonly confirmBusy = signal(false);

  readonly canAdminister = computed(() => this.authorization.canManageUsers());
  readonly isOwner = computed(() => this.authorization.isOwner());
  readonly assignableRoles = computed(() => this.authorization.assignableRoles());
  readonly roleOptions = computed<SelectOption[]>(() =>
    this.assignableRoles().map((r) => ({ value: r, label: ROLE_INFO[r].label })),
  );

  readonly filteredMembers = computed(() => {
    const q = this.search().trim().toLowerCase();
    return this.members().filter(
      (m) => !q || m.fullName.toLowerCase().includes(q) || m.email.toLowerCase().includes(q),
    );
  });

  readonly filteredInvitations = computed(() => {
    const f = this.invitationFilter();
    const q = this.search().trim().toLowerCase();
    return this.invitations().filter(
      (i) => (f === 'all' || i.status === f) && (!q || i.email.toLowerCase().includes(q)),
    );
  });

  readonly invitationCounts = computed(() => {
    const counts: Record<InvitationFilter, number> = {
      all: 0,
      Pending: 0,
      Expired: 0,
      Accepted: 0,
      Revoked: 0,
    };
    for (const i of this.invitations()) {
      counts.all++;
      counts[i.status]++;
    }
    return counts;
  });

  readonly seatPercent = computed(() => {
    const s = this.seats();
    if (!s || s.limit === null || s.limit <= 0) return 0;
    return Math.min(100, Math.round(((s.activeUsers + s.pendingInvitations) / s.limit) * 100));
  });

  readonly invitationFilters: { key: InvitationFilter; label: string }[] = [
    { key: 'all', label: 'Todas' },
    { key: 'Pending', label: 'Pendientes' },
    { key: 'Expired', label: 'Caducadas' },
    { key: 'Accepted', label: 'Aceptadas' },
    { key: 'Revoked', label: 'Revocadas' },
  ];

  ngOnInit(): void {
    // Enlace directo a una pestaña (p. ej. desde una notificación: ?tab=corrections).
    const tab = this.route.snapshot.queryParamMap.get('tab');
    if (tab === 'members' || tab === 'invitations' || tab === 'corrections') this.tab.set(tab);
    this.load();
    // El número de la pestaña se ve antes de abrirla.
    this.corrections.pending().subscribe({ next: (list) => this.correctionsCount.set(list.length), error: () => {} });
  }

  load(): void {
    this.loading.set(true);
    this.loadError.set('');
    forkJoin({
      members: this.members$.list(),
      seats: this.members$.seats(),
      invitations: this.canAdminister() ? this.invitations$.list() : of<Invitation[]>([]),
    }).subscribe({
      next: ({ members, seats, invitations }) => {
        this.members.set(members);
        this.seats.set(seats);
        this.invitations.set(invitations);
        this.loading.set(false);
      },
      error: (e) => {
        this.loadError.set(apiErrorMessage(e, 'No se pudo cargar el equipo.'));
        this.loading.set(false);
      },
    });
  }

  // ---------- Permisos de UI (la API es la autoridad) ----------

  // ===== Jornada de una persona (BL-17): Owner/Admin =====
  readonly workWeekFor = signal<Member | null>(null);
  /** true = jornada propia; false = hereda la de la organización. */
  readonly workWeekCustom = signal(false);
  readonly workWeekDays = signal<number[]>([]);
  readonly workWeekOrgDays = signal<number[]>([]);
  readonly workWeekBusy = signal(false);
  readonly workWeekError = signal<string | null>(null);
  readonly orgWeeklyLabel = computed(() => minutesLabel(this.workWeekOrgDays().reduce((s, m) => s + m, 0)));

  openWorkWeek(m: Member): void {
    this.workWeekFor.set(m);
    this.workWeekError.set(null);
    this.workWeekDays.set([]);
    this.workWeekBusy.set(true);
    this.workWeeks.forUser(m.id).subscribe({
      next: (w) => {
        this.workWeekCustom.set(w.custom);
        this.workWeekDays.set(w.days);
        this.workWeekOrgDays.set(w.organizationDays);
        this.workWeekBusy.set(false);
      },
      error: (e) => {
        this.workWeekError.set(apiErrorMessage(e, 'No se pudo cargar la jornada.'));
        this.workWeekBusy.set(false);
      },
    });
  }

  setWorkWeekCustom(custom: boolean): void {
    this.workWeekCustom.set(custom);
    // Al pasar a jornada propia se parte de la de la organización.
    if (custom && this.workWeekDays().length === 0) this.workWeekDays.set([...this.workWeekOrgDays()]);
    if (!custom) this.workWeekDays.set([...this.workWeekOrgDays()]);
  }

  saveWorkWeek(): void {
    const m = this.workWeekFor();
    if (!m) return;
    this.workWeekBusy.set(true);
    this.workWeeks.setForUser(m.id, this.workWeekCustom() ? this.workWeekDays() : null).subscribe({
      next: (w) => {
        this.workWeekBusy.set(false);
        this.workWeekFor.set(null);
        this.banner.set({
          kind: 'success',
          text: w.custom
            ? `Jornada de ${m.fullName}: ${minutesLabel(w.weeklyMinutes)} h a la semana.`
            : `${m.fullName} sigue la jornada de la organización (${minutesLabel(w.weeklyMinutes)} h a la semana).`,
        });
      },
      error: (e) => {
        this.workWeekError.set(apiErrorMessage(e, 'No se pudo guardar la jornada.'));
        this.workWeekBusy.set(false);
      },
    });
  }

  canManage(m: Member): boolean {
    return !m.isCurrentUser && m.role !== 'Owner' && this.authorization.canManageRole(m.role);
  }

  canManageInvitation(i: Invitation): boolean {
    return this.authorization.canManageRole(i.role);
  }


  // ---------- Miembros ----------

  changeRole(m: Member, role: string): void {
    if (role === m.role) return;
    this.busyId.set(m.id);
    this.members$.changeRole(m.id, role as AssignableRole).subscribe({
      next: (updated) => {
        this.replaceMember(updated);
        this.notify('success', `${m.fullName} ahora es ${this.roleInfo[updated.role].label}.`);
      },
      error: (e) => {
        this.busyId.set(null);
        this.notify('error', apiErrorMessage(e, 'No se pudo cambiar el rol.'));
        // Restaura el valor del selector con el estado real.
        this.members.update((list) => [...list]);
      },
    });
  }

  /** BL-32: para quien perdió el móvil y los códigos de recuperación. */
  askResetTwoFactor(m: Member): void {
    this.confirm.set({
      title: `¿Quitar la verificación en dos pasos de ${m.fullName}?`,
      message:
        'Podrá entrar solo con su contraseña hasta que la vuelva a activar en Ajustes › Seguridad. Hazlo solo si has comprobado que es esa persona quien lo pide.',
      confirmLabel: 'Quitar',
      tone: 'danger',
      action: () => this.members$.resetTwoFactor(m.id),
      success: `Se ha quitado la verificación en dos pasos de ${m.fullName}.`,
    });
  }

  askDeactivate(m: Member): void {
    this.confirm.set({
      title: `¿Desactivar a ${m.fullName}?`,
      message:
        'Perderá el acceso de inmediato y se cerrarán todas sus sesiones. Sus datos se conservan y podrás reactivarla si hay plazas libres.',
      confirmLabel: 'Desactivar',
      tone: 'danger',
      action: () => this.members$.deactivate(m.id),
      success: `${m.fullName} ha sido desactivada.`,
    });
  }

  // ---------- Baja definitiva (RGPD) ----------
  readonly removeTarget = signal<Member | null>(null);
  readonly removeAnonymizeNow = signal(false);
  readonly removeBusy = signal(false);

  askRemove(m: Member): void {
    this.removeAnonymizeNow.set(false);
    this.removeTarget.set(m);
  }

  confirmRemove(): void {
    const m = this.removeTarget();
    if (!m) return;
    this.removeBusy.set(true);
    this.members$.remove(m.id, this.removeAnonymizeNow()).subscribe({
      next: (res) => {
        this.removeBusy.set(false);
        this.removeTarget.set(null);
        this.notify(
          'success',
          res.anonymized
            ? `${m.fullName} ha sido dada de baja y sus datos personales se han anonimizado.`
            : `${m.fullName} ha sido dada de baja. Su nombre se conserva con su registro de jornada hasta ${new Date(res.retainUntil!).toLocaleDateString('es-ES')}.`,
        );
        this.load();
      },
      error: (e) => {
        this.removeBusy.set(false);
        this.removeTarget.set(null);
        this.notify('error', apiErrorMessage(e, 'No se pudo dar de baja.'));
      },
    });
  }

  reactivate(m: Member): void {
    this.busyId.set(m.id);
    this.members$.reactivate(m.id).subscribe({
      next: (updated) => {
        this.replaceMember(updated);
        this.refreshSeats();
        this.notify('success', `${m.fullName} vuelve a tener acceso.`);
      },
      error: (e) => {
        this.busyId.set(null);
        this.notify('error', apiErrorMessage(e, 'No se pudo reactivar.'));
      },
    });
  }

  askTransfer(m: Member): void {
    this.confirm.set({
      title: `¿Transferir la propiedad a ${m.fullName}?`,
      message:
        'Pasará a ser Propietario de la organización y tú quedarás como Administrador. Esta acción solo la puede deshacer el nuevo propietario.',
      confirmLabel: 'Transferir propiedad',
      tone: 'primary',
      action: () => this.members$.transferOwnership(m.id),
      success: `${m.fullName} es ahora el propietario de la organización.`,
      refreshSession: true,
    });
  }

  // ---------- Invitaciones ----------

  onInvited(res: InvitationSendResult): void {
    this.invitations.update((list) => [res.invitation, ...list]);
    this.refreshSeats();
    this.tab.set('invitations');
    this.notifySend(res, `Invitación enviada a ${res.invitation.email}.`);
  }

  resend(i: Invitation): void {
    this.busyId.set(i.id);
    this.invitations$.resend(i.id).subscribe({
      next: (res) => {
        this.busyId.set(null);
        this.invitations.update((list) => list.map((x) => (x.id === i.id ? res.invitation : x)));
        this.refreshSeats();
        this.notifySend(res, `Invitación reenviada a ${i.email}. El enlace anterior ya no es válido.`);
      },
      error: (e) => {
        this.busyId.set(null);
        this.notify('error', apiErrorMessage(e, 'No se pudo reenviar la invitación.'));
      },
    });
  }

  askRevoke(i: Invitation): void {
    this.confirm.set({
      title: '¿Revocar la invitación?',
      message: `El enlace enviado a ${i.email} dejará de funcionar y se liberará su plaza.`,
      confirmLabel: 'Revocar',
      tone: 'danger',
      action: () => this.invitations$.revoke(i.id),
      success: `Invitación a ${i.email} revocada.`,
    });
  }

  // ---------- Confirmación ----------

  runConfirm(): void {
    const pending = this.confirm();
    if (!pending) return;
    this.confirmBusy.set(true);
    pending.action().subscribe({
      next: () => {
        this.confirmBusy.set(false);
        this.confirm.set(null);
        this.notify('success', pending.success);
        if (pending.refreshSession) this.auth.refreshAccessToken().subscribe();
        this.load(); // recarga lista, estados y plazas (y rol propio tras transferir)
      },
      error: (e) => {
        this.confirmBusy.set(false);
        this.confirm.set(null);
        this.notify('error', apiErrorMessage(e, 'No se pudo completar la acción.'));
      },
    });
  }

  // ---------- Helpers ----------

  private replaceMember(updated: Member): void {
    this.busyId.set(null);
    this.members.update((list) => list.map((m) => (m.id === updated.id ? updated : m)));
  }

  private refreshSeats(): void {
    this.members$.seats().subscribe({ next: (s) => this.seats.set(s) });
  }

  private notifySend(res: InvitationSendResult, ok: string): void {
    if (res.emailSent) this.notify('success', ok);
    else
      this.notify(
        'warning',
        `La invitación a ${res.invitation.email} se ha guardado, pero el email no se pudo enviar. Prueba a reenviarla en unos minutos.`,
      );
  }

  private notify(kind: 'success' | 'warning' | 'error', text: string): void {
    this.banner.set({ kind, text });
  }
}

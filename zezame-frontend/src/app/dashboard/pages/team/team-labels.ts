import { InvitationStatus, MemberRole } from '../../../core/models';

export const ROLE_INFO: Record<MemberRole, { label: string; description: string; badge: string }> = {
  Owner: {
    label: 'Propietario',
    description: 'Control total, incluida la propiedad de la organización.',
    badge: 'bg-coral/15 text-coral',
  },
  Admin: {
    label: 'Administrador',
    description: 'Gestiona personas, invitaciones y todos los proyectos.',
    badge: 'bg-purple/15 text-purple',
  },
  Manager: {
    label: 'Responsable',
    description: 'Crea y gestiona proyectos, actividades y su equipo.',
    badge: 'bg-cyan/15 text-coral',
  },
  Employee: {
    label: 'Empleado',
    description: 'Ficha su tiempo y trabaja en los proyectos asignados.',
    badge: 'bg-muted text-muted-foreground',
  },
};

export const INVITATION_STATUS_INFO: Record<InvitationStatus, { label: string; badge: string }> = {
  Pending: { label: 'Pendiente', badge: 'bg-yellow/20 text-warning' },
  Accepted: { label: 'Aceptada', badge: 'bg-lime/20 text-success' },
  Expired: { label: 'Caducada', badge: 'bg-muted text-muted-foreground' },
  Revoked: { label: 'Revocada', badge: 'bg-destructive/10 text-destructive' },
};

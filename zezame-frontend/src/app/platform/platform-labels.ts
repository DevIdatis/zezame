import { SubscriptionStatus } from '../core/models';

export const subscriptionStatusLabel: Record<SubscriptionStatus, string> = {
  Active: 'Activa',
  Trialing: 'En prueba',
  PastDue: 'Pago pendiente',
  Canceled: 'Cancelada',
  Incomplete: 'Incompleta',
};

export const roleLabel: Record<string, string> = {
  Owner: 'Propietario',
  Admin: 'Administrador',
  Manager: 'Responsable',
  Employee: 'Empleado',
};

export const auditActionLabel: Record<string, string> = {
  'organization.suspend': 'Suspensión',
  'organization.reactivate': 'Reactivación',
  'subscription.change_plan': 'Cambio de plan',
};

export function formatMoney(value: number, currency: string): string {
  return new Intl.NumberFormat('es-ES', { style: 'currency', currency }).format(value);
}

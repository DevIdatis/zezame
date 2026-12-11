/** Nombre en español del rol de una organización (tal como lo envía la API). */
const ROLE_NAMES: Record<string, string> = {
  Owner: 'Propietario',
  Admin: 'Administrador',
  Manager: 'Responsable',
  Employee: 'Empleado',
};

export function roleName(role: string): string {
  return ROLE_NAMES[role] ?? role;
}

using Zezame.Domain.Entities;

namespace Zezame.Api.Security {
    /// <summary>
    /// Reglas de jerarquía de roles de organización, compartidas por la gestión de
    /// miembros y las invitaciones (única fuente de verdad en backend).
    ///
    /// Regla: solo Admin y Owner administran personas, y únicamente sobre roles
    /// ESTRICTAMENTE inferiores al suyo. Así un Admin gestiona Manager/Employee y el
    /// Owner gestiona además a los Admin. El rol Owner nunca se asigna por cambio de
    /// rol ni por invitación: solo mediante transferencia de propiedad.
    /// </summary>
    public static class RolePolicy {
        public static bool CanAdministerPeople(OrganizationRole actor)
            => actor is OrganizationRole.Admin or OrganizationRole.Owner;

        /// <summary>¿Puede el actor modificar (rol, activación) a alguien con este rol?</summary>
        public static bool CanManage(OrganizationRole actor, OrganizationRole target)
            => CanAdministerPeople(actor) && target < actor;

        /// <summary>¿Puede el actor conceder este rol (al invitar o al cambiar el rol)?</summary>
        public static bool CanAssign(OrganizationRole actor, OrganizationRole role)
            => CanAdministerPeople(actor) && role != OrganizationRole.Owner && role < actor;

        public static bool TryParseAssignable(string? value, out OrganizationRole role)
            => Enum.TryParse(value, ignoreCase: true, out role)
               && Enum.IsDefined(role)
               && role != OrganizationRole.Owner
               && !int.TryParse(value, out _); // solo nombres, no valores numéricos
    }
}

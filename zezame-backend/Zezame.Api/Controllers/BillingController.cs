using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Controllers {
    /// <summary>
    /// Planes y suscripción. El catálogo es público (página de precios). La suscripción
    /// la ven Admin y Owner; solo el Owner podrá gestionar el pago (Fase 8).
    /// </summary>
    [Route("api/billing")]
    public class BillingController(SubscriptionService subscriptions, SeatService seats, ITenantContext tenant)
        : ApiControllerBase {

        [HttpGet("plans")]
        [AllowAnonymous]
        public async Task<ActionResult<IEnumerable<PlanDto>>> Plans()
            => Ok(await subscriptions.ListPlansAsync());

        [HttpGet("subscription")]
        [Authorize(Policy = "RequireAdmin")]
        public async Task<ActionResult<SubscriptionDto>> Subscription() {
            var orgId = tenant.CurrentOrganizationId ?? throw new ForbiddenException("Sin organización");
            var usage = await seats.GetUsageAsync(orgId);
            // El rol de los claims lo fija TenantResolutionMiddleware desde la BD.
            var isOwner = User.IsInRole(nameof(OrganizationRole.Owner));
            return Ok(await subscriptions.GetForOrganizationAsync(orgId, usage, isOwner));
        }
    }
}

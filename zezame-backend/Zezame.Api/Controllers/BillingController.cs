using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Exceptions;
using Zezame.Api.Models.DTOs;
using Zezame.Api.Services;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Controllers {
    /// <summary>
    /// Planes, suscripción y pagos. El catálogo es público (página de precios). La
    /// suscripción la ven Admin y Owner; contratar y gestionar el pago es solo del Owner.
    /// </summary>
    [Route("api/billing")]
    public class BillingController(
        SubscriptionService subscriptions,
        SeatService seats,
        PaymentService payments,
        ITenantContext tenant) : ApiControllerBase {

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
            return Ok(await subscriptions.GetForOrganizationAsync(orgId, usage, isOwner, payments.PaymentsEnabled));
        }

        [HttpPost("checkout")]
        [Authorize(Policy = "RequireOwner")]
        public async Task<ActionResult<RedirectDto>> Checkout(CheckoutDto dto)
            => Ok(new RedirectDto(await payments.StartCheckoutAsync(CurrentUserId, dto.PlanCode, dto.Seats)));

        [HttpPost("portal")]
        [Authorize(Policy = "RequireOwner")]
        public async Task<ActionResult<RedirectDto>> Portal()
            => Ok(new RedirectDto(await payments.OpenPortalAsync()));

        /// <summary>Webhook del proveedor de pagos. Anónimo: lo autentica la firma.</summary>
        [HttpPost("webhook")]
        [AllowAnonymous]
        public async Task<IActionResult> Webhook() {
            using var reader = new StreamReader(Request.Body);
            var json = await reader.ReadToEndAsync();
            await payments.HandleWebhookAsync(json, Request.Headers["Stripe-Signature"]);
            return Ok();
        }
    }
}

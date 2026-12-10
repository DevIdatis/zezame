using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using System.IdentityModel.Tokens.Jwt;
using Zezame.Api.Services;

namespace Zezame.Api.Hubs {
    [Authorize]
    public class TimeHub : Hub {
        public override async Task OnConnectedAsync() {
            var user = Context.User;
            var userId = user?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            if (!string.IsNullOrEmpty(userId))
                await Groups.AddToGroupAsync(Context.ConnectionId, userId);

            // BL-29: los responsables de la organización reciben el aviso de cambios de estado
            // del equipo (sin datos: el cliente vuelve a pedir /api/team/status).
            if (user is not null && Guid.TryParse(user.FindFirst("org_id")?.Value, out var orgId) &&
                (user.IsInRole("Owner") || user.IsInRole("Admin") || user.IsInRole("Manager")))
                await Groups.AddToGroupAsync(Context.ConnectionId, TeamStatusEvents.LeadsGroup(orgId));

            await base.OnConnectedAsync();
        }
    }
}

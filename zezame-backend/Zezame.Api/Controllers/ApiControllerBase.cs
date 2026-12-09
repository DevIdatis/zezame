using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Zezame.Api.Exceptions;

namespace Zezame.Api.Controllers {
    /// <summary>Base de los controladores autenticados: id del usuario desde el JWT.</summary>
    [ApiController]
    public abstract class ApiControllerBase : ControllerBase {
        protected Guid CurrentUserId {
            get {
                var value = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                return Guid.TryParse(value, out var id) ? id : throw new UnauthorizedException();
            }
        }
    }
}

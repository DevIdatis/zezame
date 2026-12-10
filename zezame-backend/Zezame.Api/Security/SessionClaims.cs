using System.Security.Claims;

namespace Zezame.Api.Security {
    /// <summary>
    /// BL-36: id de sesión en el JWT. El manejador de JWT puede renombrar «sid» a
    /// ClaimTypes.Sid al leerlo, así que se buscan los dos.
    /// </summary>
    public static class SessionClaims {
        public const string Type = "sid";

        public static Guid? Of(ClaimsPrincipal? principal) {
            var value = principal?.FindFirst(Type)?.Value ?? principal?.FindFirst(ClaimTypes.Sid)?.Value;
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }
}

using Zezame.Domain.Entities;
using static Zezame.Api.Models.AuthDtos;

namespace Zezame.Api.Services.Interfaces {
    /// <summary>Emite el par de tokens (access + refresh) para un usuario ya validado.</summary>
    public interface ITokenIssuer {
        /// <param name="sessionId">Sesión que continúa (al refrescar); null = sesión nueva.</param>
        Task<TokenDto> IssueTokensAsync(User user, Guid? sessionId = null);
    }
}

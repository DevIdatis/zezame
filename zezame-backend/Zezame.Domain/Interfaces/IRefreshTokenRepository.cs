using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface IRefreshTokenRepository : IRepository<RefreshToken> {
        /// <summary>Busca un token por su hash, incluyendo el usuario asociado.</summary>
        Task<RefreshToken?> GetByTokenHashAsync(string tokenHash);

        /// <summary>Revoca de golpe todos los tokens activos de un usuario (salvo, si se indica, los de una sesión).</summary>
        Task RevokeAllActiveForUserAsync(Guid userId, DateTime when, Guid? exceptSessionId = null);

        /// <summary>BL-36: cierra una sesión (todos sus tokens activos).</summary>
        Task RevokeSessionAsync(Guid userId, Guid sessionId, DateTime when);
    }
}

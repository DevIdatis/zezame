using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    /// <summary>BL-34: almacén de fotos de perfil (hoy en la base de datos).</summary>
    public interface IAvatarRepository {
        Task<UserAvatar?> GetAsync(string key);
        /// <summary>Sustituye la foto de la persona y apunta su clave a la nueva.</summary>
        Task ReplaceAsync(UserAvatar avatar);
        /// <summary>Borra la foto de la persona y su clave.</summary>
        Task RemoveAsync(Guid userId);
    }
}

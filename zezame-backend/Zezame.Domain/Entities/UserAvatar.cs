namespace Zezame.Domain.Entities {
    /// <summary>
    /// BL-34: foto de perfil. La clave es aleatoria y cambia con cada subida: es la URL
    /// pública de la imagen (no se puede adivinar) y permite cachearla para siempre.
    /// Una por persona; se borra al quitarla o al dar de baja a la persona.
    /// </summary>
    public class UserAvatar {
        public string Key { get; set; } = null!;
        public Guid UserId { get; set; }
        public string ContentType { get; set; } = null!;
        public byte[] Data { get; set; } = [];
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

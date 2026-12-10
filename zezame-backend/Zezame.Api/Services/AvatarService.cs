using Zezame.Api.Exceptions;
using System.Security.Cryptography;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Api.Services {
    public record AvatarDto(string? AvatarKey);

    /// <summary>
    /// BL-34: foto de perfil. JPG, PNG o WebP de hasta 2 MB, comprobados por su contenido
    /// (no por la extensión ni por lo que diga el navegador). El navegador la recorta a un
    /// cuadrado y la reduce antes de subirla, lo que además quita los metadatos (EXIF, GPS).
    /// </summary>
    public class AvatarService(IAvatarRepository avatars, IUserRepository users, ILogger<AvatarService> logger) {
        public const long MaxBytes = 2 * 1024 * 1024;

        public async Task<AvatarDto> UploadAsync(Guid userId, IFormFile? file) {
            if (file is null || file.Length == 0)
                throw new InvalidOperationException("Elige una imagen.");
            if (file.Length > MaxBytes)
                throw new InvalidOperationException("La imagen ocupa más de 2 MB.");

            using var buffer = new MemoryStream((int)file.Length);
            await file.CopyToAsync(buffer);
            var data = buffer.ToArray();
            var contentType = Sniff(data)
                ?? throw new InvalidOperationException("La imagen debe ser JPG, PNG o WebP.");

            _ = await users.GetByIdAsync(userId) ?? throw new NotFoundException("Usuario no encontrado");
            var avatar = new UserAvatar {
                Key = NewKey(),
                UserId = userId,
                ContentType = contentType,
                Data = data,
            };
            await avatars.ReplaceAsync(avatar);
            logger.LogInformation("Foto de perfil actualizada para {UserId} ({Bytes} bytes)", userId, data.Length);
            return new AvatarDto(avatar.Key);
        }

        public async Task RemoveAsync(Guid userId) {
            await avatars.RemoveAsync(userId);
        }

        public Task<UserAvatar?> GetAsync(string key)
            => IsValidKey(key) ? avatars.GetAsync(key) : Task.FromResult<UserAvatar?>(null);

        /// <summary>Tipo real según la firma del fichero; null si no es JPG, PNG ni WebP.</summary>
        public static string? Sniff(ReadOnlySpan<byte> d) {
            if (d.Length >= 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF) return "image/jpeg";
            if (d.Length >= 8 && d[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
            if (d.Length >= 12 && d[..4].SequenceEqual("RIFF"u8) && d[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
            return null;
        }

        // 128 bits aleatorios en base64url: la URL no se puede adivinar.
        private static string NewKey() => Base64Url(RandomNumberGenerator.GetBytes(16));

        private static string Base64Url(byte[] bytes)
            => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static bool IsValidKey(string key)
            => key.Length is >= 16 and <= 40 && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    }
}

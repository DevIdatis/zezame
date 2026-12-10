using System.Security.Cryptography;
using System.Text;

namespace Zezame.Api.Security {
    /// <summary>
    /// BL-32: contraseñas de un solo uso basadas en tiempo (RFC 6238, HMAC-SHA1, 6 dígitos,
    /// 30 s), compatibles con Google Authenticator, Microsoft Authenticator, 1Password, etc.
    /// </summary>
    public static class Totp {
        public const int Digits = 6;
        public const int PeriodSeconds = 30;
        /// <summary>Pasos de tolerancia a cada lado (relojes desajustados): ±30 s.</summary>
        public const int Window = 1;

        public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(20);

        public static long StepAt(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToUnixTimeSeconds() / PeriodSeconds;

        public static string Code(byte[] secret, long step) {
            Span<byte> counter = stackalloc byte[8];
            for (var i = 7; i >= 0; i--) { counter[i] = (byte)(step & 0xff); step >>= 8; }
            Span<byte> hash = stackalloc byte[20];
            HMACSHA1.HashData(secret, counter, hash);
            var offset = hash[^1] & 0x0f;
            var binary = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
            return (binary % 1_000_000).ToString("D6");
        }

        /// <summary>
        /// Paso en el que el código es válido (dentro de la ventana) o null. No acepta pasos
        /// iguales o anteriores al último usado: un código no sirve dos veces.
        /// </summary>
        public static long? Match(byte[] secret, string? code, DateTime nowUtc, long? lastUsedStep) {
            var digits = Normalize(code);
            if (digits is null) return null;
            var now = StepAt(nowUtc);
            for (var delta = -Window; delta <= Window; delta++) {
                var step = now + delta;
                if (lastUsedStep is long last && step <= last) continue;
                if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Code(secret, step)), Encoding.ASCII.GetBytes(digits)))
                    return step;
            }
            return null;
        }

        /// <summary>«123 456» o «123456» → «123456»; null si no son 6 dígitos.</summary>
        public static string? Normalize(string? code) {
            if (code is null) return null;
            var digits = new string(code.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
            return digits.Length == Digits && digits.All(char.IsAsciiDigit) ? digits : null;
        }

        public static string OtpAuthUri(string issuer, string account, byte[] secret)
            => $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(account)}" +
               $"?secret={Base32.Encode(secret)}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits={Digits}&period={PeriodSeconds}";
    }

    /// <summary>Base32 (RFC 4648) sin relleno, como lo esperan las apps de autenticación.</summary>
    public static class Base32 {
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

        public static string Encode(ReadOnlySpan<byte> data) {
            var sb = new StringBuilder((data.Length * 8 + 4) / 5);
            int buffer = 0, bits = 0;
            foreach (var b in data) {
                buffer = (buffer << 8) | b;
                bits += 8;
                while (bits >= 5) {
                    sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                    bits -= 5;
                }
            }
            if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
            return sb.ToString();
        }

        public static byte[] Decode(string text) {
            var clean = text.Replace(" ", "").TrimEnd('=').ToUpperInvariant();
            var output = new List<byte>(clean.Length * 5 / 8);
            int buffer = 0, bits = 0;
            foreach (var c in clean) {
                var value = Alphabet.IndexOf(c);
                if (value < 0) throw new FormatException("Carácter Base32 no válido.");
                buffer = (buffer << 5) | value;
                bits += 5;
                if (bits >= 8) {
                    output.Add((byte)((buffer >> (bits - 8)) & 0xff));
                    bits -= 8;
                }
            }
            return output.ToArray();
        }
    }

    /// <summary>
    /// Cifra los secretos TOTP en reposo (AES-256-GCM). La clave sale de
    /// <c>TwoFactor:EncryptionKey</c> o, si no está, se deriva de <c>Jwt:Key</c> (HKDF): así
    /// funciona sin configuración nueva, pero en producción conviene una clave propia, porque
    /// rotar <c>Jwt:Key</c> invalidaría la verificación en dos pasos de todo el mundo.
    /// </summary>
    public sealed class TwoFactorSecretProtector {
        private const string Prefix = "v1:";
        private readonly byte[] _key;

        public TwoFactorSecretProtector(IConfiguration cfg) {
            var own = cfg["TwoFactor:EncryptionKey"];
            if (!string.IsNullOrWhiteSpace(own)) {
                if (own.Length < 32) throw new InvalidOperationException("'TwoFactor:EncryptionKey' debe tener al menos 32 caracteres.");
                _key = SHA256.HashData(Encoding.UTF8.GetBytes(own));
            } else {
                var jwt = cfg["Jwt:Key"] ?? throw new InvalidOperationException("Falta 'Jwt:Key'.");
                // Si falta, Program.cs lo avisa en el log al arrancar en Production.
                _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(jwt), 32, info: Encoding.UTF8.GetBytes("zezame-2fa-secret-v1"));
            }
        }

        public string Protect(byte[] secret) {
            var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
            var cipher = new byte[secret.Length];
            var tag = new byte[AesGcm.TagByteSizes.MaxSize];
            using var aes = new AesGcm(_key, tag.Length);
            aes.Encrypt(nonce, secret, cipher, tag);
            return Prefix + Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
        }

        public byte[] Unprotect(string protectedSecret) {
            if (!protectedSecret.StartsWith(Prefix)) throw new CryptographicException("Formato de secreto desconocido.");
            var data = Convert.FromBase64String(protectedSecret[Prefix.Length..]);
            var nonceSize = AesGcm.NonceByteSizes.MaxSize;
            var tagSize = AesGcm.TagByteSizes.MaxSize;
            var cipher = data.AsSpan(nonceSize + tagSize);
            var plain = new byte[cipher.Length];
            using var aes = new AesGcm(_key, tagSize);
            aes.Decrypt(data.AsSpan(0, nonceSize), cipher, data.AsSpan(nonceSize, tagSize), plain);
            return plain;
        }
    }
}

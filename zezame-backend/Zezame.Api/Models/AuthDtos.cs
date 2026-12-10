using Zezame.Domain.Entities;
using static Zezame.Domain.Entities.User;

namespace Zezame.Api.Models {
    public class AuthDtos {
        // El registro público crea una organización nueva y convierte al registrante
        // en Owner. Los demás usuarios entran por invitación (fase posterior).
        public record RegisterDto(
            string Email,
            string Password,
            string FullName,
            string OrganizationName
        );

        // RefreshToken solo se usa dentro de la API: el controlador lo pone en una cookie
        // HttpOnly y lo quita del cuerpo antes de responder.
        public record TokenDto(string Token, DateTime Expires, string? RefreshToken, UserDto User);
        public record UserDto(Guid Id, string Email, string FullName, string Role, string? AvatarKey = null);
        public record LoginDto(string Email, string Password);
        // BL-32: resultado del primer paso (sesión o reto de verificación en dos pasos).
        public record LoginOutcome(TokenDto? Tokens, string? TwoFactorChallenge);
        public record TwoFactorRequiredDto(bool TwoFactorRequired, string Challenge);
        public record TwoFactorLoginDto(string? Challenge, string? Code);
        // Clientes sin navegador pueden enviar el token en el cuerpo; el navegador usa la cookie.
        public record RefreshRequest(string? RefreshToken);
        public record VerifyEmailRequest(string Token);
        public record ResendVerificationRequest(string Email);
        public record ForgotPasswordRequest(string Email);
        public record ResetPasswordRequest(string Token, string NewPassword);
        public record UserOrgDto(Guid Id, string Email, string FullName, OrganizationRole Role, string? AvatarKey = null);
    }
}

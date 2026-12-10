using FluentValidation;
using Zezame.Api.Models.DTOs;
using static Zezame.Api.Models.AuthDtos;

namespace Zezame.Api.Validation {
    /// <summary>Política de contraseña reutilizable entre registro y cambio de contraseña.</summary>
    public static class PasswordRules {
        public static IRuleBuilderOptions<T, string> Password<T>(this IRuleBuilder<T, string> rule) =>
            rule.NotEmpty().WithMessage("La contraseña es obligatoria.")
                .MinimumLength(8).WithMessage("La contraseña debe tener al menos 8 caracteres.")
                .Matches("[A-Z]").WithMessage("La contraseña debe incluir al menos una mayúscula.")
                .Matches("[a-z]").WithMessage("La contraseña debe incluir al menos una minúscula.")
                .Matches("[0-9]").WithMessage("La contraseña debe incluir al menos un número.");

        /// <summary>Primer incumplimiento de la política (null si la cumple), para validar en servicios.</summary>
        public static string? FirstError(string? password) {
            if (string.IsNullOrEmpty(password)) return "La contraseña es obligatoria.";
            if (password.Length < 8) return "La contraseña debe tener al menos 8 caracteres.";
            if (!password.Any(char.IsAsciiLetterUpper)) return "La contraseña debe incluir al menos una mayúscula.";
            if (!password.Any(char.IsAsciiLetterLower)) return "La contraseña debe incluir al menos una minúscula.";
            if (!password.Any(char.IsAsciiDigit)) return "La contraseña debe incluir al menos un número.";
            return null;
        }
    }

    public class RegisterDtoValidator : AbstractValidator<RegisterDto> {
        public RegisterDtoValidator() {
            RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(120);
            RuleFor(x => x.FullName).NotEmpty().MaximumLength(120);
            RuleFor(x => x.OrganizationName).NotEmpty().MaximumLength(150);
            RuleFor(x => x.Password).Password();
        }
    }

    public class LoginDtoValidator : AbstractValidator<LoginDto> {
        public LoginDtoValidator() {
            RuleFor(x => x.Email).NotEmpty().EmailAddress();
            RuleFor(x => x.Password).NotEmpty();
        }
    }

    public class ChangePasswordDtoValidator : AbstractValidator<ChangePasswordDto> {
        public ChangePasswordDtoValidator() {
            RuleFor(x => x.CurrentPassword).NotEmpty();
            RuleFor(x => x.NewPassword).Password();
        }
    }

    public class VerifyEmailRequestValidator : AbstractValidator<VerifyEmailRequest> {
        public VerifyEmailRequestValidator() {
            RuleFor(x => x.Token).NotEmpty();
        }
    }

    public class ResendVerificationRequestValidator : AbstractValidator<ResendVerificationRequest> {
        public ResendVerificationRequestValidator() {
            RuleFor(x => x.Email).NotEmpty().EmailAddress();
        }
    }

    public class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest> {
        public ForgotPasswordRequestValidator() {
            RuleFor(x => x.Email).NotEmpty().EmailAddress();
        }
    }

    public class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest> {
        public ResetPasswordRequestValidator() {
            RuleFor(x => x.Token).NotEmpty();
            RuleFor(x => x.NewPassword).Password();
        }
    }
}

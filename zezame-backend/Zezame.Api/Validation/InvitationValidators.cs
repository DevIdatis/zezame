using FluentValidation;
using Zezame.Api.Models.DTOs;

namespace Zezame.Api.Validation {
    public class CreateInvitationDtoValidator : AbstractValidator<CreateInvitationDto> {
        public CreateInvitationDtoValidator() {
            RuleFor(x => x.Email).NotEmpty().WithMessage("El email es obligatorio.")
                .EmailAddress().WithMessage("El email no es válido.")
                .MaximumLength(120);
            RuleFor(x => x.Role)
                .Must(r => r is "Employee" or "Manager" or "Admin")
                .WithMessage("Rol no válido. Usa Employee, Manager o Admin.");
        }
    }

    public class AcceptInvitationDtoValidator : AbstractValidator<AcceptInvitationDto> {
        public AcceptInvitationDtoValidator() {
            RuleFor(x => x.Token).NotEmpty().MaximumLength(200);
            // BL-37: con cuenta en otra organización basta la contraseña actual (y el nombre es
            // opcional); para una cuenta nueva el servicio exige nombre y la política completa.
            RuleFor(x => x.FullName).MaximumLength(120);
            RuleFor(x => x.Password).NotEmpty().WithMessage("La contraseña es obligatoria.").MaximumLength(200);
        }
    }

    public class InvitationTokenRequestValidator : AbstractValidator<InvitationTokenRequest> {
        public InvitationTokenRequestValidator() {
            RuleFor(x => x.Token).NotEmpty().MaximumLength(200);
        }
    }

    public class ChangeRoleDtoValidator : AbstractValidator<ChangeRoleDto> {
        public ChangeRoleDtoValidator() {
            RuleFor(x => x.Role)
                .Must(r => r is "Employee" or "Manager" or "Admin")
                .WithMessage("Rol no válido. Usa Employee, Manager o Admin.");
        }
    }

    public class TransferOwnershipDtoValidator : AbstractValidator<TransferOwnershipDto> {
        public TransferOwnershipDtoValidator() {
            RuleFor(x => x.NewOwnerId).NotEmpty();
        }
    }
}

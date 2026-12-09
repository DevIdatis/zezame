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
            RuleFor(x => x.FullName).NotEmpty().WithMessage("El nombre es obligatorio.").MaximumLength(120);
            RuleFor(x => x.Password).Password();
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

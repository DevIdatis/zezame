using FluentValidation;
using Zezame.Api.Models.DTOs;

namespace Zezame.Api.Validation {
    public class SuspendOrganizationDtoValidator : AbstractValidator<SuspendOrganizationDto> {
        public SuspendOrganizationDtoValidator() {
            RuleFor(x => x.Reason).NotEmpty().WithMessage("Indica el motivo de la suspensión.")
                .MinimumLength(5).WithMessage("Explica el motivo con algo más de detalle.")
                .MaximumLength(500);
        }
    }

    public class ReactivateOrganizationDtoValidator : AbstractValidator<ReactivateOrganizationDto> {
        public ReactivateOrganizationDtoValidator() {
            RuleFor(x => x.Reason).MaximumLength(500);
        }
    }

    public class AssignPlanDtoValidator : AbstractValidator<AssignPlanDto> {
        public AssignPlanDtoValidator() {
            RuleFor(x => x.PlanCode).NotEmpty().MaximumLength(30);
            RuleFor(x => x.Seats).InclusiveBetween(1, 100_000).When(x => x.Seats is not null);
            RuleFor(x => x.Reason).NotEmpty().WithMessage("Indica el motivo del cambio de plan.")
                .MinimumLength(5).WithMessage("Explica el motivo con algo más de detalle.")
                .MaximumLength(500);
        }
    }
}

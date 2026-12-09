using FluentValidation;
using Zezame.Api.Models.DTOs;

namespace Zezame.Api.Validation {
    public class CreateActivityDtoValidator : AbstractValidator<CreateActivityDto> {
        public CreateActivityDtoValidator() {
            RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
            RuleFor(x => x.ProjectId).NotEmpty().WithMessage("El proyecto es obligatorio.");
            RuleFor(x => x.Description).MaximumLength(1000).When(x => x.Description is not null);
            RuleFor(x => x.EstimatedMinutes).GreaterThan(0)
                .WithMessage("La estimación debe ser mayor que cero.")
                .When(x => x.EstimatedMinutes.HasValue);
        }
    }

    public class UpdateActivityDtoValidator : AbstractValidator<UpdateActivityDto> {
        public UpdateActivityDtoValidator() {
            RuleFor(x => x.Name).NotEmpty().WithMessage("El nombre es obligatorio.").MaximumLength(120);
            RuleFor(x => x.Description).MaximumLength(1000).When(x => x.Description is not null);
            RuleFor(x => x.EstimatedMinutes).GreaterThan(0)
                .WithMessage("La estimación debe ser mayor que cero.")
                .When(x => x.EstimatedMinutes.HasValue);
        }
    }

    public class UpdateActivityStatusDtoValidator : AbstractValidator<UpdateActivityStatusDto> {
        public UpdateActivityStatusDtoValidator() {
            RuleFor(x => x.Status)
                .Must(ActivityStatuses.IsValid)
                .WithMessage("Estado no válido: usa Todo, InProgress, Done o Cancelled.");
        }
    }

    public static class ActivityStatuses {
        /// <summary>Solo los nombres del enum (no números), sin distinguir mayúsculas.</summary>
        public static bool IsValid(string? status) => Parse(status) is not null;

        public static Zezame.Domain.Entities.ActivityStatus? Parse(string? status)
            => !string.IsNullOrWhiteSpace(status) && !int.TryParse(status, out _)
               && Enum.TryParse<Zezame.Domain.Entities.ActivityStatus>(status.Trim(), ignoreCase: true, out var v)
               && Enum.IsDefined(v) ? v : null;
    }
}

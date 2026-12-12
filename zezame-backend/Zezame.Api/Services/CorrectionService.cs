using Zezame.Api.Exceptions;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using static Zezame.Api.Models.TimeEntryDtos;
using static Zezame.Domain.Entities.User;

namespace Zezame.Api.Services {
    public sealed record CorrectionSettingsDto(bool RequireApproval);

    public sealed record CorrectionRequestVm(
        Guid Id,
        Guid UserId,
        string UserName,
        string Kind,
        Guid? TimeEntryId,
        DateTime? StartTime,
        DateTime? EndTime,
        string? Description,
        Guid? ProjectId,
        Guid? ActivityId,
        string? Before,
        string? Reason,
        string Status,
        DateTime CreatedAt,
        string? ReviewedByName,
        DateTime? ReviewedAt,
        string? ReviewComment);

    /// <summary>Resultado de pedir un cambio: aplicado al momento (Entry) o pendiente (Request).</summary>
    public sealed record CorrectionOutcome(EntryVm? Entry, CorrectionRequestVm? Request);

    public sealed record ReviewDto(string? Comment);

    /// <summary>
    /// BL-30 (FB-14): aprobación de correcciones. Si la organización lo exige, las entradas
    /// manuales, ediciones y borrados que hacen Employee y Manager sobre su propio tiempo
    /// quedan pendientes; Owner y Admin aplican los suyos directamente. Aprueban Owner y Admin
    /// (a cualquiera) y el Manager que comparte proyecto con la persona; nadie aprueba lo suyo.
    /// Mientras está pendiente, los informes siguen con el valor anterior.
    /// </summary>
    public class CorrectionService(
        TimeService time,
        ITimeCorrectionRequestRepository requests,
        IUserRepository users,
        IOrganizationRepository organizations,
        IProjectRepository projects,
        NotificationService notifications) {

        // ----- Ajuste de la organización -----

        public async Task<CorrectionSettingsDto> GetSettingsAsync(Guid userId) {
            var org = await OrganizationOfAsync(userId);
            return new CorrectionSettingsDto(org.RequireCorrectionApproval);
        }

        public async Task<CorrectionSettingsDto> SetSettingsAsync(Guid userId, CorrectionSettingsDto dto) {
            var user = await users.GetByIdAsync(userId) ?? throw new UnauthorizedException();
            if (!TimeAccessService.IsAdmin(user))
                throw new ForbiddenException("Solo el propietario o un administrador pueden cambiar este ajuste.");
            var org = await OrganizationOfAsync(userId);
            org.RequireCorrectionApproval = dto.RequireApproval;
            org.UpdatedAt = DateTime.UtcNow;
            await organizations.UpdateAsync(org);
            return new CorrectionSettingsDto(org.RequireCorrectionApproval);
        }

        // ----- Pedir un cambio (directo o pendiente) -----

        public async Task<CorrectionOutcome> CreateManualAsync(Guid userId, CreateManualEntryDto dto) {
            var user = await users.GetByIdAsync(userId) ?? throw new UnauthorizedException();
            if (!await NeedsApprovalAsync(user))
                return new CorrectionOutcome(await time.CreateManualAsync(userId, dto), null);

            await time.ValidateManualAsync(userId, dto);
            var reason = string.IsNullOrWhiteSpace(dto.Reason) ? null : dto.Reason.Trim();
            if (reason is { Length: > 500 }) throw new InvalidOperationException("El motivo no puede superar 500 caracteres.");
            return await SubmitAsync(user, new TimeCorrectionRequest {
                Kind = TimeCorrectionRequest.KindCreate,
                StartTime = DateTime.SpecifyKind(dto.StartTime, DateTimeKind.Utc),
                EndTime = DateTime.SpecifyKind(dto.EndTime, DateTimeKind.Utc),
                Description = Trim(dto.Description), ProjectId = dto.ProjectId, ActivityId = dto.ActivityId,
                Reason = reason,
            });
        }

        public async Task<CorrectionOutcome> UpdateAsync(Guid actorId, Guid entryId, UpdateEntryDto dto) {
            var (actor, entry, reason) = await time.CheckUpdateAsync(actorId, entryId, dto);
            if (!await NeedsApprovalAsync(actor))
                return new CorrectionOutcome(await time.ApplyUpdateAsync(actor, entry, dto, reason), null);

            await EnsureNoPendingAsync(entry.Id);
            return await SubmitAsync(actor, new TimeCorrectionRequest {
                Kind = TimeCorrectionRequest.KindUpdate, TimeEntryId = entry.Id,
                StartTime = DateTime.SpecifyKind(dto.StartTime, DateTimeKind.Utc),
                EndTime = DateTime.SpecifyKind(dto.EndTime, DateTimeKind.Utc),
                Description = Trim(dto.Description), ProjectId = dto.ProjectId, ActivityId = dto.ActivityId,
                Before = TimeService.Snapshot(entry), Reason = reason,
            });
        }

        public async Task<CorrectionOutcome> DeleteAsync(Guid actorId, Guid entryId, DeleteEntryDto dto) {
            var (actor, entry, reason) = await time.CheckDeleteAsync(actorId, entryId, dto);
            if (!await NeedsApprovalAsync(actor)) {
                await time.ApplyDeleteAsync(actor, entry, reason);
                return new CorrectionOutcome(null, null);
            }
            await EnsureNoPendingAsync(entry.Id);
            return await SubmitAsync(actor, new TimeCorrectionRequest {
                Kind = TimeCorrectionRequest.KindDelete, TimeEntryId = entry.Id,
                Before = TimeService.Snapshot(entry), Reason = reason,
            });
        }

        // ----- Consultar -----

        public async Task<IReadOnlyList<CorrectionRequestVm>> MineAsync(Guid userId)
            => await ToVmsAsync(await requests.ListByUserAsync(userId, 50));

        /// <summary>Pendientes que puede revisar esta persona (no incluye las suyas).</summary>
        public async Task<IReadOnlyList<CorrectionRequestVm>> PendingForReviewAsync(Guid reviewerId) {
            var reviewer = await users.GetByIdAsync(reviewerId) ?? throw new UnauthorizedException();
            var ids = (await ReviewableUserIdsAsync(reviewer)).ToList();
            return ids.Count == 0 ? [] : await ToVmsAsync(await requests.ListPendingAsync(ids));
        }

        // ----- Decidir -----

        public async Task<CorrectionRequestVm> ApproveAsync(Guid reviewerId, Guid requestId, ReviewDto dto) {
            var (reviewer, request, owner) = await LoadForReviewAsync(reviewerId, requestId);
            switch (request.Kind) {
                case TimeCorrectionRequest.KindCreate:
                    // Se valida otra vez: pudo registrarse otra entrada en ese intervalo.
                    var manual = new CreateManualEntryDto(request.StartTime!.Value, request.EndTime!.Value,
                        request.Description, request.ProjectId, request.ActivityId, request.Reason);
                    await time.ValidateManualAsync(owner.Id, manual);
                    await time.ApplyManualAsync(owner, manual, request.Reason, reviewer);
                    break;
                case TimeCorrectionRequest.KindUpdate: {
                    var entry = await CurrentEntryAsync(request);
                    var change = new UpdateEntryDto(request.StartTime!.Value, request.EndTime!.Value,
                        request.Description, request.ProjectId, request.ActivityId, request.Reason ?? "");
                    await time.ValidateUpdateDataAsync(entry, change);
                    await time.ApplyUpdateAsync(owner, entry, change, request.Reason ?? "", reviewer);
                    break;
                }
                case TimeCorrectionRequest.KindDelete:
                    await time.ApplyDeleteAsync(owner, await CurrentEntryAsync(request), request.Reason ?? "", reviewer);
                    break;
            }
            return await DecideAsync(reviewer, request, owner, TimeCorrectionRequest.Approved, Trim(dto.Comment));
        }

        public async Task<CorrectionRequestVm> RejectAsync(Guid reviewerId, Guid requestId, ReviewDto dto) {
            var comment = Trim(dto.Comment);
            if (comment is null || comment.Length < 3)
                throw new InvalidOperationException("Indica el motivo del rechazo (mínimo 3 caracteres).");
            if (comment.Length > 500) throw new InvalidOperationException("El motivo no puede superar 500 caracteres.");
            var (reviewer, request, owner) = await LoadForReviewAsync(reviewerId, requestId);
            return await DecideAsync(reviewer, request, owner, TimeCorrectionRequest.Rejected, comment);
        }

        public async Task<CorrectionRequestVm> CancelAsync(Guid userId, Guid requestId) {
            var request = await requests.GetAsync(requestId);
            if (request is null || request.UserId != userId) throw new NotFoundException("Solicitud no encontrada");
            if (request.Status != TimeCorrectionRequest.Pending)
                throw new ConflictException("Esta solicitud ya no está pendiente.");
            request.Status = TimeCorrectionRequest.Cancelled;
            await requests.UpdateAsync(request);
            return (await ToVmsAsync([request]))[0];
        }

        // ----- Reglas -----

        private async Task<bool> NeedsApprovalAsync(User actor) {
            if (TimeAccessService.IsAdmin(actor)) return false;
            var org = await OrganizationOfAsync(actor.Id);
            return org.RequireCorrectionApproval;
        }

        private async Task EnsureNoPendingAsync(Guid entryId) {
            if (await requests.HasPendingForEntryAsync(entryId))
                throw new ConflictException("Este registro ya tiene una corrección pendiente de aprobar. Espera la respuesta o cancélala.");
        }

        /// <summary>Personas cuyas correcciones puede aprobar (nunca él mismo).</summary>
        private async Task<IEnumerable<Guid>> ReviewableUserIdsAsync(User reviewer) {
            if (reviewer.OrganizationId is not Guid orgId) return [];
            if (TimeAccessService.IsAdmin(reviewer))
                return (await users.GetAllByOrganization(orgId)).Select(u => u.Id).Where(id => id != reviewer.Id);
            if (reviewer.Role == OrganizationRole.Manager)
                return (await projects.GetTeammateUserIdsAsync(reviewer.Id)).Where(id => id != reviewer.Id);
            return [];
        }

        private async Task<(User Reviewer, TimeCorrectionRequest Request, User Owner)> LoadForReviewAsync(Guid reviewerId, Guid requestId) {
            var reviewer = await users.GetByIdAsync(reviewerId) ?? throw new UnauthorizedException();
            // El filtro de organización hace que una solicitud de otra organización no exista.
            var request = await requests.GetAsync(requestId) ?? throw new NotFoundException("Solicitud no encontrada");
            if (request.UserId == reviewer.Id)
                throw new ForbiddenException("No puedes aprobar ni rechazar tus propias correcciones.");
            if (!(await ReviewableUserIdsAsync(reviewer)).Contains(request.UserId))
                throw new ForbiddenException("No puedes revisar las correcciones de esta persona.");
            if (request.Status != TimeCorrectionRequest.Pending)
                throw new ConflictException("Esta solicitud ya no está pendiente.");
            var owner = await users.GetByIdAsync(request.UserId) ?? throw new NotFoundException("Usuario no encontrado");
            return (reviewer, request, owner);
        }

        private async Task<TimeEntry> CurrentEntryAsync(TimeCorrectionRequest request) {
            var entry = await time.FindAsync(request.TimeEntryId!.Value);
            if (entry is null || !entry.EndTime.HasValue)
                throw new ConflictException("El registro ya no existe o está en curso: rechaza la solicitud.");
            return entry;
        }

        private async Task<CorrectionOutcome> SubmitAsync(User requester, TimeCorrectionRequest request) {
            request.OrganizationId = requester.OrganizationId ?? throw new ForbiddenException("Sin organización.");
            request.UserId = requester.Id;
            await requests.AddAsync(request);

            var what = request.Kind switch {
                TimeCorrectionRequest.KindCreate => "añadir una entrada manual",
                TimeCorrectionRequest.KindUpdate => "corregir un registro",
                _ => "borrar un registro",
            };
            foreach (var reviewerId in await ReviewersOfAsync(requester))
                await notifications.NotifyAsync(reviewerId, "Corrección pendiente de aprobar",
                    $"{requester.FullName} pide {what}. Revísala en Equipo › Correcciones.", NotificationType.Info, NotificationCategory.Corrections,
                    link: "/dashboard/team?tab=corrections");
            return new CorrectionOutcome(null, (await ToVmsAsync([request]))[0]);
        }

        /// <summary>Quién recibe el aviso: Owner/Admin activos y Managers que comparten proyecto.</summary>
        private async Task<IEnumerable<Guid>> ReviewersOfAsync(User requester) {
            if (requester.OrganizationId is not Guid orgId) return [];
            var all = (await users.GetAllByOrganization(orgId)).Where(u => u.IsActive && u.RemovedAt is null && u.Id != requester.Id).ToList();
            var mates = (await projects.GetTeammateUserIdsAsync(requester.Id)).ToHashSet();
            return all.Where(u => TimeAccessService.IsAdmin(u) || (u.Role == OrganizationRole.Manager && mates.Contains(u.Id)))
                .Select(u => u.Id);
        }

        private async Task<CorrectionRequestVm> DecideAsync(User reviewer, TimeCorrectionRequest request, User owner, string status, string? comment) {
            request.Status = status;
            request.ReviewedById = reviewer.Id;
            request.ReviewedAt = DateTime.UtcNow;
            request.ReviewComment = comment;
            await requests.UpdateAsync(request);

            var approved = status == TimeCorrectionRequest.Approved;
            await notifications.NotifyAsync(owner.Id,
                approved ? "Corrección aprobada" : "Corrección rechazada",
                approved
                    ? $"{reviewer.FullName} ha aprobado tu corrección{(comment is null ? "" : $": «{comment}»")}."
                    : $"{reviewer.FullName} ha rechazado tu corrección: «{comment}».",
                NotificationType.Info, NotificationCategory.Corrections);
            return (await ToVmsAsync([request]))[0];
        }

        private async Task<IReadOnlyList<CorrectionRequestVm>> ToVmsAsync(IReadOnlyList<TimeCorrectionRequest> list) {
            // Nombres actuales (si alguien se da de baja y se anonimiza, aquí sale ya anonimizado).
            var names = new Dictionary<Guid, string>();
            foreach (var id in list.SelectMany(r => new[] { (Guid?)r.UserId, r.ReviewedById }).OfType<Guid>().Distinct())
                names[id] = (await users.GetByIdAsync(id))?.FullName ?? "Persona";
            return list.Select(r => new CorrectionRequestVm(
                r.Id, r.UserId, names[r.UserId], r.Kind, r.TimeEntryId, r.StartTime, r.EndTime, r.Description,
                r.ProjectId, r.ActivityId, r.Before, r.Reason, r.Status, r.CreatedAt,
                r.ReviewedById is Guid rid ? names[rid] : null, r.ReviewedAt, r.ReviewComment)).ToList();
        }

        private async Task<Organization> OrganizationOfAsync(Guid userId) {
            var user = await users.GetByIdAsync(userId) ?? throw new UnauthorizedException();
            if (user.OrganizationId is not Guid orgId) throw new ForbiddenException("Sin organización.");
            return await organizations.GetByIdAsync(orgId) ?? throw new NotFoundException("Organización no encontrada");
        }

        private static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }
}

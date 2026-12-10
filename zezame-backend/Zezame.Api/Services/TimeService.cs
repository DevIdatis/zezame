using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Zezame.Api.Exceptions;
using Zezame.Api.Hubs;
using Zezame.Api.Services.Interfaces;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;
using static Zezame.Api.Models.TimeEntryDtos;

namespace Zezame.Api.Services {
    public class TimeService {
        private readonly ITimeEntryRepository _repo;
        private readonly IHubContext<TimeHub> _hub;
        private readonly IAuthorizationService _auth;
        private readonly IActivityRepository _activities;
        private readonly IUserRepository _users;
        private readonly TimeAccessService _access;
        private readonly NotificationService _notifications;

        /// <summary>Duración máxima de una entrada manual o corregida.</summary>
        public static readonly TimeSpan MaxEntryDuration = TimeSpan.FromHours(24);
        /// <summary>Margen para relojes ligeramente adelantados al validar «no en el futuro».</summary>
        private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(2);

        public TimeService(
            ITimeEntryRepository repo,
            IHubContext<TimeHub> hub,
            IAuthorizationService auth,
            IActivityRepository activities,
            IUserRepository users,
            TimeAccessService access,
            NotificationService notifications)
            => (_repo, _hub, _auth, _activities, _users, _access, _notifications)
                = (repo, hub, auth, activities, users, access, notifications);

        // Reglas comunes a entradas manuales y correcciones: orden, no futuro, duración máxima
        // y sin solaparse con otras entradas de la misma persona (evita contar tiempo dos veces).
        private async Task ValidateRangeAsync(Guid userId, DateTime start, DateTime end, Guid? excludeId) {
            if (end <= start)
                throw new InvalidOperationException("La hora de fin debe ser posterior al inicio.");
            if (end > DateTime.UtcNow + ClockSkew)
                throw new InvalidOperationException("No se pueden registrar horas en el futuro.");
            if (end - start > MaxEntryDuration)
                throw new InvalidOperationException($"Una entrada no puede durar más de {MaxEntryDuration.TotalHours:0} horas.");
            if (await _repo.HasOverlapAsync(userId, start, end, excludeId))
                throw new ConflictException("Ese intervalo se solapa con otro registro de tiempo. Corrige o borra el otro primero.");
        }

        public static string Snapshot(TimeEntry e) => JsonSerializer.Serialize(new {
            start = e.StartTime, end = e.EndTime, minutes = e.DurationMin, type = e.Type.ToString(),
            projectId = e.ProjectId, activityId = e.ActivityId,
            // Recortada: la instantánea cabe siempre en la columna (2000).
            description = e.Description is { Length: > 500 } d ? d[..500] + "…" : e.Description,
        });

        private static string RequireReason(string? reason) {
            var r = reason?.Trim() ?? "";
            if (r.Length < 3) throw new InvalidOperationException("Indica el motivo del cambio (mínimo 3 caracteres).");
            if (r.Length > 500) throw new InvalidOperationException("El motivo no puede superar 500 caracteres.");
            return r;
        }

        private Task AuditAsync(User actor, TimeEntry entry, string action, string? reason, string? before, string? after,
                User? approvedBy = null)
            => _repo.AddAuditAsync(new TimeEntryAudit {
                OrganizationId = entry.OrganizationId, TimeEntryId = entry.Id, UserId = entry.UserId,
                ActorUserId = actor.Id, ActorName = actor.FullName, Action = action,
                Reason = reason, Before = before, After = after,
                ApprovedByUserId = approvedBy?.Id, ApprovedByName = approvedBy?.FullName,
            });

        private async Task NotifyOwnerIfOtherAsync(User actor, TimeEntry entry, string verb) {
            if (actor.Id == entry.UserId) return;
            await _notifications.NotifyAsync(entry.UserId, "Se ha corregido tu registro de tiempo",
                $"{actor.FullName} ha {verb} tu registro del {entry.StartTime:dd/MM/yyyy}. Puedes ver el motivo en el historial.",
                NotificationType.Info, NotificationCategory.Corrections);
        }

        // ===== Correcciones (BL-11) y su aprobación (BL-30) =====
        // Cada operación se divide en «comprobar» (permisos, motivo, datos válidos) y «aplicar».
        // El camino directo hace las dos; con aprobación (CorrectionService) se comprueba al
        // pedirla y se aplica al aprobarla, validando otra vez por si algo cambió entretanto.

        /// <summary>Permisos y motivo para corregir un registro cerrado (sin guardar nada).</summary>
        public async Task<(User Actor, TimeEntry Entry, string Reason)> CheckUpdateAsync(Guid actorId, Guid entryId, UpdateEntryDto dto) {
            var entry = await _repo.GetByIdAsync(entryId) ?? throw new NotFoundException("Registro no encontrado");
            var (actor, _) = await _access.EnsureCanEditAsync(actorId, entry.UserId);
            if (!entry.EndTime.HasValue)
                throw new ConflictException("No se puede editar un registro en curso: detén el temporizador primero.");
            var reason = RequireReason(dto.Reason);
            await ValidateUpdateDataAsync(entry, dto);
            return (actor, entry, reason);
        }

        /// <summary>Intervalo válido y proyecto/tarea a los que la persona puede imputar.</summary>
        public async Task ValidateUpdateDataAsync(TimeEntry entry, UpdateEntryDto dto) {
            var start = DateTime.SpecifyKind(dto.StartTime, DateTimeKind.Utc);
            var end = DateTime.SpecifyKind(dto.EndTime, DateTimeKind.Utc);
            await ValidateRangeAsync(entry.UserId, start, end, entry.Id);
            if (entry.Type == EntryType.Work) await EnsureCanLogTimeAsync(entry.UserId, dto.ProjectId, dto.ActivityId);
        }

        /// <summary>Guarda la corrección (ya comprobada) con su rastro en el historial.</summary>
        public async Task<EntryVm> ApplyUpdateAsync(User actor, TimeEntry entry, UpdateEntryDto dto, string reason, User? approvedBy = null) {
            var isWork = entry.Type == EntryType.Work;
            var before = Snapshot(entry);
            entry.StartTime = DateTime.SpecifyKind(dto.StartTime, DateTimeKind.Utc);
            entry.EndTime = DateTime.SpecifyKind(dto.EndTime, DateTimeKind.Utc);
            entry.DurationMin = Durations.RoundedMinutes(entry.StartTime, entry.EndTime.Value);
            entry.Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();
            entry.ProjectId = isWork ? dto.ProjectId : null;
            entry.ActivityId = isWork ? dto.ActivityId : null;
            entry.UpdatedAt = DateTime.UtcNow;
            await _repo.UpdateAsync(entry);

            await AuditAsync(actor, entry, TimeEntryAudit.Updated, reason, before, Snapshot(entry), approvedBy);
            await NotifyOwnerIfOtherAsync(actor, entry, "corregido");
            return ToVm(entry);
        }

        /// <summary>Corrige un registro cerrado (propio, o de otra persona si eres Owner/Admin).</summary>
        public async Task<EntryVm> UpdateAsync(Guid actorId, Guid entryId, UpdateEntryDto dto) {
            var (actor, entry, reason) = await CheckUpdateAsync(actorId, entryId, dto);
            return await ApplyUpdateAsync(actor, entry, dto, reason);
        }

        /// <summary>Permisos y motivo para borrar un registro cerrado (sin guardar nada).</summary>
        public async Task<(User Actor, TimeEntry Entry, string Reason)> CheckDeleteAsync(Guid actorId, Guid entryId, DeleteEntryDto dto) {
            var entry = await _repo.GetByIdAsync(entryId) ?? throw new NotFoundException("Registro no encontrado");
            var (actor, _) = await _access.EnsureCanEditAsync(actorId, entry.UserId);
            if (!entry.EndTime.HasValue)
                throw new ConflictException("No se puede borrar un registro en curso: detén el temporizador primero.");
            return (actor, entry, RequireReason(dto.Reason));
        }

        public async Task ApplyDeleteAsync(User actor, TimeEntry entry, string reason, User? approvedBy = null) {
            var before = Snapshot(entry);
            await _repo.DeleteAsync(entry.Id);
            await AuditAsync(actor, entry, TimeEntryAudit.Deleted, reason, before, null, approvedBy);
            await NotifyOwnerIfOtherAsync(actor, entry, "borrado");
        }

        /// <summary>Borra (de forma lógica) un registro cerrado; queda en el historial.</summary>
        public async Task DeleteAsync(Guid actorId, Guid entryId, DeleteEntryDto dto) {
            var (actor, entry, reason) = await CheckDeleteAsync(actorId, entryId, dto);
            await ApplyDeleteAsync(actor, entry, reason);
        }

        /// <summary>Registro por id (o null), para revalidar una corrección pendiente.</summary>
        public Task<TimeEntry?> FindAsync(Guid entryId) => _repo.GetByIdAsync(entryId);

        /// <summary>Historial de cambios de un registro (incluidos los borrados).</summary>
        public async Task<IReadOnlyList<EntryAuditVm>> HistoryAsync(Guid viewerId, Guid entryId) {
            var audit = await _repo.GetAuditAsync(entryId);
            if (audit.Count == 0) {
                // Sin historial: solo se confirma que existe si se puede ver.
                var entry = await _repo.GetByIdAsync(entryId) ?? throw new NotFoundException("Registro no encontrado");
                await _access.EnsureCanViewAsync(viewerId, entry.UserId);
                return [];
            }
            await _access.EnsureCanViewAsync(viewerId, audit[0].UserId);
            return audit.Select(a => new EntryAuditVm(a.Id, a.Action, a.ActorUserId, a.ActorName, a.Reason, a.Before, a.After, a.CreatedAt, a.ApprovedByName)).ToList();
        }

        // La organización (tenant) de cada entrada se deriva del usuario que ficha.
        private async Task<Guid> ResolveOrganizationIdAsync(Guid userId) {
            var user = await _users.GetByIdAsync(userId)
                ?? throw new UnauthorizedAccessException("Usuario no encontrado");
            return user.OrganizationId
                ?? throw new InvalidOperationException("El usuario no pertenece a ninguna organización");
        }

        // Solo se puede imputar tiempo a proyectos/actividades accesibles por el usuario
        // (y por tanto de su organización): impide asociar entradas a recursos ajenos (IDOR).
        private async Task EnsureCanLogTimeAsync(Guid userId, Guid? projectId, Guid? activityId) {
            if (projectId.HasValue)
                await _auth.EnsureCanAccessProjectAsync(userId, projectId.Value);

            if (activityId.HasValue) {
                var activity = await _activities.GetByIdAsync(activityId.Value)
                    ?? throw new NotFoundException("Actividad no encontrada");
                await _auth.EnsureCanAccessProjectAsync(userId, activity.ProjectId);
                if (projectId.HasValue && projectId.Value != activity.ProjectId)
                    throw new InvalidOperationException("La actividad no pertenece al proyecto indicado.");
            }
        }

        public async Task<EntryVm> StartAsync(Guid userId, StartEntryDto dto) {
            if (await _repo.GetRunningAsync(userId) != null)
                throw new InvalidOperationException("Ya hay una entrada activa");

            await EnsureCanLogTimeAsync(userId, dto.ProjectId, dto.ActivityId);

            var now = DateTime.UtcNow;
            var entry = new TimeEntry {
                UserId = userId,
                OrganizationId = await ResolveOrganizationIdAsync(userId),
                StartTime = now,
                Description = dto.Description,
                Type = dto.Type,
                ProjectId = dto.ProjectId,
                ActivityId = dto.ActivityId,
                CreatedAt = now,
                UpdatedAt = now
            };

            await _repo.AddAsync(entry);
            // Notifica a los clientes conectados
            await _hub.Clients.User(userId.ToString())
                      .SendAsync("TimerStarted", entry.Id, entry.StartTime);
            await TeamStatusEvents.NotifyAsync(_hub, entry.OrganizationId);

            return ToVm(entry);
        }

        /// <summary>Comprueba una entrada manual sin guardarla (intervalo, proyecto y tarea).</summary>
        public async Task ValidateManualAsync(Guid userId, CreateManualEntryDto dto) {
            var start = DateTime.SpecifyKind(dto.StartTime, DateTimeKind.Utc);
            var end = DateTime.SpecifyKind(dto.EndTime, DateTimeKind.Utc);
            await ValidateRangeAsync(userId, start, end, excludeId: null);
            await EnsureCanLogTimeAsync(userId, dto.ProjectId, dto.ActivityId);
        }

        /// <summary>Guarda una entrada manual ya comprobada, con su rastro en el historial.</summary>
        public async Task<EntryVm> ApplyManualAsync(User owner, CreateManualEntryDto dto, string? reason = null, User? approvedBy = null) {
            var start = DateTime.SpecifyKind(dto.StartTime, DateTimeKind.Utc);
            var end = DateTime.SpecifyKind(dto.EndTime, DateTimeKind.Utc);
            var now = DateTime.UtcNow;
            var entry = new TimeEntry {
                UserId = owner.Id,
                OrganizationId = owner.OrganizationId
                    ?? throw new InvalidOperationException("El usuario no pertenece a ninguna organización"),
                StartTime = start,
                EndTime = end,
                DurationMin = Durations.RoundedMinutes(start, end),
                Description = dto.Description,
                Type = EntryType.Work,
                ProjectId = dto.ProjectId,
                ActivityId = dto.ActivityId,
                CreatedAt = now,
                UpdatedAt = now
            };

            await _repo.AddAsync(entry);
            await AuditAsync(owner, entry, TimeEntryAudit.Created, reason, null, Snapshot(entry), approvedBy);
            return ToVm(entry);
        }

        // Crea una entrada de tiempo manual (con inicio y fin explícitos).
        public async Task<EntryVm> CreateManualAsync(Guid userId, CreateManualEntryDto dto) {
            await ValidateManualAsync(userId, dto);
            var owner = await _users.GetByIdAsync(userId) ?? throw new UnauthorizedException();
            return await ApplyManualAsync(owner, dto, string.IsNullOrWhiteSpace(dto.Reason) ? null : dto.Reason.Trim());
        }

        public async Task<EntryVm> StopAsync(Guid userId, StopEntryDto dto) {
            // Cierra la entrada activa sea del tipo que sea (trabajo o pausa),
            // para poder detener el cronómetro también estando en pausa.
            var entry = await _repo.GetActiveByUserAsync(userId);
            if (entry == null || entry.Id != dto.Id)
                throw new InvalidOperationException("No hay entrada activa");

            entry.EndTime = DateTime.UtcNow;
            entry.DurationMin = Durations.RoundedMinutes(entry.StartTime, entry.EndTime.Value);
            entry.UpdatedAt = DateTime.UtcNow;

            await _repo.UpdateAsync(entry);

            await _hub.Clients.User(userId.ToString())
                      .SendAsync("TimerStopped", entry.Id, entry.DurationMin);
            await TeamStatusEvents.NotifyAsync(_hub, entry.OrganizationId);

            return ToVm(entry);
        }

        public async Task<EntryVm> PauseAsync(Guid userId) {
            // 1. Cerrar entrada de trabajo activa
            var workEntry = await _repo.GetRunningAsync(userId, EntryType.Work) ?? throw new ConflictException("No hay trabajo activo para pausar");
            workEntry.EndTime = DateTime.UtcNow;
            workEntry.DurationMin = Durations.RoundedMinutes(workEntry.StartTime, workEntry.EndTime.Value);
            await _repo.UpdateAsync(workEntry);

            // 2. Iniciar automáticamente entrada de pausa
            var breakEntry = new TimeEntry {
                UserId = userId,
                OrganizationId = workEntry.OrganizationId,
                StartTime = DateTime.UtcNow,
                Type = EntryType.Break,
                Description = "Pausa automática",
                CreatedAt = DateTime.UtcNow
            };
            await _repo.AddAsync(breakEntry);

            await _hub.Clients.User(userId.ToString()).SendAsync("TimerPaused", ToVm(workEntry), ToVm(breakEntry));
            await TeamStatusEvents.NotifyAsync(_hub, workEntry.OrganizationId);
            return ToVm(breakEntry);
        }

        public async Task<EntryVm> ResumeAsync(Guid userId) {
            // 1. Cerrar pausa activa
            var breakEntry = await _repo.GetRunningAsync(userId, EntryType.Break);
            if (breakEntry == null) throw new ConflictException("No hay pausa activa");

            breakEntry.EndTime = DateTime.UtcNow;
            breakEntry.DurationMin = Durations.RoundedMinutes(breakEntry.StartTime, breakEntry.EndTime.Value);
            await _repo.UpdateAsync(breakEntry);

            // 2. Iniciar automáticamente trabajo, continuando el proyecto y la tarea del tramo
            //    anterior a la pausa (si no, todo lo trabajado tras una pausa caía en «Otros»).
            var previous = (await _repo.ListAsync(userId, breakEntry.StartTime.AddDays(-2), breakEntry.StartTime))
                .FirstOrDefault(e => e.Type == EntryType.Work && e.EndTime.HasValue && e.StartTime <= breakEntry.StartTime);
            var now = DateTime.UtcNow;
            var workEntry = new TimeEntry {
                UserId = userId,
                OrganizationId = breakEntry.OrganizationId,
                StartTime = now,
                Type = EntryType.Work,
                Description = previous?.Description ?? "Trabajo reanudado",
                ProjectId = previous?.ProjectId,
                ActivityId = previous?.ActivityId,
                CreatedAt = now,
                UpdatedAt = now
            };
            await _repo.AddAsync(workEntry);

            await _hub.Clients.User(userId.ToString()).SendAsync("TimerResumed", ToVm(breakEntry), ToVm(workEntry));
            await TeamStatusEvents.NotifyAsync(_hub, workEntry.OrganizationId);
            return ToVm(workEntry);
        }

        public async Task<IReadOnlyList<EntryVm>> ListAsync(Guid userId, DateTime from, DateTime to)
            => (await _repo.ListAsync(userId, from, to)).Select(ToVm).ToList();

        private static EntryVm ToVm(TimeEntry e)
            => new(e.Id, e.StartTime, e.EndTime, e.DurationMin, e.Description, e.Type, e.ProjectId, e.ActivityId);
    }
}

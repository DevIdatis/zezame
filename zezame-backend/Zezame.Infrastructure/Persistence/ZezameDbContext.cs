using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Zezame.Domain.Base;
using Zezame.Domain.Entities;
using Zezame.Domain.Interfaces;

namespace Zezame.Infrastructure.Persistence {
    public class ZezameDbContext : DbContext {
        private readonly ITenantContext _tenant;

        public DbSet<Organization> Organizations => Set<Organization>();
        public DbSet<User> Users => Set<User>();
        public DbSet<Project> Projects => Set<Project>();
        public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
        public DbSet<Activity> Activities => Set<Activity>();
        public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
        public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
        public DbSet<UserToken> UserTokens => Set<UserToken>();
        public DbSet<Invitation> Invitations => Set<Invitation>();
        public DbSet<Notification> Notifications => Set<Notification>();
        public DbSet<Plan> Plans => Set<Plan>();
        public DbSet<Subscription> Subscriptions => Set<Subscription>();
        public DbSet<PlatformAuditLog> PlatformAuditLogs => Set<PlatformAuditLog>();
        public DbSet<TimeEntryAudit> TimeEntryAudits => Set<TimeEntryAudit>();
        public DbSet<TimeCorrectionRequest> TimeCorrectionRequests => Set<TimeCorrectionRequest>();
        public DbSet<UserAvatar> UserAvatars => Set<UserAvatar>();

        public ZezameDbContext(DbContextOptions<ZezameDbContext> options, ITenantContext tenant)
            : base(options) {
            _tenant = tenant;
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder) {
            // EXTENSION uuid-ossp
            modelBuilder.HasPostgresExtension("uuid-ossp");

            modelBuilder.ApplyConfigurationsFromAssembly(typeof(ZezameDbContext).Assembly);

            ConfigurePostgreSQL(modelBuilder);
        }

        private void ConfigurePostgreSQL(ModelBuilder modelBuilder) {
            foreach (var entity in modelBuilder.Model.GetEntityTypes()) {
                entity.SetTableName(entity.GetTableName()?.ToLowerInvariant());

                foreach (var property in entity.GetProperties()) {
                    property.SetColumnName(property.GetColumnName().ToLowerInvariant());
                }
            }

            // Filtro global de borrado lógico (soft-delete): ninguna consulta
            // devuelve registros con IsDeleted = true salvo que se ignore el filtro
            // explícitamente. Todas las entidades son consistentes (comparten IsDeleted),
            // así que los Include() entre ellas no generan avisos de EF.
            // Soft-delete global. Organization, User y ProjectMember NO se filtran por
            // tenant: el login/registro buscan usuarios por email ANTES de autenticar,
            // y la organización se resuelve por su clave.
            modelBuilder.Entity<Organization>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<User>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<ProjectMember>().HasQueryFilter(e => !e.IsDeleted);
            // Los refresh token no se filtran por tenant (el refresh ocurre sin
            // organización resuelta); sí por soft-delete.
            modelBuilder.Entity<RefreshToken>().HasQueryFilter(e => !e.IsDeleted);
            // Los tokens de verificación/reset se usan sin autenticar: sin filtro de tenant.
            modelBuilder.Entity<UserToken>().HasQueryFilter(e => !e.IsDeleted);
            // La aceptación de invitación ocurre sin autenticar (lookup por token): sin
            // filtro de tenant. El aislamiento por organización se aplica en el servicio.
            modelBuilder.Entity<Invitation>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<Notification>().HasQueryFilter(e => !e.IsDeleted);
            // Catálogo global y suscripción (se lee por OrganizationId explícito).
            modelBuilder.Entity<Plan>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<Subscription>().HasQueryFilter(e => !e.IsDeleted);
            modelBuilder.Entity<PlatformAuditLog>().HasQueryFilter(e => !e.IsDeleted);

            // Aislamiento multi-tenant (fail-closed): sin organización resuelta,
            // CurrentOrganizationId es null y estas consultas no devuelven nada.
            modelBuilder.Entity<Project>().HasQueryFilter(
                e => !e.IsDeleted && e.OrganizationId == _tenant.CurrentOrganizationId);
            modelBuilder.Entity<Activity>().HasQueryFilter(
                e => !e.IsDeleted && e.OrganizationId == _tenant.CurrentOrganizationId);
            modelBuilder.Entity<TimeEntry>().HasQueryFilter(
                e => !e.IsDeleted && e.OrganizationId == _tenant.CurrentOrganizationId);
            modelBuilder.Entity<TimeEntryAudit>().HasQueryFilter(
                e => !e.IsDeleted && e.OrganizationId == _tenant.CurrentOrganizationId);
            modelBuilder.Entity<TimeCorrectionRequest>().HasQueryFilter(
                e => !e.IsDeleted && e.OrganizationId == _tenant.CurrentOrganizationId);

            // Índices únicos. BL-37: un mismo email puede tener una cuenta en cada organización
            // (cuentas enlazadas), pero solo una por organización. Los administradores de la
            // plataforma (sin organización) no comparten email: lo comprueba la aplicación.
            modelBuilder.Entity<User>()
                .HasIndex(u => new { u.Email, u.OrganizationId })
                .IsUnique();

            // ===== Relaciones de organización (tenant) =====
            // Restrict en todas: una organización no se borra físicamente mientras
            // tenga datos (se usa borrado lógico). El aislamiento efectivo llega en Fase 3.
            modelBuilder.Entity<User>()
                .HasOne(u => u.Organization)
                .WithMany(o => o.Users)
                .HasForeignKey(u => u.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict); // OrganizationId es nullable (Platform Admin)

            modelBuilder.Entity<Project>()
                .HasOne(p => p.Organization)
                .WithMany(o => o.Projects)
                .HasForeignKey(p => p.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Activity>()
                .HasOne<Organization>()
                .WithMany()
                .HasForeignKey(a => a.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TimeEntry>()
                .HasOne<Organization>()
                .WithMany()
                .HasForeignKey(te => te.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<User>().HasIndex(u => u.OrganizationId);
            modelBuilder.Entity<Project>().HasIndex(p => p.OrganizationId);
            modelBuilder.Entity<Activity>().HasIndex(a => a.OrganizationId);
            modelBuilder.Entity<TimeEntry>().HasIndex(te => te.OrganizationId);

            // Relación User - Project (Owner)
            modelBuilder.Entity<Project>()
                .HasOne(p => p.Owner)
                .WithMany(u => u.OwnedProjects)
                .HasForeignKey(p => p.OwnerId)
                .OnDelete(DeleteBehavior.Restrict); // No borrar usuario si tiene proyectos

            // Relación many-to-many User - Project (Members)
            modelBuilder.Entity<ProjectMember>()
                .HasIndex(pm => new { pm.UserId, pm.ProjectId })
                .IsUnique();

            // Relación Activity - Project
            modelBuilder.Entity<Activity>()
                .HasOne(a => a.Project)
                .WithMany(p => p.Activities)
                .HasForeignKey(a => a.ProjectId)
                .OnDelete(DeleteBehavior.Cascade); // Borrar actividades si se borra proyecto

            // Relación Activity - User (AssignedTo)
            modelBuilder.Entity<Activity>()
                .HasOne(a => a.AssignedTo)
                .WithMany()
                .HasForeignKey(a => a.AssignedToId)
                .OnDelete(DeleteBehavior.SetNull);

            // Relación TimeEntry - User
            modelBuilder.Entity<TimeEntry>()
                .HasOne(te => te.User)
                .WithMany(u => u.TimeEntries)
                .HasForeignKey(te => te.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // Relación TimeEntry - Project
            modelBuilder.Entity<TimeEntry>()
                .HasOne(te => te.Project)
                .WithMany(p => p.TimeEntries)
                .HasForeignKey(te => te.ProjectId)
                .OnDelete(DeleteBehavior.SetNull);

            // Relación TimeEntry - Activity
            modelBuilder.Entity<TimeEntry>()
                .HasOne(te => te.Activity)
                .WithMany(a => a.TimeEntries)
                .HasForeignKey(te => te.ActivityId)
                .OnDelete(DeleteBehavior.SetNull);

            // Índices para consultas frecuentes (performance)
            modelBuilder.Entity<TimeEntry>()
                .HasIndex(te => new { te.UserId, te.StartTime });

            modelBuilder.Entity<TimeEntry>()
                .HasIndex(te => new { te.UserId, te.Type, te.EndTime })
                .HasFilter("\"endtime\" IS NULL"); // Solo entradas activas

            modelBuilder.Entity<Activity>()
                .HasIndex(a => new { a.ProjectId, a.Status });

            modelBuilder.Entity<ProjectMember>()
                .HasIndex(pm => pm.ProjectId);

            // Refresh tokens
            modelBuilder.Entity<RefreshToken>()
                .HasOne(rt => rt.User)
                .WithMany()
                .HasForeignKey(rt => rt.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RefreshToken>()
                .Property(rt => rt.TokenHash)
                .HasMaxLength(128)
                .IsRequired();

            modelBuilder.Entity<RefreshToken>()
                .HasIndex(rt => rt.TokenHash)
                .IsUnique();
            // BL-36: cada petición comprueba que su sesión sigue abierta.
            modelBuilder.Entity<RefreshToken>()
                .HasIndex(rt => new { rt.SessionId, rt.UserId });

            // IsActive por defecto true: las filas existentes quedan activas al migrar.
            modelBuilder.Entity<User>().Property(u => u.IsActive).HasDefaultValue(true);
            modelBuilder.Entity<Organization>().Property(o => o.IsActive).HasDefaultValue(true);

            // EmailConfirmed por defecto true: los usuarios existentes se consideran
            // verificados; los nuevos registros insertan false explícitamente.
            modelBuilder.Entity<User>().Property(u => u.EmailConfirmed).HasDefaultValue(true);

            // Tokens de usuario (verificación de email / reset de contraseña)
            modelBuilder.Entity<UserToken>()
                .HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<UserToken>()
                .Property(t => t.TokenHash)
                .HasMaxLength(128)
                .IsRequired();

            modelBuilder.Entity<UserToken>()
                .HasIndex(t => new { t.Purpose, t.TokenHash });

            // Invitaciones
            modelBuilder.Entity<Invitation>()
                .HasOne(i => i.Organization)
                .WithMany()
                .HasForeignKey(i => i.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Invitation>()
                .Property(i => i.Email).HasMaxLength(120).IsRequired();
            modelBuilder.Entity<Invitation>()
                .Property(i => i.TokenHash).HasMaxLength(128).IsRequired();
            modelBuilder.Entity<Invitation>()
                .HasIndex(i => i.TokenHash).IsUnique();
            modelBuilder.Entity<Invitation>()
                .HasIndex(i => new { i.OrganizationId, i.Email, i.Status });

            // Relación Notification - User
            modelBuilder.Entity<Notification>()
                .HasOne(n => n.User)
                .WithMany()
                .HasForeignKey(n => n.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Notification>()
                .HasIndex(n => new { n.UserId, n.IsRead });
            modelBuilder.Entity<Notification>().Property(n => n.Link).HasMaxLength(300);

            ConfigureBilling(modelBuilder);

            // Auditoría de la administración de plataforma (Fase 9). Sin FKs: el registro
            // debe sobrevivir aunque el actor o la organización cambien.
            var audit = modelBuilder.Entity<PlatformAuditLog>();
            audit.Property(a => a.ActorEmail).HasMaxLength(256).IsRequired();
            audit.Property(a => a.Action).HasMaxLength(60).IsRequired();
            audit.Property(a => a.Summary).HasMaxLength(500);
            audit.Property(a => a.Reason).HasMaxLength(500);
            audit.HasIndex(a => new { a.OrganizationId, a.CreatedAt });
            audit.HasIndex(a => a.CreatedAt);

            // Historial de cambios en registros de tiempo (BL-11). Sin FKs, como la auditoría
            // de plataforma: debe sobrevivir al registro borrado y a cambios del actor.
            var timeAudit = modelBuilder.Entity<TimeEntryAudit>();
            timeAudit.Property(a => a.ActorName).HasMaxLength(200).IsRequired();
            timeAudit.Property(a => a.Action).HasMaxLength(30).IsRequired();
            timeAudit.Property(a => a.Reason).HasMaxLength(500);
            timeAudit.Property(a => a.Before).HasMaxLength(2000);
            timeAudit.Property(a => a.After).HasMaxLength(2000);
            timeAudit.HasIndex(a => new { a.TimeEntryId, a.CreatedAt });
            timeAudit.HasIndex(a => new { a.OrganizationId, a.UserId, a.CreatedAt });
            timeAudit.Property(a => a.ApprovedByName).HasMaxLength(200);

            // Correcciones pendientes de aprobación (BL-30). Sin FKs por la misma razón.
            var correction = modelBuilder.Entity<TimeCorrectionRequest>();
            correction.ToTable("time_correction_requests");
            correction.Property(r => r.Kind).HasMaxLength(10).IsRequired();
            correction.Property(r => r.Status).HasMaxLength(12).IsRequired();
            correction.Property(r => r.Description).HasMaxLength(1000);
            correction.Property(r => r.Before).HasMaxLength(2000);
            correction.Property(r => r.Reason).HasMaxLength(500);
            correction.Property(r => r.ReviewComment).HasMaxLength(500);
            correction.HasIndex(r => new { r.OrganizationId, r.Status, r.CreatedAt });
            correction.HasIndex(r => new { r.UserId, r.CreatedAt });
            correction.HasIndex(r => r.TimeEntryId);

            // Fotos de perfil (BL-34). Se leen sin sesión por su clave: sin filtro de tenant.
            // Sin FK a users (como las demás tablas con filtro): la baja borra la foto.
            var avatar = modelBuilder.Entity<UserAvatar>();
            avatar.ToTable("user_avatars");
            avatar.HasKey(a => a.Key);
            avatar.Property(a => a.Key).HasMaxLength(40);
            avatar.Property(a => a.ContentType).HasMaxLength(20).IsRequired();
            avatar.HasIndex(a => a.UserId).IsUnique();
            modelBuilder.Entity<User>().Property(u => u.AvatarKey).HasMaxLength(40);
        }

        // ===== Planes y suscripciones (Fase 7) =====
        private static void ConfigureBilling(ModelBuilder modelBuilder) {
            var plan = modelBuilder.Entity<Plan>();
            plan.Property(p => p.Code).HasMaxLength(30).IsRequired();
            plan.HasIndex(p => p.Code).IsUnique();
            plan.Property(p => p.Name).HasMaxLength(60).IsRequired();
            plan.Property(p => p.Description).HasMaxLength(300).IsRequired();
            plan.Property(p => p.MonthlyPrice).HasPrecision(10, 2);
            plan.Property(p => p.YearlyPrice).HasPrecision(10, 2);
            plan.Property(p => p.Currency).HasMaxLength(3).IsRequired();
            plan.Ignore(p => p.IsFree);

            // Catálogo (decisión 2026-12-09). Precios sin IVA, solo mensuales; deben coincidir
            // con los productos de Stripe configurados en Stripe:Products.
            var seededAt = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);
            plan.HasData(
                new Plan {
                    Id = PlanIds.Free, Code = Plan.FreeCode, Name = "Gratis",
                    Description = "Para equipos pequeños que empiezan a medir su tiempo.",
                    IsPerSeat = false, MaxSeats = 5, MonthlyPrice = 0m, YearlyPrice = null,
                    SortOrder = 0, CreatedAt = seededAt
                },
                new Plan {
                    Id = PlanIds.Starter, Code = Plan.StarterCode, Name = "Starter",
                    Description = "Para equipos que crecen: paga solo por cada persona.",
                    IsPerSeat = true, MaxSeats = 25, MonthlyPrice = 1.23m, YearlyPrice = null,
                    SortOrder = 1, CreatedAt = seededAt
                },
                new Plan {
                    Id = PlanIds.Business, Code = Plan.BusinessCode, Name = "Business",
                    Description = "Para organizaciones grandes, sin límite de personas.",
                    IsPerSeat = true, MaxSeats = null, MonthlyPrice = 2.45m, YearlyPrice = null,
                    SortOrder = 2, CreatedAt = seededAt
                });

            var sub = modelBuilder.Entity<Subscription>();
            sub.HasOne(s => s.Organization)
                .WithOne(o => o.Subscription)
                .HasForeignKey<Subscription>(s => s.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            sub.HasIndex(s => s.OrganizationId).IsUnique();
            sub.HasOne(s => s.Plan)
                .WithMany()
                .HasForeignKey(s => s.PlanId)
                .OnDelete(DeleteBehavior.Restrict);
            sub.Property(s => s.ExternalCustomerId).HasMaxLength(100);
            sub.Property(s => s.ExternalSubscriptionId).HasMaxLength(100);
            sub.HasIndex(s => s.ExternalSubscriptionId);
        }

        public override int SaveChanges() {
            foreach (var entry in ChangeTracker.Entries<TimeEntry>()) {
                if (entry.State == EntityState.Added)
                    entry.Entity.CreatedAt = DateTime.UtcNow;

                if (entry.State == EntityState.Modified)
                    entry.Entity.UpdatedAt = DateTime.UtcNow;
            }

            return base.SaveChanges();
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) {
            var entries = ChangeTracker.Entries<BaseEntity>();
            foreach (var entry in entries) {
                if (entry.State == EntityState.Modified) {
                    entry.Entity.UpdatedAt = DateTime.UtcNow;
                }
            }
            return base.SaveChangesAsync(cancellationToken);
        }
    }
}

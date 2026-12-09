using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Zezame.Domain.Entities;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Migrator;

/// <summary>
/// Crea un administrador de plataforma (sin organización). Es la única forma de crearlo:
/// no hay endpoint, para que no se pueda escalar privilegios desde la API.
/// No modifica usuarios existentes: un email que ya pertenece a una organización no se
/// puede convertir en administrador de plataforma (modelo de organización única, D1).
/// </summary>
public static class PlatformAdminCommand {
    public static async Task<int> RunAsync(ZezameDbContext db, string? email, string? name, string? password) {
        email = email?.Trim().ToLowerInvariant();
        name = name?.Trim();
        if (string.IsNullOrEmpty(email) || !MailAddress.TryCreate(email, out _)) {
            Console.Error.WriteLine("Indica un email válido con --email.");
            return 2;
        }
        if (string.IsNullOrEmpty(name)) {
            Console.Error.WriteLine("Indica el nombre con --name.");
            return 2;
        }
        if (password is null || password.Length < 12 || !Regex.IsMatch(password, "[A-Z]")
            || !Regex.IsMatch(password, "[a-z]") || !Regex.IsMatch(password, "[0-9]")) {
            Console.Error.WriteLine(
                "Define ZEZAME_PLATFORM_ADMIN_PASSWORD con al menos 12 caracteres, una mayúscula, una minúscula y un número.");
            return 2;
        }

        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        if (pending.Count > 0) {
            Console.Error.WriteLine($"Hay {pending.Count} migraciones pendientes. Aplícalas antes (ejecuta el Migrator sin comando).");
            return 1;
        }

        var existing = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email.ToLower() == email);
        if (existing is not null) {
            if (existing.IsPlatformAdmin && !existing.IsDeleted) {
                Console.WriteLine($"{email} ya es administrador de plataforma. No se ha cambiado nada.");
                return 0;
            }
            Console.Error.WriteLine(
                $"{email} ya existe como usuario de una organización (o eliminado). No se modifica: usa otro email.");
            return 1;
        }

        db.Users.Add(new User {
            Email = email,
            FullName = name,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            IsPlatformAdmin = true,
            IsActive = true,
            EmailConfirmed = true,
            OrganizationId = null,
        });
        await db.SaveChangesAsync();
        Console.WriteLine($"Administrador de plataforma creado: {email}");
        return 0;
    }
}

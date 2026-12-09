using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Zezame.Domain.Interfaces;
using Zezame.Infrastructure.Persistence;
using Zezame.Migrator;

// Uso:
//   dotnet run --project Zezame.Migrator                              → aplica las migraciones pendientes
//   dotnet run --project Zezame.Migrator -- create-platform-admin --email admin@x.com --name "Nombre"
//       La contraseña se lee de la variable de entorno ZEZAME_PLATFORM_ADMIN_PASSWORD (nunca por argumento,
//       para que no quede en el historial del shell).

var command = args.FirstOrDefault(a => !a.StartsWith('-') && !a.Contains('='));
var builder = Host.CreateApplicationBuilder(args.Where(a => a != command).ToArray());

var connectionString = builder.Configuration["ConnectionStrings:Default"]
    ?? throw new InvalidOperationException(
        "Falta la cadena de conexión 'Default'. Defínela como variable de entorno.");

builder.Services.AddDbContext<ZezameDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddScoped<ITenantContext, DesignTimeTenantContext>();

using var host = builder.Build();
using var scope = host.Services.CreateScope();

var db = scope.ServiceProvider.GetRequiredService<ZezameDbContext>();
var target = new NpgsqlConnectionStringBuilder(connectionString);
Console.WriteLine($"Base de datos: {target.Host}:{target.Port}/{target.Database} (usuario {target.Username})");

switch (command) {
    case null:
        Console.WriteLine("Aplicando migraciones pendientes...");
        await db.Database.MigrateAsync();
        Console.WriteLine("Migraciones aplicadas correctamente.");
        return 0;

    case "create-platform-admin":
        return await PlatformAdminCommand.RunAsync(db,
            builder.Configuration["email"],
            builder.Configuration["name"],
            Environment.GetEnvironmentVariable("ZEZAME_PLATFORM_ADMIN_PASSWORD"));

    default:
        Console.Error.WriteLine($"Comando desconocido: {command}. Disponibles: (ninguno) | create-platform-admin");
        return 2;
}

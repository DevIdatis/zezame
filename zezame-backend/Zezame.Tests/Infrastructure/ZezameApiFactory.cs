using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;
using Zezame.Api.Billing;
using Zezame.Api.Email;
using Zezame.Infrastructure.Persistence;

namespace Zezame.Tests.Infrastructure {
    /// <summary>
    /// API real (pipeline completo: JWT, middleware de tenant, policies, validación)
    /// sobre un PostgreSQL DESECHABLE levantado con Testcontainers. Nunca usa la base
    /// de datos de desarrollo. Las migraciones EF se aplican al arrancar, así que
    /// también quedan verificadas.
    /// </summary>
    public sealed class ZezameApiFactory : WebApplicationFactory<Program>, IAsyncLifetime {
        public const string JwtKey = "clave-de-test-solo-para-integracion-0123456789";

        private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("zezame_test")
            .WithUsername("test")
            .WithPassword("test")
            .Build();

        public const string WebhookSecret = "whsec_test_solo_para_integracion";

        public CapturingEmailSender Emails { get; } = new();
        public FakePaymentGateway Payments { get; } = new(WebhookSecret);

        public async Task InitializeAsync() {
            await _db.StartAsync();

            // Program lee la configuración al construir el host: se pasa por variables de entorno.
            Environment.SetEnvironmentVariable("ConnectionStrings__Default", _db.GetConnectionString());
            Environment.SetEnvironmentVariable("Jwt__Key", JwtKey);
            Environment.SetEnvironmentVariable("Email__Provider", "Log");
            Environment.SetEnvironmentVariable("RateLimiting__AuthPermitLimit", "100000");
            Environment.SetEnvironmentVariable("RateLimiting__ApiPermitLimit", "100000");
            Environment.SetEnvironmentVariable("FrontendUrl", "http://localhost:4200");
            // Pagos: pasarela falsa (sin red), con verificación de firma real de Stripe.
            Environment.SetEnvironmentVariable("Stripe__SecretKey", "sk_test_falsa");
            Environment.SetEnvironmentVariable("Stripe__WebhookSecret", WebhookSecret);
            Environment.SetEnvironmentVariable("Stripe__Products__starter", FakePaymentGateway.StarterProduct);
            Environment.SetEnvironmentVariable("Stripe__Products__business", FakePaymentGateway.BusinessProduct);

            using var scope = Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ZezameDbContext>().Database.MigrateAsync();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder) {
            builder.UseEnvironment("Testing");
            builder.ConfigureTestServices(services => {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(Emails);
                services.RemoveAll<IPaymentGateway>();
                services.AddSingleton<IPaymentGateway>(Payments);
            });
        }

        /// <summary>DbContext sin tenant (para preparar/inspeccionar datos con IgnoreQueryFilters).</summary>
        public async Task WithDbAsync(Func<ZezameDbContext, Task> action) {
            using var scope = Services.CreateScope();
            await action(scope.ServiceProvider.GetRequiredService<ZezameDbContext>());
        }

        public new async Task DisposeAsync() {
            await base.DisposeAsync();
            await _db.DisposeAsync();
        }
    }

    /// <summary>Guarda los emails "enviados" para que los tests lean los enlaces.</summary>
    public sealed class CapturingEmailSender : IEmailSender {
        private readonly ConcurrentQueue<OutgoingEmail> _sent = new();
        public bool Fail { get; set; }

        public Task SendAsync(OutgoingEmail email, CancellationToken ct = default) {
            if (Fail) throw new InvalidOperationException("Proveedor de email caído (simulado)");
            _sent.Enqueue(email);
            return Task.CompletedTask;
        }

        public IReadOnlyList<OutgoingEmail> To(string address)
            => _sent.Where(e => e.To.Equals(address, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    [CollectionDefinition(Name)]
    public sealed class ApiCollection : ICollectionFixture<ZezameApiFactory> {
        public const string Name = "api";
    }
}

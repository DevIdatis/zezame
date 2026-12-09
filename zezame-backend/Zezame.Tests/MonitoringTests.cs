using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Zezame.Api.Email;
using Zezame.Api.Monitoring;
using Zezame.Tests.Infrastructure;

namespace Zezame.Tests {
    /// <summary>BL-22: comprobaciones de salud, aviso de emails fallidos y proxy inverso.</summary>
    [Collection(ApiCollection.Name)]
    public class MonitoringTests(ZezameApiFactory factory) {
        [Fact]
        public async Task Health_endpoints_are_public_and_report_database_and_email() {
            var client = factory.CreateClient();

            var live = await client.GetAsync("/health/live");
            Assert.Equal(HttpStatusCode.OK, live.StatusCode);
            Assert.Equal("Healthy", JsonDocument.Parse(await live.Content.ReadAsStringAsync()).RootElement.GetProperty("status").GetString());

            var ready = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
            Assert.Equal("no-store", ready.Headers.CacheControl?.ToString());
            var checks = JsonDocument.Parse(await ready.Content.ReadAsStringAsync()).RootElement.GetProperty("checks");
            Assert.Equal("Healthy", checks.GetProperty("database").GetProperty("status").GetString());
            Assert.True(checks.TryGetProperty("email", out _));
        }

        private sealed class FlakySender : IEmailSender {
            public bool Fail;
            public Task SendAsync(OutgoingEmail email, CancellationToken ct = default)
                => Fail ? throw new HttpRequestException("caído") : Task.CompletedTask;
        }

        [Fact]
        public async Task A_failed_email_degrades_health_until_the_next_successful_send() {
            var monitor = new EmailDeliveryMonitor(TimeProvider.System);
            var inner = new FlakySender();
            var sender = new MonitoredEmailSender(inner, monitor, NullLogger<MonitoredEmailSender>.Instance);
            var check = new EmailHealthCheck(monitor);
            var mail = new OutgoingEmail("lucia@zezame.test", "Recupera tu contraseña", "<p>x</p>", "x");

            Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext())).Status);

            inner.Fail = true;
            await Assert.ThrowsAsync<HttpRequestException>(() => sender.SendAsync(mail));
            var degraded = await check.CheckHealthAsync(new HealthCheckContext());
            Assert.Equal(HealthStatus.Degraded, degraded.Status);
            Assert.Contains("HttpRequestException", degraded.Description);
            Assert.Equal(1L, degraded.Data["failed"]);
            // Ni destinatario ni asunto en el estado expuesto.
            Assert.DoesNotContain(degraded.Data.Values, v => v.ToString()!.Contains("lucia"));

            inner.Fail = false;
            await sender.SendAsync(mail);
            Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext())).Status);
            Assert.Equal(1, monitor.Sent);
        }

        private static IConfiguration Config(params (string Key, string Value)[] values)
            => new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

        [Fact]
        public void Reverse_proxy_is_trusted_only_when_configured() {
            Assert.Null(ReverseProxySettings.Build(Config()));

            var options = ReverseProxySettings.Build(Config(
                ("ReverseProxy:KnownProxies", "10.0.0.5"),
                ("ReverseProxy:KnownNetworks", "172.18.0.0/16, 192.168.1.0/24")))!;
            Assert.Equal(new[] { IPAddress.Parse("10.0.0.5") }, options.KnownProxies);
            Assert.Equal(2, options.KnownNetworks.Count);
            Assert.Equal(1, options.ForwardLimit);

            Assert.Throws<InvalidOperationException>(() => ReverseProxySettings.Build(Config(("ReverseProxy:KnownNetworks", "red-interna"))));
            Assert.Throws<InvalidOperationException>(() => ReverseProxySettings.Build(Config(("ReverseProxy:KnownProxies", "proxy.local"))));
        }
    }
}

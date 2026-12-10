using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-29 (FB-15): estado del equipo en tiempo real. Lo ven los responsables con las reglas
    /// de los informes; los cambios llegan por SignalR solo a los responsables de la misma
    /// organización, y el aviso no lleva datos.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class TeamStatusTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private static async Task<JsonElement> StatusOf(Session viewer, Guid userId) {
            var list = await Body(await viewer.Client.GetAsync("/api/team/status"));
            return list.EnumerateArray().Single(p => p.GetProperty("userId").GetGuid() == userId);
        }

        private static async Task<Guid[]> VisibleIds(Session viewer)
            => (await Body(await viewer.Client.GetAsync("/api/team/status")))
                .EnumerateArray().Select(p => p.GetProperty("userId").GetGuid()).ToArray();

        private async Task<HubConnection> ConnectAsync(Session who, Action onChanged) {
            var hub = new HubConnectionBuilder()
                .WithUrl(new Uri(factory.Server.BaseAddress, "/timeHub"), o => {
                    o.Transports = HttpTransportType.LongPolling;
                    o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                    o.AccessTokenProvider = () => Task.FromResult<string?>(who.AccessToken);
                })
                .Build();
            hub.On("TeamStatusChanged", onChanged);
            await hub.StartAsync();
            return hub;
        }

        [Fact]
        public async Task Shows_working_paused_and_idle_with_project_task_and_since() {
            var owner = await _api.RegisterOwnerAsync();
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var projectId = (await Body(await owner.Client.PostAsJsonAsync("/api/projects", new { name = "Campaña Ñandú" })))
                .GetProperty("id").GetGuid();
            await EnsureOk(await owner.Client.PostAsync($"/api/projects/{projectId}/members/{employee.UserId}", null));
            var activityId = (await Body(await owner.Client.PostAsJsonAsync("/api/activities",
                new { name = "Diseño", projectId, assignedToId = employee.UserId }))).GetProperty("id").GetGuid();

            // Sin actividad todavía.
            var idle = await StatusOf(owner, employee.UserId);
            Assert.Equal("idle", idle.GetProperty("state").GetString());
            Assert.Equal(JsonValueKind.Null, idle.GetProperty("since").ValueKind);

            // Trabajando.
            var before = DateTime.UtcNow.AddSeconds(-2);
            var started = await Body(await employee.Client.PostAsJsonAsync("/api/timeEntries/start",
                new { description = "Diseño", projectId, activityId }));
            var working = await StatusOf(owner, employee.UserId);
            Assert.Equal("working", working.GetProperty("state").GetString());
            Assert.Equal("Campaña Ñandú", working.GetProperty("projectName").GetString());
            Assert.Equal("Diseño", working.GetProperty("activityName").GetString());
            Assert.True(working.GetProperty("since").GetDateTime().ToUniversalTime() >= before);

            // En pausa (sin proyecto: es la pausa la que está abierta).
            await EnsureOk(await employee.Client.PostAsync("/api/timeEntries/pause", null));
            var paused = await StatusOf(owner, employee.UserId);
            Assert.Equal("paused", paused.GetProperty("state").GetString());
            Assert.Equal(JsonValueKind.Null, paused.GetProperty("projectName").ValueKind);

            // Detenido: sin actividad, con la hora del último registro.
            var active = await Body(await employee.Client.PostAsync("/api/timeEntries/resume", null));
            await EnsureOk(await employee.Client.PatchAsJsonAsync("/api/timeEntries/stop", new { id = active.GetProperty("id").GetGuid() }));
            var stopped = await StatusOf(owner, employee.UserId);
            Assert.Equal("idle", stopped.GetProperty("state").GetString());
            Assert.True(stopped.GetProperty("lastActivityAt").GetDateTime().ToUniversalTime() >= before);
            _ = started;
        }

        [Fact]
        public async Task Employees_cannot_see_it_and_managers_only_see_their_teammates() {
            var owner = await _api.RegisterOwnerAsync();
            var manager = await _api.AddMemberAsync(owner, "Manager");
            var mate = await _api.AddMemberAsync(owner, "Employee");
            var stranger = await _api.AddMemberAsync(owner, "Employee");
            var projectId = (await Body(await owner.Client.PostAsJsonAsync("/api/projects", new { name = "Compartido" })))
                .GetProperty("id").GetGuid();
            await EnsureOk(await owner.Client.PostAsync($"/api/projects/{projectId}/members/{manager.UserId}", null));
            await EnsureOk(await owner.Client.PostAsync($"/api/projects/{projectId}/members/{mate.UserId}", null));

            AssertStatus(HttpStatusCode.Forbidden, await mate.Client.GetAsync("/api/team/status"));

            var seenByManager = await VisibleIds(manager);
            Assert.Contains(mate.UserId, seenByManager);
            Assert.DoesNotContain(stranger.UserId, seenByManager);
            Assert.Contains(stranger.UserId, await VisibleIds(owner));
        }

        [Fact]
        public async Task Another_organization_never_sees_anyone()
        {
            var ownerA = await _api.RegisterOwnerAsync();
            var employeeA = await _api.AddMemberAsync(ownerA, "Employee");
            var ownerB = await _api.RegisterOwnerAsync();
            var seenByB = await VisibleIds(ownerB);
            Assert.DoesNotContain(employeeA.UserId, seenByB);
            Assert.DoesNotContain(ownerA.UserId, seenByB);
        }

        [Fact]
        public async Task Changes_reach_only_the_leads_of_the_same_organization_within_seconds() {
            var ownerA = await _api.RegisterOwnerAsync();
            var employeeA = await _api.AddMemberAsync(ownerA, "Employee");
            var colleagueA = await _api.AddMemberAsync(ownerA, "Employee");
            var ownerB = await _api.RegisterOwnerAsync();

            var leadA = new SemaphoreSlim(0);
            int leadACount = 0, colleagueCount = 0, otherOrgCount = 0;
            await using var hubLeadA = await ConnectAsync(ownerA, () => { Interlocked.Increment(ref leadACount); leadA.Release(); });
            await using var hubColleague = await ConnectAsync(colleagueA, () => Interlocked.Increment(ref colleagueCount));
            await using var hubB = await ConnectAsync(ownerB, () => Interlocked.Increment(ref otherOrgCount));

            await EnsureOk(await employeeA.Client.PostAsJsonAsync("/api/timeEntries/start", new { description = "Atención" }));
            Assert.True(await leadA.WaitAsync(TimeSpan.FromSeconds(5)), "El responsable de A no recibió el aviso en 5 s.");
            await EnsureOk(await employeeA.Client.PostAsync("/api/timeEntries/pause", null));
            Assert.True(await leadA.WaitAsync(TimeSpan.FromSeconds(5)), "La pausa no se avisó en 5 s.");

            // Margen para que un aviso indebido tuviera tiempo de llegar.
            await Task.Delay(1500);
            Assert.Equal(0, colleagueCount); // un Employee no recibe el estado de los demás
            Assert.Equal(0, otherOrgCount);  // B nunca recibe eventos de A
            Assert.True(leadACount >= 2);
        }
    }
}

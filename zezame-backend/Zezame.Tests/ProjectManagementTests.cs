using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// Cada proyecto dice si quien lo pide puede gestionarlo (la interfaz oculta borrar y editar a
    /// quien no), y su fecha de finalización se puede cambiar y quitar al editarlo.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class ProjectManagementTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private static async Task<JsonElement> FindAsync(Session who, Guid projectId) {
            var list = await Body(await who.Client.GetAsync("/api/projects"));
            return list.EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == projectId);
        }

        [Fact]
        public async Task CanManage_matches_who_may_edit_and_delete() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var admin = await _api.AddMemberAsync(owner, "Admin");
            var manager = await _api.AddMemberAsync(owner, "Manager");
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var project = await Body(await owner.Client.PostAsJsonAsync("/api/projects", new { name = "Web Ñandú" }));
            Assert.True(project.GetProperty("canManage").GetBoolean());
            var id = project.GetProperty("id").GetGuid();
            foreach (var m in new[] { manager, employee })
                await EnsureOk(await owner.Client.PostAsync($"/api/projects/{id}/members/{m.UserId}", null));

            Assert.True((await FindAsync(owner, id)).GetProperty("canManage").GetBoolean());
            Assert.True((await FindAsync(admin, id)).GetProperty("canManage").GetBoolean());
            Assert.True((await FindAsync(manager, id)).GetProperty("canManage").GetBoolean());
            var seenByEmployee = await FindAsync(employee, id);
            Assert.False(seenByEmployee.GetProperty("canManage").GetBoolean());
            Assert.False((await Body(await employee.Client.GetAsync($"/api/projects/{id}"))).GetProperty("canManage").GetBoolean());

            // Lo que dice canManage es lo que la API permite.
            AssertStatus(HttpStatusCode.Forbidden, await employee.Client.DeleteAsync($"/api/projects/{id}"));
            AssertStatus(HttpStatusCode.Forbidden, await employee.Client.PutAsJsonAsync($"/api/projects/{id}", new { name = "Otro" }));
            await EnsureOk(await manager.Client.PutAsJsonAsync($"/api/projects/{id}", new { name = "Web corporativa" }));
        }

        [Fact]
        public async Task The_deadline_can_be_changed_and_removed() {
            var owner = await _api.RegisterOwnerAsync();
            var project = await Body(await owner.Client.PostAsJsonAsync("/api/projects", new { name = "Campaña" }));
            var id = project.GetProperty("id").GetGuid();
            Assert.Equal(JsonValueKind.Null, project.GetProperty("deadline").ValueKind);

            var set = await Body(await owner.Client.PutAsJsonAsync($"/api/projects/{id}", new { deadline = "2027-03-31T00:00:00Z" }));
            Assert.Equal(new DateTime(2027, 3, 31), set.GetProperty("deadline").GetDateTime().Date);

            // Sin deadline en la petición no cambia; con clearDeadline se quita.
            var unchanged = await Body(await owner.Client.PutAsJsonAsync($"/api/projects/{id}", new { name = "Campaña de primavera" }));
            Assert.Equal(new DateTime(2027, 3, 31), unchanged.GetProperty("deadline").GetDateTime().Date);
            var cleared = await Body(await owner.Client.PutAsJsonAsync($"/api/projects/{id}", new { clearDeadline = true }));
            Assert.Equal(JsonValueKind.Null, cleared.GetProperty("deadline").ValueKind);
            Assert.Equal("Campaña de primavera", cleared.GetProperty("name").GetString());
        }
    }
}

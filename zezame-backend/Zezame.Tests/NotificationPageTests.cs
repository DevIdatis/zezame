using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// Página de notificaciones: lista paginada con filtros (sin leer, tipo), enlace a lo que
    /// avisa, marcar como leída o no leída y borrar, de una en una o varias a la vez.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class NotificationPageTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private static async Task<JsonElement> PageAsync(Session who, string query = "")
            => await Body(await who.Client.GetAsync($"/api/notifications/page{query}"));

        private static Guid[] Ids(JsonElement page)
            => page.GetProperty("items").EnumerateArray().Select(n => n.GetProperty("id").GetGuid()).ToArray();

        [Fact]
        public async Task Filters_paginate_and_link_to_what_they_are_about() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 5);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            foreach (var name in new[] { "Web Ñandú", "Campaña" }) {
                var p = await Body(await owner.Client.PostAsJsonAsync("/api/projects", new { name }));
                await EnsureOk(await owner.Client.PostAsync($"/api/projects/{p.GetProperty("id").GetGuid()}/members/{employee.UserId}", null));
            }
            await EnsureOk(await owner.Client.PutAsJsonAsync($"/api/members/{employee.UserId}/role", new { role = "Manager" }));

            var tasks = await PageAsync(employee, "?category=tasks");
            Assert.Equal(2, tasks.GetProperty("total").GetInt32());
            Assert.All(tasks.GetProperty("items").EnumerateArray(), n => {
                Assert.Equal("Tasks", n.GetProperty("category").GetString());
                Assert.Equal("/dashboard/projects", n.GetProperty("link").GetString());
            });
            var team = await PageAsync(employee, "?category=Team");
            Assert.Contains(team.GetProperty("items").EnumerateArray(), n => n.GetProperty("title").GetString() == "Tu rol ha cambiado");

            // Paginación: de la más reciente a la más antigua, sin repetir.
            var all = await PageAsync(employee);
            var total = all.GetProperty("total").GetInt32();
            Assert.True(total >= 3);
            var first = await PageAsync(employee, "?pageSize=2&page=1");
            var second = await PageAsync(employee, "?pageSize=2&page=2");
            Assert.Equal(2, Ids(first).Length);
            Assert.Empty(Ids(first).Intersect(Ids(second)));
            Assert.Equal(total, first.GetProperty("unread").GetInt32());

            AssertStatus(HttpStatusCode.BadRequest, await employee.Client.GetAsync("/api/notifications/page?category=nada"));
        }

        [Fact]
        public async Task Mark_read_unread_and_delete_one_or_many_only_your_own() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 5);
            var employee = await _api.AddMemberAsync(owner, "Employee");
            for (var i = 0; i < 3; i++) {
                var p = await Body(await owner.Client.PostAsJsonAsync("/api/projects", new { name = $"Proyecto {i}" }));
                await EnsureOk(await owner.Client.PostAsync($"/api/projects/{p.GetProperty("id").GetGuid()}/members/{employee.UserId}", null));
            }
            var ids = Ids(await PageAsync(employee, "?category=Tasks"));
            Assert.Equal(3, ids.Length);

            // Varias a la vez como leídas; una vuelve a no leída.
            Assert.Equal(3, await (await employee.Client.PostAsJsonAsync("/api/notifications/bulk", new { action = "read", ids })).Content.ReadFromJsonAsync<int>());
            Assert.Equal(0, (await PageAsync(employee, "?category=Tasks&unread=true")).GetProperty("total").GetInt32());
            AssertStatus(HttpStatusCode.NoContent, await employee.Client.PatchAsync($"/api/notifications/{ids[0]}/unread", null));
            var unread = await PageAsync(employee, "?category=Tasks&unread=true");
            Assert.Equal([ids[0]], Ids(unread));

            // Nadie toca las de otra persona.
            AssertStatus(HttpStatusCode.NotFound, await owner.Client.PatchAsync($"/api/notifications/{ids[0]}/read", null));
            AssertStatus(HttpStatusCode.NotFound, await owner.Client.PatchAsync($"/api/notifications/{ids[0]}/unread", null));
            Assert.Equal(0, await (await owner.Client.PostAsJsonAsync("/api/notifications/bulk", new { action = "delete", ids })).Content.ReadFromJsonAsync<int>());

            // Borrar varias.
            Assert.Equal(2, await (await employee.Client.PostAsJsonAsync("/api/notifications/bulk", new { action = "delete", ids = ids[1..] })).Content.ReadFromJsonAsync<int>());
            Assert.Equal([ids[0]], Ids(await PageAsync(employee, "?category=Tasks")));
            AssertStatus(HttpStatusCode.BadRequest, await employee.Client.PostAsJsonAsync("/api/notifications/bulk", new { action = "archivar", ids }));
        }
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Zezame.Domain.Entities;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>BL-20 (TEST-028): crear, asignar, editar, cambiar de estado y borrar tareas.</summary>
    [Collection(ApiCollection.Name)]
    public class ActivityLifecycleTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        private record Scenario(Session Owner, Session Manager, Session Employee, Session Colleague, Guid ProjectId);

        /// <summary>Proyecto del Owner con un Manager y dos empleadas como miembros.</summary>
        private async Task<Scenario> ScenarioAsync() {
            var owner = await _api.RegisterOwnerAsync(seatLimit: 10);
            var manager = await _api.AddMemberAsync(owner, "Manager");
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var colleague = await _api.AddMemberAsync(owner, "Employee");
            var project = await Body(await owner.Client.PostAsJsonAsync("/api/projects", new { name = "Campaña Ñandú" }));
            var projectId = project.GetProperty("id").GetGuid();
            foreach (var m in new[] { manager, employee, colleague })
                await EnsureOk(await owner.Client.PostAsync($"/api/projects/{projectId}/members/{m.UserId}", null));
            return new Scenario(owner, manager, employee, colleague, projectId);
        }

        private static async Task<JsonElement> CreateTaskAsync(Session who, Guid projectId, string name, Guid? assignedTo = null)
            => await Body(await who.Client.PostAsJsonAsync("/api/activities", new { name, projectId, assignedToId = assignedTo }));

        private static async Task<JsonElement> ProjectAsync(Session who, Guid projectId)
            => await Body(await who.Client.GetAsync($"/api/projects/{projectId}"));

        [Fact]
        public async Task Manager_creates_assigns_and_edits_and_the_assignee_completes_the_task() {
            var s = await ScenarioAsync();

            var task = await CreateTaskAsync(s.Manager, s.ProjectId, "Diseñar cartelería", s.Employee.UserId);
            var id = task.GetProperty("id").GetGuid();
            Assert.Equal("Todo", task.GetProperty("status").GetString());
            Assert.Equal(s.Employee.UserId, task.GetProperty("assignedToId").GetGuid());
            Assert.False(string.IsNullOrEmpty(task.GetProperty("assignedToName").GetString()));
            Assert.Equal("Campaña Ñandú", task.GetProperty("projectName").GetString());

            // La empleada no crea tareas para otras personas (BL-19: solo para sí), y ve las del proyecto.
            AssertStatus(HttpStatusCode.Forbidden, await s.Employee.Client.PostAsJsonAsync("/api/activities", new { name = "X", projectId = s.ProjectId, assignedToId = s.Colleague.UserId }));
            var list = await Body(await s.Employee.Client.GetAsync($"/api/activities/by-project/{s.ProjectId}"));
            Assert.Equal(1, list.GetArrayLength());

            // Edición por el Manager: nombre, descripción, estimación y reasignación.
            var edited = await Body(await s.Manager.Client.PutAsJsonAsync($"/api/activities/{id}", new {
                name = "Diseñar cartelería de Navidad", description = "Formato A3", assignedToId = s.Colleague.UserId, estimatedMinutes = 90,
            }));
            Assert.Equal("Diseñar cartelería de Navidad", edited.GetProperty("name").GetString());
            Assert.Equal("Formato A3", edited.GetProperty("description").GetString());
            Assert.Equal(90, edited.GetProperty("estimatedMinutes").GetInt32());
            Assert.Equal(s.Colleague.UserId, edited.GetProperty("assignedToId").GetGuid());
            Assert.Equal("Campaña Ñandú", edited.GetProperty("projectName").GetString());

            // Ahora la asignada es la compañera: ella cambia el estado; la empleada anterior ya no.
            AssertStatus(HttpStatusCode.Forbidden, await s.Employee.Client.PatchAsJsonAsync($"/api/activities/{id}/status", new { status = "Done" }));
            var inProgress = await Body(await s.Colleague.Client.PatchAsJsonAsync($"/api/activities/{id}/status", new { status = "InProgress" }));
            Assert.Equal("InProgress", inProgress.GetProperty("status").GetString());
            Assert.Equal(0, (await ProjectAsync(s.Owner, s.ProjectId)).GetProperty("progress").GetInt32());

            await EnsureOk(await s.Colleague.Client.PatchAsJsonAsync($"/api/activities/{id}/status", new { status = "done" }));
            var project = await ProjectAsync(s.Owner, s.ProjectId);
            Assert.Equal(100, project.GetProperty("progress").GetInt32());
            Assert.Equal(1, project.GetProperty("tasksCompleted").GetInt32());

            // La persona asignada no edita ni borra: solo cambia el estado.
            AssertStatus(HttpStatusCode.Forbidden, await s.Colleague.Client.PutAsJsonAsync($"/api/activities/{id}", new { name = "Otro" }));
            AssertStatus(HttpStatusCode.Forbidden, await s.Colleague.Client.DeleteAsync($"/api/activities/{id}"));
        }

        [Fact]
        public async Task A_member_creates_tasks_for_herself_but_not_outside_her_projects() {
            var s = await ScenarioAsync();

            // BL-19: desde el temporizador, una empleada del proyecto crea su tarea (sin asignar → para ella).
            var own = await CreateTaskAsync(s.Employee, s.ProjectId, "Preparar el informe");
            Assert.Equal(s.Employee.UserId, own.GetProperty("assignedToId").GetGuid());
            var explicitSelf = await CreateTaskAsync(s.Employee, s.ProjectId, "Revisar textos", s.Employee.UserId);
            Assert.Equal(s.Employee.UserId, explicitSelf.GetProperty("assignedToId").GetGuid());
            var mine = await Body(await s.Employee.Client.GetAsync("/api/activities/my"));
            Assert.Equal(2, mine.GetArrayLength());

            // Puede cambiar el estado de la suya, pero no editarla ni borrarla (eso es de quien gestiona).
            var id = own.GetProperty("id").GetGuid();
            await EnsureOk(await s.Employee.Client.PatchAsJsonAsync($"/api/activities/{id}/status", new { status = "Done" }));
            AssertStatus(HttpStatusCode.Forbidden, await s.Employee.Client.DeleteAsync($"/api/activities/{id}"));

            // Fuera de sus proyectos, nada: ni se confirma que el proyecto exista.
            var other = await Body(await s.Owner.Client.PostAsJsonAsync("/api/projects", new { name = "Privado" }));
            var otherId = other.GetProperty("id").GetGuid();
            AssertStatus(HttpStatusCode.NotFound, await s.Employee.Client.PostAsJsonAsync("/api/activities", new { name = "X", projectId = otherId }));
        }

        [Fact]
        public async Task Cancelled_tasks_do_not_count_for_progress() {
            var s = await ScenarioAsync();
            var ids = new List<Guid>();
            foreach (var name in new[] { "Uno", "Dos", "Tres" })
                ids.Add((await CreateTaskAsync(s.Owner, s.ProjectId, name)).GetProperty("id").GetGuid());

            await EnsureOk(await s.Owner.Client.PatchAsJsonAsync($"/api/activities/{ids[0]}/status", new { status = "Done" }));
            await EnsureOk(await s.Owner.Client.PatchAsJsonAsync($"/api/activities/{ids[1]}/status", new { status = "Cancelled" }));

            var project = await ProjectAsync(s.Owner, s.ProjectId);
            Assert.Equal(2, project.GetProperty("tasksTotal").GetInt32());    // la cancelada no cuenta
            Assert.Equal(1, project.GetProperty("tasksCompleted").GetInt32());
            Assert.Equal(50, project.GetProperty("progress").GetInt32());
        }

        [Fact]
        public async Task Tasks_with_logged_hours_are_cancelled_instead_of_deleted() {
            var s = await ScenarioAsync();
            var withHours = (await CreateTaskAsync(s.Manager, s.ProjectId, "Con horas", s.Employee.UserId)).GetProperty("id").GetGuid();
            var empty = (await CreateTaskAsync(s.Manager, s.ProjectId, "Sin horas")).GetProperty("id").GetGuid();

            await factory.WithDbAsync(async db => {
                db.TimeEntries.Add(new TimeEntry {
                    UserId = s.Employee.UserId, OrganizationId = s.Employee.OrganizationId, Type = EntryType.Work,
                    ProjectId = s.ProjectId, ActivityId = withHours,
                    StartTime = DateTime.UtcNow.AddHours(-2), EndTime = DateTime.UtcNow.AddHours(-1), DurationMin = 60,
                });
                await db.SaveChangesAsync();
            });

            var conflict = await s.Manager.Client.DeleteAsync($"/api/activities/{withHours}");
            AssertStatus(HttpStatusCode.Conflict, conflict);
            Assert.Contains("cancelada", await MessageOf(conflict));

            AssertStatus(HttpStatusCode.NoContent, await s.Manager.Client.DeleteAsync($"/api/activities/{empty}"));
            var list = await Body(await s.Manager.Client.GetAsync($"/api/activities/by-project/{s.ProjectId}"));
            Assert.Equal(1, list.GetArrayLength());
            Assert.Equal(60, list[0].GetProperty("actualMinutes").GetInt32());
            AssertStatus(HttpStatusCode.NotFound, await s.Manager.Client.PatchAsJsonAsync($"/api/activities/{empty}/status", new { status = "Done" }));
        }

        [Fact]
        public async Task Outsiders_get_404_and_invalid_input_400() {
            var s = await ScenarioAsync();
            var id = (await CreateTaskAsync(s.Owner, s.ProjectId, "Privada")).GetProperty("id").GetGuid();

            // Empleada de la organización que no está en el proyecto ni asignada: no la ve.
            var outsider = await _api.AddMemberAsync(s.Owner, "Employee");
            AssertStatus(HttpStatusCode.NotFound, await outsider.Client.PatchAsJsonAsync($"/api/activities/{id}/status", new { status = "Done" }));
            // Otra organización: 404 en todo.
            var stranger = await _api.RegisterOwnerAsync();
            AssertStatus(HttpStatusCode.NotFound, await stranger.Client.PutAsJsonAsync($"/api/activities/{id}", new { name = "Mía" }));
            AssertStatus(HttpStatusCode.NotFound, await stranger.Client.PatchAsJsonAsync($"/api/activities/{id}/status", new { status = "Done" }));
            AssertStatus(HttpStatusCode.NotFound, await stranger.Client.DeleteAsync($"/api/activities/{id}"));

            AssertStatus(HttpStatusCode.BadRequest, await s.Owner.Client.PatchAsJsonAsync($"/api/activities/{id}/status", new { status = "Hecha" }));
            AssertStatus(HttpStatusCode.BadRequest, await s.Owner.Client.PatchAsJsonAsync($"/api/activities/{id}/status", new { status = "2" }));
            AssertStatus(HttpStatusCode.BadRequest, await s.Owner.Client.PutAsJsonAsync($"/api/activities/{id}", new { name = "" }));
            AssertStatus(HttpStatusCode.BadRequest, await s.Owner.Client.PutAsJsonAsync($"/api/activities/{id}", new { name = "Ok", estimatedMinutes = -5 }));
            // Asignar a alguien de otra organización: 404.
            AssertStatus(HttpStatusCode.NotFound, await s.Owner.Client.PutAsJsonAsync($"/api/activities/{id}", new { name = "Ok", assignedToId = stranger.UserId }));
        }
    }
}

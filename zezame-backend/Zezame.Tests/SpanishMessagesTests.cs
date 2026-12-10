using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-26: los mensajes de error llegan en español aunque el servidor corra en inglés
    /// (contenedores Linux con cultura invariante o en-US), incluidos los de validación
    /// automática (FluentValidation) y los de lectura del JSON (model binding).
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class SpanishMessagesTests(ZezameApiFactory factory) : IDisposable {
        private readonly TestApi _api = new(factory);
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture, _uiCulture = CultureInfo.CurrentUICulture;

        private static readonly Regex English = new(
            @"\b(must|should|not be|field|required|value|could not|converted|is not|empty|valid|greater|less|characters|length|Path|JSON|The)\b",
            RegexOptions.IgnoreCase);

        public void Dispose() {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
        }

        private static void ServerInEnglish() {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        }

        private static async Task<System.Text.Json.JsonElement> AssertSpanish400(HttpResponseMessage res) {
            AssertStatus(HttpStatusCode.BadRequest, res);
            var body = await Body(res);
            var message = body.GetProperty("message").GetString()!;
            Assert.DoesNotMatch(English, message);
            if (body.TryGetProperty("errors", out var errors))
                foreach (var field in errors.EnumerateObject())
                    foreach (var e in field.Value.EnumerateArray())
                        Assert.DoesNotMatch(English, e.GetString()!);
            return body;
        }

        [Fact]
        public async Task Validation_messages_are_in_spanish_with_spanish_field_names() {
            ServerInEnglish();
            var res = await _api.Anonymous().PostAsJsonAsync("/api/auth/register",
                new { email = "no-es-un-email", password = "x", fullName = "", organizationName = "" });
            var body = await AssertSpanish400(res);
            var all = body.GetProperty("errors").GetRawText();

            Assert.DoesNotContain("Full Name", all);
            Assert.Contains("nombre", all, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("email", all, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task Unreadable_json_gets_a_spanish_message() {
            ServerInEnglish();
            var owner = await _api.RegisterOwnerAsync();
            // Fecha que no es una fecha: dice qué campo.
            var date = await AssertSpanish400(await owner.Client.PostAsJsonAsync("/api/timeEntries/createManual",
                new { startTime = "no-es-una-fecha", endTime = "2026-11-02T10:00:00Z" }));
            Assert.Equal("«Inicio» no tiene un formato válido.", date.GetProperty("message").GetString());
            // JSON roto.
            var broken = await AssertSpanish400(await owner.Client.PostAsync("/api/projects",
                new StringContent("{\"name\": ", Encoding.UTF8, "application/json")));
            Assert.Contains("formato válido", broken.GetProperty("message").GetString());
            // Sin cuerpo.
            var empty = await AssertSpanish400(await owner.Client.PostAsync("/api/projects",
                new StringContent("", Encoding.UTF8, "application/json")));
            Assert.Equal("Falta el cuerpo de la petición.", empty.GetProperty("message").GetString());
        }

        [Fact]
        public async Task Length_and_range_rules_are_in_spanish() {
            ServerInEnglish();
            var owner = await _api.RegisterOwnerAsync();
            var project = await Body(await owner.Client.PostAsJsonAsync("/api/projects", new { name = "Ñandú" }));
            var res = await owner.Client.PostAsJsonAsync("/api/activities",
                new { name = new string('a', 200), projectId = project.GetProperty("id").GetGuid(), estimatedMinutes = -5 });
            var body = await AssertSpanish400(res);
            var all = body.GetProperty("errors").GetRawText();
            Assert.Contains("Nombre", all);
            Assert.Contains("estimación", all, StringComparison.OrdinalIgnoreCase);
        }
    }
}

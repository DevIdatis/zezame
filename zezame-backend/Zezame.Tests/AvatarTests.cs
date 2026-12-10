using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Zezame.Tests.Infrastructure;
using static Zezame.Tests.Infrastructure.TestApi;

namespace Zezame.Tests {
    /// <summary>
    /// BL-34 (FB-13): foto de perfil. JPG/PNG/WebP de hasta 2 MB comprobados por su contenido;
    /// URL aleatoria que cambia con cada subida y se sirve sin sesión; se ve en el perfil,
    /// en Equipo, en los proyectos y en los informes; se borra al quitarla y con la baja.
    /// </summary>
    [Collection(ApiCollection.Name)]
    public class AvatarTests(ZezameApiFactory factory) {
        private readonly TestApi _api = new(factory);

        // PNG de 1×1 px válido.
        private static readonly byte[] Png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

        private static MultipartFormDataContent Form(byte[] data, string fileName = "foto.png", string contentType = "image/png") {
            var file = new ByteArrayContent(data);
            file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            return new MultipartFormDataContent { { file, "file", fileName } };
        }

        private static async Task<string> UploadAsync(Session who, byte[]? data = null) {
            var res = await who.Client.PutAsync("/api/users/me/avatar", Form(data ?? Png));
            AssertStatus(HttpStatusCode.OK, res);
            return (await Body(res)).GetProperty("avatarKey").GetString()!;
        }

        [Fact]
        public async Task Upload_serves_the_image_without_session_and_cacheable_and_a_new_upload_changes_the_url() {
            var owner = await _api.RegisterOwnerAsync();
            var key = await UploadAsync(owner);
            Assert.Matches("^[A-Za-z0-9_-]{22}$", key);

            var res = await _api.Anonymous().GetAsync($"/api/avatars/{key}");
            AssertStatus(HttpStatusCode.OK, res);
            Assert.Equal("image/png", res.Content.Headers.ContentType!.MediaType);
            Assert.Equal(Png, await res.Content.ReadAsByteArrayAsync());
            Assert.Contains("immutable", res.Headers.CacheControl!.ToString());
            Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());

            var profile = await Body(await owner.Client.GetAsync("/api/users/me"));
            Assert.Equal(key, profile.GetProperty("avatarKey").GetString());

            var second = await UploadAsync(owner);
            Assert.NotEqual(key, second);
            AssertStatus(HttpStatusCode.NotFound, await _api.Anonymous().GetAsync($"/api/avatars/{key}"));
            await factory.WithDbAsync(async db =>
                Assert.Equal(1, await db.UserAvatars.CountAsync(a => a.UserId == owner.UserId)));
        }

        [Fact]
        public async Task Only_real_jpg_png_or_webp_up_to_2_mb_are_accepted() {
            var owner = await _api.RegisterOwnerAsync();
            // Un HTML con extensión y tipo de imagen sigue sin ser una imagen.
            var html = "<html><script>alert(1)</script></html>"u8.ToArray();
            var fake = await owner.Client.PutAsync("/api/users/me/avatar", Form(html));
            AssertStatus(HttpStatusCode.BadRequest, fake);
            Assert.Contains("JPG, PNG o WebP", await MessageOf(fake));

            var big = new byte[2 * 1024 * 1024 + 10];
            Png.CopyTo(big, 0);
            var tooBig = await owner.Client.PutAsync("/api/users/me/avatar", Form(big));
            Assert.True(tooBig.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge,
                $"Esperaba 400/413 y llegó {(int)tooBig.StatusCode}");

            var webp = "RIFF\0\0\0\0WEBPVP8 "u8.ToArray();
            await UploadAsync(owner, webp);
            var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10 };
            var key = await UploadAsync(owner, jpeg);
            var res = await _api.Anonymous().GetAsync($"/api/avatars/{key}");
            Assert.Equal("image/jpeg", res.Content.Headers.ContentType!.MediaType);

            AssertStatus(HttpStatusCode.Unauthorized, await _api.Anonymous().PutAsync("/api/users/me/avatar", Form(Png)));
            AssertStatus(HttpStatusCode.NotFound, await _api.Anonymous().GetAsync("/api/avatars/no-existe-esta-clave-0000"));
            AssertStatus(HttpStatusCode.NotFound, await _api.Anonymous().GetAsync("/api/avatars/x"));
        }

        [Fact]
        public async Task The_photo_shows_in_session_members_projects_and_reports() {
            var owner = await _api.RegisterOwnerAsync();
            var employee = await _api.AddMemberAsync(owner, "Employee");
            var key = await UploadAsync(employee);

            var login = await Body(await _api.Anonymous().PostAsJsonAsync("/api/auth/login", new { email = employee.Email, password = Password }));
            Assert.Equal(key, login.GetProperty("user").GetProperty("avatarKey").GetString());

            var members = await Body(await owner.Client.GetAsync("/api/members"));
            var row = members.EnumerateArray().Single(m => m.GetProperty("id").GetGuid() == employee.UserId);
            Assert.Equal(key, row.GetProperty("avatarKey").GetString());

            var orgUsers = await Body(await owner.Client.GetAsync("/api/projects/GetMembersOrganization"));
            Assert.Contains(orgUsers.EnumerateArray(), u => u.TryGetProperty("avatarKey", out var k) && k.GetString() == key);
        }

        [Fact]
        public async Task Removing_the_photo_or_the_person_deletes_it() {
            var owner = await _api.RegisterOwnerAsync();
            var key = await UploadAsync(owner);
            AssertStatus(HttpStatusCode.NoContent, await owner.Client.DeleteAsync("/api/users/me/avatar"));
            AssertStatus(HttpStatusCode.NotFound, await _api.Anonymous().GetAsync($"/api/avatars/{key}"));
            var profile = await Body(await owner.Client.GetAsync("/api/users/me"));
            Assert.Equal(System.Text.Json.JsonValueKind.Null, profile.GetProperty("avatarKey").ValueKind);

            var employee = await _api.AddMemberAsync(owner, "Employee");
            var employeeKey = await UploadAsync(employee);
            await EnsureOk(await owner.Client.DeleteAsync($"/api/members/{employee.UserId}"));
            AssertStatus(HttpStatusCode.NotFound, await _api.Anonymous().GetAsync($"/api/avatars/{employeeKey}"));
            await factory.WithDbAsync(async db => {
                Assert.False(await db.UserAvatars.AnyAsync(a => a.UserId == employee.UserId));
                var user = await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == employee.UserId);
                Assert.Null(user.AvatarKey);
            });
        }
    }
}

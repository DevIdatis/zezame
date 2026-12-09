namespace Zezame.Api.Security {
    /// <summary>
    /// El refresh token viaja en una cookie HttpOnly (JavaScript no puede leerlo, así que un
    /// XSS no puede robarlo), Secure y limitada a /api/auth. Nunca va en el cuerpo de la respuesta.
    ///
    /// CSRF: las peticiones que usan la cookie deben llevar la cabecera X-Requested-With, que un
    /// formulario de otro sitio no puede enviar y que CORS solo permite al frontend autorizado.
    /// SameSite (Auth:RefreshCookieSameSite, por defecto Strict) es una segunda barrera.
    /// </summary>
    public static class RefreshTokenCookie {
        public const string Name = "zezame_rt";
        public const string CsrfHeader = "X-Requested-With";
        public const string CsrfHeaderValue = "XMLHttpRequest";
        private const string CookiePath = "/api/auth";

        public static void Set(HttpResponse response, IConfiguration cfg, string rawToken) {
            var days = cfg.GetValue("Jwt:RefreshTokenDays", 7);
            response.Cookies.Append(Name, rawToken, Options(cfg, DateTimeOffset.UtcNow.AddDays(days)));
        }

        public static void Clear(HttpResponse response, IConfiguration cfg)
            => response.Cookies.Delete(Name, Options(cfg, null));

        public static string? Read(HttpRequest request) => request.Cookies[Name];

        public static bool HasCsrfHeader(HttpRequest request)
            => string.Equals(request.Headers[CsrfHeader], CsrfHeaderValue, StringComparison.Ordinal);

        private static CookieOptions Options(IConfiguration cfg, DateTimeOffset? expires) => new() {
            HttpOnly = true,
            Secure = true,
            Path = CookiePath,
            Expires = expires,
            IsEssential = true,
            SameSite = Enum.TryParse<SameSiteMode>(cfg["Auth:RefreshCookieSameSite"], true, out var mode)
                ? mode : SameSiteMode.Strict,
        };
    }
}

namespace Zezame.Api.Security {
    /// <summary>
    /// Cabeceras de seguridad para todas las respuestas de la API. La API solo sirve JSON,
    /// así que la CSP es la más restrictiva posible (salvo Swagger, solo en desarrollo).
    /// Las respuestas de /api no se guardan en cachés: pueden llevar tokens o datos personales.
    /// </summary>
    public class SecurityHeadersMiddleware(RequestDelegate next) {
        public Task InvokeAsync(HttpContext context) {
            context.Response.OnStarting(() => {
                var headers = context.Response.Headers;
                headers["X-Content-Type-Options"] = "nosniff";
                headers["X-Frame-Options"] = "DENY";
                headers["Referrer-Policy"] = "no-referrer";
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                if (!context.Request.Path.StartsWithSegments("/swagger"))
                    headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
                // Las fotos de perfil (BL-34) llevan su propia caché: su URL cambia con cada subida.
                if (context.Request.Path.StartsWithSegments("/api") && !context.Request.Path.StartsWithSegments("/api/avatars"))
                    headers.CacheControl = "no-store";
                return Task.CompletedTask;
            });
            return next(context);
        }
    }
}

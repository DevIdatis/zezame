namespace Zezame.Api.Email {
    /// <summary>
    /// Implementación de DESARROLLO: no envía nada; escribe el texto del email (con
    /// el enlace) en el log para poder probar los flujos en local. Program.cs impide
    /// usarla en Production porque los enlaces contienen tokens de un solo uso.
    /// </summary>
    public class LogEmailSender(ILogger<LogEmailSender> logger) : IEmailSender {
        public Task SendAsync(OutgoingEmail email, CancellationToken ct = default) {
            logger.LogWarning("[EMAIL-DEV] Para: {To} | Asunto: {Subject}\n{Body}",
                email.To, email.Subject, email.TextBody);
            return Task.CompletedTask;
        }
    }
}

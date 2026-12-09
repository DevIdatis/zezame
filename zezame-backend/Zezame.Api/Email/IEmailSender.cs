namespace Zezame.Api.Email {
    /// <summary>Email ya renderizado (HTML + alternativa de texto plano).</summary>
    public sealed record OutgoingEmail(string To, string Subject, string HtmlBody, string TextBody);

    /// <summary>
    /// Envío de email desacoplado del proveedor. Implementaciones: <see cref="ResendEmailSender"/>
    /// (producción) y <see cref="LogEmailSender"/> (desarrollo, sin envío real).
    /// Cambiar de proveedor = nueva implementación + registro en Program.cs.
    /// </summary>
    public interface IEmailSender {
        Task SendAsync(OutgoingEmail email, CancellationToken ct = default);
    }

    public class EmailOptions {
        public const string Section = "Email";
        /// <summary>"Resend" (envío real) o "Log" (solo desarrollo/tests).</summary>
        public string Provider { get; set; } = "Log";
        public string From { get; set; } = "Zezame <no-reply@notifications.merienel.com>";
    }
}

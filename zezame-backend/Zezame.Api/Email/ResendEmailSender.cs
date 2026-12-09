using Microsoft.Extensions.Options;
using Resend;

namespace Zezame.Api.Email {
    /// <summary>Envío real a través de Resend (https://resend.com).</summary>
    public class ResendEmailSender(IResend resend, IOptions<EmailOptions> options, ILogger<ResendEmailSender> logger)
        : IEmailSender {

        public async Task SendAsync(OutgoingEmail email, CancellationToken ct = default) {
            var message = new EmailMessage {
                From = options.Value.From,
                Subject = email.Subject,
                HtmlBody = email.HtmlBody,
                TextBody = email.TextBody
            };
            message.To.Add(email.To);

            await resend.EmailSendAsync(message, ct);
            // Nunca se registra el cuerpo: contiene enlaces con tokens de un solo uso.
            logger.LogInformation("Email enviado (asunto: {Subject})", email.Subject);
        }
    }
}

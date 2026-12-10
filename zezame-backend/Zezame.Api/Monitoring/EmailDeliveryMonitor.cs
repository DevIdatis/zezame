using Zezame.Api.Email;

namespace Zezame.Api.Monitoring {
    /// <summary>
    /// Estado de los envíos de email desde que arrancó la API (singleton, en memoria).
    /// Lo consulta la comprobación de salud: si el último intento falló y no ha habido un envío
    /// correcto después, /health/ready responde «Degraded» para que la monitorización avise.
    /// </summary>
    public sealed class EmailDeliveryMonitor(TimeProvider clock) {
        private readonly object _lock = new();
        public long Sent { get; private set; }
        public long Failed { get; private set; }
        public DateTimeOffset? LastSuccessAt { get; private set; }
        public DateTimeOffset? LastFailureAt { get; private set; }
        public string? LastErrorType { get; private set; }

        public void RecordSuccess() {
            lock (_lock) { Sent++; LastSuccessAt = clock.GetUtcNow(); }
        }

        public void RecordFailure(Exception ex) {
            // Solo el tipo: el mensaje del proveedor puede incluir direcciones de email.
            lock (_lock) { Failed++; LastFailureAt = clock.GetUtcNow(); LastErrorType = ex.GetType().Name; }
        }

        /// <summary>El último intento falló y no hubo un envío correcto después.</summary>
        public bool IsFailing {
            get { lock (_lock) return LastFailureAt is { } f && (LastSuccessAt is not { } s || f > s); }
        }
    }

    /// <summary>Envuelve al proveedor real y anota cada envío en <see cref="EmailDeliveryMonitor"/>.</summary>
    public sealed class MonitoredEmailSender(IEmailSender inner, EmailDeliveryMonitor monitor, ILogger<MonitoredEmailSender> logger)
        : IEmailSender {
        public static readonly EventId DeliveryFailed = new(5001, "EmailDeliveryFailed");

        public async Task SendAsync(OutgoingEmail email, CancellationToken ct = default) {
            try {
                await inner.SendAsync(email, ct);
                monitor.RecordSuccess();
            } catch (Exception ex) when (ex is not OperationCanceledException) {
                monitor.RecordFailure(ex);
                // Evento con id fijo para crear alertas en el sistema de logs (sin destinatario ni cuerpo).
                logger.LogError(DeliveryFailed, ex, "Fallo al enviar email (asunto: {Subject}). Fallos acumulados: {Failed}",
                    email.Subject, monitor.Failed);
                throw;
            }
        }
    }
}

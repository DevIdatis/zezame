using System.Net;
using Zezame.Domain.Entities;

namespace Zezame.Api.Email {
    /// <summary>
    /// Plantillas de email transaccional. Todo valor dinámico se escapa con
    /// HtmlEncode: nombres de organización o de persona los introducen usuarios y no
    /// deben poder inyectar HTML en correos enviados desde nuestro dominio.
    /// </summary>
    public static class EmailTemplates {
        public static OutgoingEmail Invitation(
            string to, string organizationName, string inviterName, OrganizationRole role,
            string acceptUrl, DateTime expiresAtUtc) {
            var org = Enc(organizationName);
            var inviter = Enc(inviterName);
            var roleLabel = RoleLabel(role);
            var expires = expiresAtUtc.ToString("dd/MM/yyyy HH:mm") + " UTC";

            var html = Layout(
                accent: "#29788E, #F2A541",
                icon: "🎯",
                title: "Te han invitado a Zezame",
                body: $@"<p style='margin:0 0 16px 0;'><strong>{inviter}</strong> te invita a unirte a la organización <strong>{org}</strong> con el rol <strong>{roleLabel}</strong>.</p>
                         <p style='margin:0 0 16px 0;'>Con Zezame podrás registrar tu jornada, imputar tiempo a proyectos y consultar tus reportes.</p>",
                buttonLabel: "Aceptar invitación",
                url: acceptUrl,
                footnote: $"La invitación caduca el {Enc(expires)}. Si no esperabas este correo, puedes ignorarlo.");

            var text = $"{inviterName} te invita a unirte a {organizationName} en Zezame como {roleLabel}.\n" +
                       $"Acepta la invitación aquí (caduca el {expires}):\n{acceptUrl}\n\n" +
                       "Si no esperabas este correo, puedes ignorarlo.";

            return new OutgoingEmail(to, $"{organizationName} te invita a Zezame", html, text);
        }

        public static OutgoingEmail EmailVerification(string to, string userName, string verifyUrl, TimeSpan ttl) {
            var html = Layout(
                accent: "#5BB8CF, #29788E",
                icon: "✉️",
                title: "Verifica tu correo",
                body: $@"<p style='margin:0 0 16px 0;'>¡Hola, <strong>{Enc(userName)}</strong>!</p>
                         <p style='margin:0 0 16px 0;'>Confirma tu dirección de correo para terminar de configurar tu cuenta de Zezame.</p>",
                buttonLabel: "Verificar mi cuenta",
                url: verifyUrl,
                footnote: $"El enlace caduca en {Hours(ttl)}.");

            var text = $"Hola, {userName}.\nConfirma tu email entrando aquí (caduca en {Hours(ttl)}):\n{verifyUrl}";
            return new OutgoingEmail(to, "Verifica tu email en Zezame", html, text);
        }

        public static OutgoingEmail PasswordReset(string to, string userName, string resetUrl, TimeSpan ttl) {
            var html = Layout(
                accent: "#29788E, #C62828",
                icon: "🔐",
                title: "Restablecer contraseña",
                body: $@"<p style='margin:0 0 16px 0;'>Hola, <strong>{Enc(userName)}</strong>.</p>
                         <p style='margin:0 0 16px 0;'>Hemos recibido una solicitud para restablecer tu contraseña. Si fuiste tú, elige una nueva:</p>",
                buttonLabel: "Elegir nueva contraseña",
                url: resetUrl,
                footnote: $"El enlace caduca en {Hours(ttl)}. Si no lo solicitaste, ignora este correo: tu contraseña no cambiará.");

            var text = $"Hola, {userName}.\nRestablece tu contraseña aquí (caduca en {Hours(ttl)}):\n{resetUrl}\n\n" +
                       "Si no lo solicitaste, ignora este correo.";
            return new OutgoingEmail(to, "Restablece tu contraseña de Zezame", html, text);
        }

        /// <summary>BL-31: «llevas 10 h con el temporizador en marcha».</summary>
        public static OutgoingEmail ForgottenTimer(string to, string userName, string elapsed, bool paused, string timerUrl) {
            var what = paused ? "en pausa" : "con el temporizador en marcha";
            var html = Layout(
                accent: "#F2A541, #29788E",
                icon: "⏰",
                title: "¿Se te olvidó el temporizador?",
                body: $@"<p style='margin:0 0 16px 0;'>Hola, <strong>{Enc(userName)}</strong>.</p>
                         <p style='margin:0 0 16px 0;'>Llevas <strong>{Enc(elapsed)}</strong> {what}. Si ya terminaste, detenlo y corrige la hora de fin desde el calendario para que tus horas sean reales.</p>",
                buttonLabel: "Ir al temporizador",
                url: timerUrl,
                footnote: "Si sigues trabajando, puedes ignorar este correo. Solo te avisamos una vez por cada registro.");
            var text = $"Hola, {userName}.\nLlevas {elapsed} {what}. Si ya terminaste, detenlo y corrige la hora de fin:\n{timerUrl}";
            return new OutgoingEmail(to, $"¿Sigues trabajando? Llevas {elapsed} {what}", html, text);
        }

        /// <summary>BL-35: aviso de la campana enviado también por email.</summary>
        public static OutgoingEmail Notification(string to, string userName, string title, string message, string url,
            bool canTurnOff, string settingsUrl) {
            var footnote = canTurnOff
                ? "Recibes este correo porque lo tienes activado en Ajustes › Notificaciones. Puedes desactivarlo cuando quieras."
                : "Es un aviso de seguridad de tu cuenta: te lo enviamos siempre. Si no has sido tú, cambia tu contraseña.";
            var html = Layout(
                accent: "#29788E, #5BB8CF",
                icon: "🔔",
                title: title,
                body: $@"<p style='margin:0 0 16px 0;'>Hola, <strong>{Enc(userName)}</strong>.</p>
                         <p style='margin:0 0 16px 0;'>{Enc(message)}</p>",
                buttonLabel: "Abrir Zezame",
                url: url,
                footnote: Enc(footnote));
            var text = $"Hola, {userName}.\n{message}\n\n{url}\n\n{footnote}" +
                       (canTurnOff ? $"\nAjustes: {settingsUrl}" : "");
            return new OutgoingEmail(to, title, html, text);
        }

        public static string RoleLabel(OrganizationRole role) => role switch {
            OrganizationRole.Owner => "Propietario",
            OrganizationRole.Admin => "Administrador",
            OrganizationRole.Manager => "Responsable",
            _ => "Empleado"
        };

        private static string Enc(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

        private static string Hours(TimeSpan ttl)
            => ttl.TotalHours >= 24 ? $"{(int)ttl.TotalDays} días" : $"{(int)ttl.TotalHours} horas";

        private static string Layout(string accent, string icon, string title, string body,
            string buttonLabel, string url, string footnote) {
            var safeUrl = Enc(url);
            return $@"<!DOCTYPE html>
<html lang='es'>
<head><meta charset='utf-8'><meta name='viewport' content='width=device-width, initial-scale=1.0'><title>{Enc(title)}</title></head>
<body style='margin:0;padding:0;background-color:#f4f9fa;font-family:-apple-system,BlinkMacSystemFont,""Segoe UI"",Roboto,Helvetica,Arial,sans-serif;'>
  <table width='100%' cellpadding='0' cellspacing='0' border='0' style='background-color:#f4f9fa;padding:40px 20px;'>
    <tr><td align='center'>
      <table width='100%' cellpadding='0' cellspacing='0' border='0' style='max-width:600px;background-color:#ffffff;border-radius:16px;overflow:hidden;box-shadow:0 4px 6px rgba(0,0,0,0.05);'>
        <tr><td style='height:6px;background-image:linear-gradient(to right, {accent});'></td></tr>
        <tr><td align='center' style='padding:40px 20px 20px 20px;'>
          <div style='background-color:#E8F3F6;width:64px;height:64px;border-radius:16px;line-height:64px;font-size:32px;margin:0 auto 20px auto;'>{icon}</div>
          <h1 style='margin:0;color:#1a1a1a;font-size:24px;font-weight:700;'>{Enc(title)}</h1>
        </td></tr>
        <tr><td style='padding:0 40px 30px 40px;color:#4a4a4a;font-size:16px;line-height:1.6;'>
          {body}
          <table width='100%' cellpadding='0' cellspacing='0' border='0' style='margin:30px 0;'>
            <tr><td align='center'>
              <a href='{safeUrl}' style='display:inline-block;background-image:linear-gradient(to right, #29788E, #2E849C);background-color:#29788E;color:#ffffff;text-decoration:none;font-weight:600;font-size:16px;padding:14px 32px;border-radius:12px;'>{Enc(buttonLabel)}</a>
            </td></tr>
          </table>
          <p style='margin:0 0 10px 0;font-size:14px;color:#888888;'>Si el botón no funciona, copia este enlace en tu navegador:</p>
          <p style='margin:0 0 20px 0;font-size:12px;color:#29788E;word-break:break-all;'>{safeUrl}</p>
          <p style='margin:0;font-size:14px;color:#888888;'>{footnote}</p>
        </td></tr>
      </table>
      <table width='100%' cellpadding='0' cellspacing='0' border='0' style='max-width:600px;margin-top:20px;'>
        <tr><td align='center' style='color:#999999;font-size:12px;padding:20px;'>
          Enviado por <strong>Zezame</strong><br>© {DateTime.UtcNow.Year} Zezame
        </td></tr>
      </table>
    </td></tr>
  </table>
</body>
</html>";
        }
    }
}

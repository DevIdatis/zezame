using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Zezame.Api.Validation {
    /// <summary>
    /// BL-26: todos los mensajes de validación en español, sea cual sea el idioma del servidor
    /// (los contenedores Linux suelen correr en inglés o con cultura invariante).
    /// </summary>
    public static class SpanishValidation {
        private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es");

        /// <summary>Nombre que ve el usuario para cada campo validado.</summary>
        private static readonly Dictionary<string, string> FieldNames = new(StringComparer.OrdinalIgnoreCase) {
            ["CurrentPassword"] = "Contraseña actual",
            ["Description"] = "Descripción",
            ["Email"] = "Email",
            ["EstimatedMinutes"] = "Estimación",
            ["FullName"] = "Nombre completo",
            ["Name"] = "Nombre",
            ["NewOwnerId"] = "Nuevo propietario",
            ["NewPassword"] = "Contraseña nueva",
            ["OrganizationName"] = "Nombre de la organización",
            ["Password"] = "Contraseña",
            ["PlanCode"] = "Plan",
            ["ProjectId"] = "Proyecto",
            ["ActivityId"] = "Tarea",
            ["AssignedToId"] = "Persona asignada",
            ["Reason"] = "Motivo",
            ["Role"] = "Rol",
            ["Seats"] = "Plazas",
            ["Status"] = "Estado",
            ["Token"] = "Enlace",
            ["StartTime"] = "Inicio",
            ["EndTime"] = "Fin",
            ["Timezone"] = "Zona horaria",
            ["Color"] = "Color",
            ["Deadline"] = "Fecha límite",
        };

        public static void Configure() {
            ValidatorOptions.Global.LanguageManager.Culture = Es;
            ValidatorOptions.Global.DisplayNameResolver = (_, member, _) =>
                member is not null && FieldNames.TryGetValue(member.Name, out var name) ? name : null;
        }

        public static string FieldName(string key) {
            // "$.startTime", "dto.StartTime", "StartTime" → "Inicio"
            var last = key.Split('.', '[').LastOrDefault(p => p.Length > 0 && p != "$")?.TrimEnd(']') ?? "";
            return FieldNames.TryGetValue(last, out var name) ? name : last;
        }

        public const string MissingBody = "Falta el cuerpo de la petición.";

        private static readonly Regex LooksEnglish = new(
            @"\b(The|field|is required|could not|converted|value|JSON|Path|invalid|must)\b", RegexOptions.IgnoreCase);

        /// <summary>
        /// Mensaje en español para un error de lectura de la petición (model binding), que ASP.NET
        /// genera en inglés. Los de FluentValidation ya vienen en español y se dejan tal cual.
        /// </summary>
        public static string Translate(string key, ModelError error) {
            var message = error.ErrorMessage ?? "";
            if (error.Exception is null && message.Length > 0 && !LooksEnglish.IsMatch(message)) return message;

            var field = FieldName(key);
            if (message.Contains("is required", StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrEmpty(field) || key.Equals("dto", StringComparison.OrdinalIgnoreCase) || !key.Contains('.')) &&
                !FieldNames.ContainsKey(field))
                return MissingBody;
            if (message.Contains("could not be converted", StringComparison.OrdinalIgnoreCase) && field.Length > 0)
                return $"«{field}» no tiene un formato válido.";
            if (message.Contains("is required", StringComparison.OrdinalIgnoreCase) && field.Length > 0)
                return $"«{field}» es obligatorio.";
            return "La petición no tiene un formato válido.";
        }
    }
}

namespace Zezame.Api.Exceptions {
    // Excepciones de negocio traducidas a códigos HTTP por GlobalExceptionMiddleware.
    // Su mensaje se muestra al cliente: no deben contener detalles internos.

    /// <summary>401: sesión ausente o no válida.</summary>
    public class UnauthorizedException : Exception {
        public UnauthorizedException() : base("No autorizado") { }
        public UnauthorizedException(string message) : base(message) { }
    }

    /// <summary>403: autenticado, pero sin permiso para la operación.</summary>
    public class ForbiddenException : Exception {
        public ForbiddenException(string message) : base(message) { }
    }

    /// <summary>404: no existe o no pertenece a la organización (no se distingue, evita IDOR).</summary>
    public class NotFoundException : Exception {
        public NotFoundException(string message) : base(message) { }
    }

    /// <summary>409: la operación choca con el estado actual (duplicados, límite de plazas, estado no válido).</summary>
    /// <summary>Servicio externo no configurado o no disponible (503).</summary>
    public class ServiceUnavailableException : Exception {
        public ServiceUnavailableException(string message) : base(message) { }
    }

    /// <summary>429: demasiados intentos (p. ej. cuenta bloqueada temporalmente).</summary>
    public class TooManyRequestsException : Exception {
        public TooManyRequestsException(string message) : base(message) { }
    }

    public class ConflictException : Exception {
        public ConflictException(string message) : base(message) { }
    }
}

namespace TaskFlow.Models.Errors;

public enum ErrorKind
{
    Validation,
    NotFound,
    Conflict,
    Unexpected
}

/// <summary>
/// Error de negocio desacoplado del proveedor de BD: la API solo conoce el tipo
/// de error y el código del contrato (PKG_TF_ERRORS), nunca la OracleException.
/// </summary>
public sealed class BusinessException : Exception
{
    public BusinessException() : this(ErrorKind.Unexpected, 0, "Error de negocio") { }

    public BusinessException(string message) : this(ErrorKind.Validation, 0, message) { }

    public BusinessException(string message, Exception innerException)
        : this(ErrorKind.Unexpected, 0, message, innerException) { }

    public BusinessException(ErrorKind kind, int code, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
        Code = code;
    }

    public ErrorKind Kind { get; }

    /// <summary>Código del contrato de errores (ej. -20001). 0 si se originó en la aplicación.</summary>
    public int Code { get; }
}

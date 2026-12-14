using Oracle.ManagedDataAccess.Client;
using TaskFlow.Models.Errors;

namespace TaskFlow.Access.Errors;

/// <summary>
/// Traduce el contrato de errores de PKG_TF_ERRORS (RAISE_APPLICATION_ERROR -20001..-20099)
/// a <see cref="BusinessException"/>. Es el único punto que conoce los códigos ORA.
/// </summary>
public static class OracleErrorMapper
{
    public static ErrorKind KindFor(int oracleNumber) => oracleNumber switch
    {
        20001 or 20010 => ErrorKind.NotFound,
        20007 or 20011 => ErrorKind.Conflict,
        (>= 20002 and <= 20009) or 20012 => ErrorKind.Validation,
        _ => ErrorKind.Unexpected
    };

    /// <summary>"ORA-20003: Prioridad inválida...\nORA-06512: ..." -> "Prioridad inválida..."</summary>
    public static string CleanMessage(string? oracleMessage)
    {
        if (string.IsNullOrWhiteSpace(oracleMessage))
        {
            return "Error en la base de datos";
        }

        var firstLine = oracleMessage.Split('\n', 2)[0].Trim();
        var separator = firstLine.IndexOf(": ", StringComparison.Ordinal);
        return firstLine.StartsWith("ORA-", StringComparison.Ordinal) && separator > 0
            ? firstLine[(separator + 2)..]
            : firstLine;
    }

    public static BusinessException ToBusinessException(OracleException exception)
    {
        var kind = KindFor(exception.Number);
        var message = kind == ErrorKind.Unexpected
            ? "Error inesperado en la base de datos"
            : CleanMessage(exception.Message);
        return new BusinessException(kind, -exception.Number, message, exception);
    }
}

using System.Data;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;
using TaskFlow.Access.Errors;

namespace TaskFlow.Access.Common;

/// <summary>
/// Envoltorio mínimo de OracleCommand para invocar Stored Procedures (equivalente
/// al CallableStatement de JDBC). Centraliza: tipo de comando, binding por nombre,
/// parámetros IN / OUT / IN OUT / SYS_REFCURSOR / arreglos y traducción de errores.
/// </summary>
internal sealed class StoredProcedure : IDisposable
{
    private readonly OracleCommand _command;

    public StoredProcedure(OracleConnection connection, string name)
    {
        _command = new OracleCommand(name, connection)
        {
            CommandType = CommandType.StoredProcedure,
            BindByName = true
        };
    }

    public StoredProcedure In(string name, OracleDbType type, object? value)
    {
        _command.Parameters.Add(name, type, value ?? DBNull.Value, ParameterDirection.Input);
        return this;
    }

    public StoredProcedure InArray(string name, string?[] values, int maxLength)
    {
        var parameter = _command.Parameters.Add(name, OracleDbType.Varchar2);
        parameter.Direction = ParameterDirection.Input;
        parameter.CollectionType = OracleCollectionType.PLSQLAssociativeArray;
        // En Oracle la cadena vacía es NULL: así se envían los valores ausentes.
        parameter.Value = values.Select(v => Truncate(v, maxLength)).ToArray();
        parameter.Size = values.Length;
        parameter.ArrayBindSize = Enumerable.Repeat(maxLength, values.Length).ToArray();
        return this;
    }

    public OracleParameter Out(string name, OracleDbType type, int size = 0)
    {
        var parameter = _command.Parameters.Add(name, type, size, null, ParameterDirection.Output);
        return parameter;
    }

    public OracleParameter InOut(string name, OracleDbType type, object value)
    {
        return _command.Parameters.Add(name, type, value, ParameterDirection.InputOutput);
    }

    public OracleParameter Cursor(string name) => Out(name, OracleDbType.RefCursor);

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (OracleException ex)
        {
            throw OracleErrorMapper.ToBusinessException(ex);
        }
    }

    public static OracleDataReader ReadCursor(OracleParameter cursorParameter)
    {
        var refCursor = (OracleRefCursor)cursorParameter.Value;
        return refCursor.GetDataReader();
    }

    public static long ToLong(OracleParameter parameter) =>
        parameter.Value is OracleDecimal { IsNull: false } value ? value.ToInt64() : 0L;

    public static int ToInt(OracleParameter parameter) =>
        parameter.Value is OracleDecimal { IsNull: false } value ? value.ToInt32() : 0;

    public void Dispose() => _command.Dispose();

    private static string Truncate(string? value, int maxLength) =>
        value is null ? string.Empty : value.Length <= maxLength ? value : value[..maxLength];
}

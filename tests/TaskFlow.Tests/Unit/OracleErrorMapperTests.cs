using TaskFlow.Access.Errors;
using TaskFlow.Models.Errors;

namespace TaskFlow.Tests.Unit;

public class OracleErrorMapperTests
{
    [Theory]
    [InlineData(20001, ErrorKind.NotFound)]
    [InlineData(20010, ErrorKind.NotFound)]
    [InlineData(20002, ErrorKind.Validation)]
    [InlineData(20003, ErrorKind.Validation)]
    [InlineData(20006, ErrorKind.Validation)]
    [InlineData(20012, ErrorKind.Validation)]
    [InlineData(20007, ErrorKind.Conflict)]
    [InlineData(20011, ErrorKind.Conflict)]
    [InlineData(20099, ErrorKind.Unexpected)]
    [InlineData(1, ErrorKind.Unexpected)]
    [InlineData(12899, ErrorKind.Unexpected)]
    public void KindFor_maps_error_contract(int oracleNumber, ErrorKind expected) =>
        Assert.Equal(expected, OracleErrorMapper.KindFor(oracleNumber));

    [Fact]
    public void CleanMessage_removes_ora_prefix_and_stack()
    {
        const string raw = "ORA-20003: Prioridad inválida: Urgente\nORA-06512: en \"TASKFLOW.PKG_TASK\", línea 40";

        Assert.Equal("Prioridad inválida: Urgente", OracleErrorMapper.CleanMessage(raw));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void CleanMessage_returns_default_for_empty(string? raw) =>
        Assert.Equal("Error en la base de datos", OracleErrorMapper.CleanMessage(raw));

    [Fact]
    public void CleanMessage_keeps_text_without_prefix() =>
        Assert.Equal("Mensaje simple", OracleErrorMapper.CleanMessage("Mensaje simple"));
}

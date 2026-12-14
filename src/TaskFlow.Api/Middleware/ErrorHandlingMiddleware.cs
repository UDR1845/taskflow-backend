using Microsoft.AspNetCore.Mvc;
using TaskFlow.Models.Errors;

namespace TaskFlow.Api.Middleware;

/// <summary>Convierte <see cref="BusinessException"/> en respuestas ProblemDetails (RFC 9457).</summary>
public sealed class ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (BusinessException ex)
        {
            if (ex.Kind == ErrorKind.Unexpected)
            {
                logger.LogError(ex, "Error inesperado (código {Code})", ex.Code);
            }

            await WriteProblemAsync(context, StatusFor(ex.Kind), ex.Message, ex.Code);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Error no controlado");
            await WriteProblemAsync(context, StatusCodes.Status500InternalServerError, "Error inesperado del servidor", 0);
        }
    }

    public static int StatusFor(ErrorKind kind) => kind switch
    {
        ErrorKind.Validation => StatusCodes.Status400BadRequest,
        ErrorKind.NotFound => StatusCodes.Status404NotFound,
        ErrorKind.Conflict => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status500InternalServerError
    };

    private static Task WriteProblemAsync(HttpContext context, int status, string detail, int code)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = status switch
            {
                400 => "Solicitud inválida",
                404 => "No encontrado",
                409 => "Conflicto",
                _ => "Error del servidor"
            },
            Detail = detail
        };
        problem.Extensions["code"] = code;

        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
    }
}

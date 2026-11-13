using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MsProduccionAlimentos.Domain.Errores;
using RabbitMQ.Client.Exceptions;

namespace MsProduccionAlimentos.Api.Middleware;

// REGLAS-MINIMAS D2, S19: el único punto donde una excepción se vuelve un error HTTP.
// Ninguna entrada realista del cliente produce un 500 y todo error responde {codigo, mensaje}.
// - DomainException: su TipoError decide el estado (Validacion 400, Conflicto 409, NoEncontrado 404).
// - DbUpdateConcurrencyException: 409.
// - DbUpdateException con SqlException: índice único o FK -> 409; texto o número fuera de rango -> 400.
// - Base o broker inalcanzable: 503 SERVICIO_NO_DISPONIBLE.
// - Cualquier otra: 500 ERROR_INTERNO con mensaje fijo, solo para un bug real.
public sealed class ExceptionHandlingMiddleware
{
    // Números de error de SQL Server.
    private const int ClaveDuplicada = 2627;
    private const int IndiceUnicoDuplicado = 2601;
    private const int ViolacionFk = 547;
    private const int TextoTruncado = 2628;
    private const int TextoTruncadoAntiguo = 8152;
    private const int DesbordeAritmetico = 8115;

    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (DomainException ex)
        {
            _logger.LogWarning("DomainException {Codigo}: {Mensaje}", ex.Codigo, ex.Message);
            await EscribirAsync(context, MapearEstado(ex.Tipo), ex.Codigo, ex.Message);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _logger.LogWarning(ex, "Conflicto de concurrencia en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, StatusCodes.Status409Conflict, "CONFLICTO_DE_DATOS", "La operación entra en conflicto con datos existentes.");
        }
        catch (DbUpdateException ex) when (BuscarSqlException(ex) is { } sql && TraducirErrorDeBase(sql) is { } error)
        {
            _logger.LogWarning(ex, "DbUpdateException SQL {Numero} traducida a {Status}", sql.Number, error.Status);
            await EscribirAsync(context, error.Status, error.Codigo, error.Mensaje);
        }
        catch (DbUpdateException ex) when (ex.InnerException is InvalidOperationException or ArgumentException)
        {
            // SqlClient rechaza un parámetro que no entra en la columna (p. ej. decimal(10,2)) antes de enviarlo.
            _logger.LogWarning(ex, "Valor fuera de rango en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, StatusCodes.Status400BadRequest, "DATO_FUERA_DE_RANGO", "Un valor de la solicitud excede la longitud o el rango permitido.");
        }
        catch (Exception ex) when (EsServicioNoDisponible(ex))
        {
            _logger.LogError(ex, "Base o broker no disponible en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, StatusCodes.Status503ServiceUnavailable, "SERVICIO_NO_DISPONIBLE",
                "El servicio no está disponible en este momento. Intente nuevamente en unos segundos.");
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // El cliente cerró la conexión: no hay a quién responder.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Excepción no controlada en {Metodo} {Ruta}", context.Request.Method, context.Request.Path);
            await EscribirAsync(context, StatusCodes.Status500InternalServerError, "ERROR_INTERNO",
                "Error interno del servidor. Intente nuevamente o contacte al administrador.");
        }
    }

    private sealed record ErrorDeBase(int Status, string Codigo, string Mensaje);

    private static ErrorDeBase? TraducirErrorDeBase(SqlException sql) => sql.Number switch
    {
        ClaveDuplicada or IndiceUnicoDuplicado or ViolacionFk =>
            new(StatusCodes.Status409Conflict, "CONFLICTO_DE_DATOS", "La operación entra en conflicto con datos existentes."),
        TextoTruncado or TextoTruncadoAntiguo or DesbordeAritmetico =>
            new(StatusCodes.Status400BadRequest, "DATO_FUERA_DE_RANGO", "Un valor de la solicitud excede la longitud o el rango permitido."),
        _ => null,
    };

    private static SqlException? BuscarSqlException(Exception ex)
    {
        for (var actual = ex; actual is not null; actual = actual.InnerException)
        {
            if (actual is SqlException sql)
                return sql;
        }

        return null;
    }

    private static bool EsServicioNoDisponible(Exception ex) => ex switch
    {
        SqlException => true,
        RetryLimitExceededException => true,
        BrokerUnreachableException or AlreadyClosedException => true,
        TimeoutException => true,
        DbUpdateException { InnerException: { } inner } => EsServicioNoDisponible(inner),
        InvalidOperationException { InnerException: { } inner } => EsServicioNoDisponible(inner),
        _ => false,
    };

    private static int MapearEstado(TipoError tipo) => tipo switch
    {
        TipoError.NoEncontrado => StatusCodes.Status404NotFound,
        TipoError.Conflicto => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest,
    };

    private static async Task EscribirAsync(HttpContext context, int status, string codigo, string mensaje)
    {
        if (context.Response.HasStarted)
            return;

        context.Response.Clear();
        await RespuestasDeError.EscribirAsync(context.Response, status, codigo, mensaje);
    }
}

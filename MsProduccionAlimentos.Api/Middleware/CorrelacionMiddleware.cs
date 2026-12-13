using MsProduccionAlimentos.Infrastructure.Correlacion;

namespace MsProduccionAlimentos.Api.Middleware;

/// <summary>
/// H3: primero del pipeline. Toma X-Correlation-Id de la petición (si falta o no cumple el
/// formato, genera uno; nunca rechaza), lo deja en ContextoDeCorrelacion y en el scope de logs,
/// y lo devuelve en toda respuesta, también en las de error (401/403/404/500...).
/// </summary>
public sealed class CorrelacionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelacionMiddleware> _logger;

    public CorrelacionMiddleware(RequestDelegate next, ILogger<CorrelacionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var id = ContextoDeCorrelacion.ValidoONuevo(context.Request.Headers[ContextoDeCorrelacion.Cabecera].ToString());

        // OnStarting corre después de cualquier Response.Clear() del manejo de errores.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[ContextoDeCorrelacion.Cabecera] = id;
            return Task.CompletedTask;
        });

        using (ContextoDeCorrelacion.Establecer(id))
        using (_logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
        {
            await _next(context);
        }
    }
}

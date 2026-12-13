using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Domain.Errores;
using MsProduccionAlimentos.Infrastructure.Correlacion;
using MsProduccionAlimentos.Infrastructure.Inbox;
using MsProduccionAlimentos.Infrastructure.Persistence;

namespace MsProduccionAlimentos.Infrastructure.Messaging;

/// <summary>Qué hace el consumidor con el mensaje AMQP después de procesarlo.</summary>
public enum ResultadoProcesamiento
{
    /// <summary>BasicAck: procesado, o ya procesado antes (inbox).</summary>
    Confirmar,

    /// <summary>BasicReject sin reencolar: va a "{cola}.dlq" (contrato violado o segundo fallo, M3).</summary>
    EnviarADlq,

    /// <summary>BasicNack reencolando: primer fallo transitorio, se reintenta una vez (M3).</summary>
    Reintentar,
}

/// <summary>
/// Procesa un mensaje recibido de RabbitMQ con el inbox idempotente (M5, M6): el
/// efecto del manejador y la fila de EventosProcesados se guardan en el mismo SaveChanges. Lo usa
/// ConsumidorEventosIntegracion, que traduce el resultado a ack/reject/nack.
/// </summary>
public sealed class ProcesadorEventosIntegracion
{
    private const int ClaveDuplicada = 2627;
    private const int IndiceUnicoDuplicado = 2601;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ProcesadorEventosIntegracion> _logger;

    public ProcesadorEventosIntegracion(IServiceScopeFactory scopeFactory, TimeProvider reloj, ILogger<ProcesadorEventosIntegracion> logger)
    {
        _scopeFactory = scopeFactory;
        _reloj = reloj;
        _logger = logger;
    }

    public async Task<ResultadoProcesamiento> ProcesarAsync(
        string routingKey, string json, string messageId, bool reentregado, CancellationToken cancellationToken,
        string? correlationId = null)
    {
        // H3: el correlation_id del mensaje (si falta o no es válido, su message_id) es el contexto
        // del manejador: los eventos que emita al outbox lo heredan.
        var id = ContextoDeCorrelacion.EsValido(correlationId) ? correlationId! : ContextoDeCorrelacion.ValidoONuevo(messageId);
        using (ContextoDeCorrelacion.Establecer(id))
        using (_logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
        {
            return await ProcesarEnContextoAsync(routingKey, json, messageId, reentregado, cancellationToken);
        }
    }

    private async Task<ResultadoProcesamiento> ProcesarEnContextoAsync(
        string routingKey, string json, string messageId, bool reentregado, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<NurTricenterDbContext>();

            if (await context.EventosProcesados.AnyAsync(e => e.MessageId == messageId, cancellationToken))
            {
                _logger.LogInformation("[Inbox] Mensaje {MessageId} ({RoutingKey}) ya procesado; se ignora.", messageId, routingKey);
                return ResultadoProcesamiento.Confirmar;
            }

            var manejador = scope.ServiceProvider.GetServices<IManejadorEventoIntegracion>()
                .FirstOrDefault(m => m.RoutingKey == routingKey);
            if (manejador is null)
            {
                _logger.LogError("[RabbitMQ] Sin manejador para '{RoutingKey}'; el mensaje va a la DLQ.", routingKey);
                return ResultadoProcesamiento.EnviarADlq;
            }

            await manejador.ManejarAsync(json, cancellationToken);

            context.EventosProcesados.Add(NuevoRegistro(messageId, routingKey, json));
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (EsCorteDuplicado(ex))
            {
                // Otro mensaje del corte de la misma fecha ganó la carrera. No es un error:
                // se descarta el efecto y se registra solo el inbox.
                _logger.LogInformation("[Inbox] El corte de esa fecha ya existía (índice {Indice}); {MessageId} no genera otra orden.",
                    NurTricenterDbContext.IndiceOrdenCortePorFecha, messageId);
                context.ChangeTracker.Clear();
                context.EventosProcesados.Add(NuevoRegistro(messageId, routingKey, json));
                await context.SaveChangesAsync(cancellationToken);
            }

            return ResultadoProcesamiento.Confirmar;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException or DomainException)
        {
            _logger.LogError(ex, "[RabbitMQ] Mensaje {MessageId} ({RoutingKey}) no cumple el contrato; va a la DLQ.", messageId, routingKey);
            return ResultadoProcesamiento.EnviarADlq;
        }
        catch (Exception ex)
        {
            // Primer fallo: se reintenta una vez (puede ser transitorio, p. ej. la base no
            // respondió). Si ya era una reentrega, va a la DLQ para no bloquear la cola.
            _logger.LogError(ex, "[RabbitMQ] Error procesando {MessageId} ({RoutingKey}); redelivered={Redelivered}.",
                messageId, routingKey, reentregado);
            return reentregado ? ResultadoProcesamiento.EnviarADlq : ResultadoProcesamiento.Reintentar;
        }
    }

    private EventoProcesado NuevoRegistro(string messageId, string routingKey, string json) => new()
    {
        MessageId = messageId,
        RoutingKey = routingKey,
        Payload = json,
        RecibidoEn = _reloj.GetUtcNow().UtcDateTime,
    };

    // Solo la violación del índice único del corte por fecha; cualquier otro error de base sigue
    // la política normal de reintento y DLQ.
    private static bool EsCorteDuplicado(DbUpdateException ex) =>
        ex.InnerException is SqlException { Number: ClaveDuplicada or IndiceUnicoDuplicado } sql
        && sql.Message.Contains(NurTricenterDbContext.IndiceOrdenCortePorFecha, StringComparison.Ordinal);
}

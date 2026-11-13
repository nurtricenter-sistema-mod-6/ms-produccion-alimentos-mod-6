using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MsProduccionAlimentos.Infrastructure.Messaging;

namespace MsProduccionAlimentos.Infrastructure.Salud;

/// <summary>
/// S8 (REGLAS-MINIMAS H2): comprueba que la conexión compartida a RabbitMQ esté abierta (la
/// abre si hace falta). Con RabbitMq:Habilitado=false (tests, ejecución sin broker) el broker
/// no está configurado: se informa así y no hace fallar /health.
/// </summary>
public sealed class RabbitMqHealthCheck : IHealthCheck
{
    private readonly RabbitMqConexion _conexion;
    private readonly RabbitMqOptions _opciones;

    public RabbitMqHealthCheck(RabbitMqConexion conexion, IOptions<RabbitMqOptions> opciones)
    {
        _conexion = conexion;
        _opciones = opciones.Value;
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!_opciones.Habilitado)
            return Task.FromResult(HealthCheckResult.Healthy("RabbitMQ no configurado (RabbitMq:Habilitado=false)."));

        try
        {
            var conexion = _conexion.ObtenerConexion();
            return Task.FromResult(conexion.IsOpen
                ? HealthCheckResult.Healthy("RabbitMQ conectado.")
                : HealthCheckResult.Unhealthy("La conexión a RabbitMQ está cerrada."));
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("RabbitMQ no responde.", ex));
        }
    }
}

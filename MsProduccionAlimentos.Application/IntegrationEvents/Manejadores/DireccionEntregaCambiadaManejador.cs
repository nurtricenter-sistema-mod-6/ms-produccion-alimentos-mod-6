using Microsoft.Extensions.Logging;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Application.ReadModels;

namespace MsProduccionAlimentos.Application.IntegrationEvents.Manejadores;

/// <summary>
/// direccion_entrega.cambiada (ms-catering): guarda la dirección de un día puntual, que tiene
/// prioridad sobre la dirección por defecto al etiquetar el paquete de ese día, y resuelve la
/// dirección pendiente de los paquetes de ese día (D3).
/// </summary>
public sealed class DireccionEntregaCambiadaManejador : IManejadorEventoIntegracion
{
    private readonly IReplicaCateringStore _replica;
    private readonly IPaqueteRepository _paquetes;
    private readonly ILogger<DireccionEntregaCambiadaManejador> _logger;

    public DireccionEntregaCambiadaManejador(
        IReplicaCateringStore replica,
        IPaqueteRepository paquetes,
        ILogger<DireccionEntregaCambiadaManejador> logger)
    {
        _replica = replica;
        _paquetes = paquetes;
        _logger = logger;
    }

    public string RoutingKey => "direccion_entrega.cambiada";

    public async Task ManejarAsync(string payloadJson, CancellationToken cancellationToken)
    {
        var evento = PayloadJson.Leer(payloadJson);
        var pacienteId = PayloadJson.Guid(evento, "paciente_id", "pacienteId");
        var fecha = PayloadJson.Fecha(evento, "fecha_entrega", "fechaEntrega");
        var nueva = PayloadJson.Requerido(evento, "direccion_nueva", "direccionNueva");

        var dia = await _replica.ObtenerDireccionDiaAsync(pacienteId, fecha, cancellationToken);
        if (dia is null)
        {
            dia = new DireccionEntregaDia { PacienteId = pacienteId, Fecha = fecha };
            _replica.AgregarDireccionDia(dia);
        }

        dia.Direccion = PayloadJson.Texto(nueva, "direccion");
        dia.Referencia = PayloadJson.TextoOpcional(nueva, "referencia");
        dia.Zona = PayloadJson.TextoOpcional(nueva, "zona");
        dia.Latitud = PayloadJson.Decimal(nueva, "latitud");
        dia.Longitud = PayloadJson.Decimal(nueva, "longitud");

        // D3 (S11): resuelve la dirección pendiente de los paquetes del corte D-1 de ese día.
        foreach (var paquete in await _paquetes.ObtenerPorPacienteYFechaAsync(pacienteId, fecha, cancellationToken))
        {
            if (paquete.Etiqueta.DireccionPendiente)
                paquete.ResolverDireccion(dia.Direccion);
        }

        _logger.LogInformation("[Integración RabbitMQ] Dirección del {Fecha} cambiada para el paciente {PacienteId}: {Direccion}.",
            fecha, pacienteId, dia.Direccion);
    }
}

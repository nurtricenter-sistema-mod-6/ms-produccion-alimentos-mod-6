using Microsoft.Extensions.Logging;
using MsProduccionAlimentos.Application.Interfaces;

namespace MsProduccionAlimentos.Application.IntegrationEvents.Manejadores;

/// <summary>
/// contrato.anulado (ms-contratos-facturacion, camelCase; saga de catering S22): borra de la
/// réplica PacienteCatering el contrato anulado y el nombre y CI que llegaron con él
/// (servicio.contratado). La dirección del calendario se conserva. Si la réplica no existe o
/// tiene otro contrato, no hace nada (idempotente, D6 del plan P5).
/// </summary>
public sealed class ContratoAnuladoManejador : IManejadorEventoIntegracion
{
    private readonly IReplicaCateringStore _replica;
    private readonly ILogger<ContratoAnuladoManejador> _logger;

    public ContratoAnuladoManejador(IReplicaCateringStore replica, ILogger<ContratoAnuladoManejador> logger)
    {
        _replica = replica;
        _logger = logger;
    }

    public string RoutingKey => "contrato.anulado";

    public async Task ManejarAsync(string payloadJson, CancellationToken cancellationToken)
    {
        var evento = PayloadJson.Leer(payloadJson);
        var contratoId = PayloadJson.Guid(evento, "contratoId", "contrato_id");
        var pacienteId = PayloadJson.Guid(evento, "pacienteId", "paciente_id");

        var paciente = await _replica.ObtenerPacienteAsync(pacienteId, cancellationToken);
        if (paciente is null || paciente.ContratoCateringId != contratoId)
        {
            _logger.LogInformation("[Integración RabbitMQ] Contrato {ContratoId} anulado sin réplica en producción; no hay nada que borrar.", contratoId);
            return;
        }

        paciente.ContratoCateringId = null;
        paciente.Nombre = string.Empty;
        paciente.NroIdentificacion = string.Empty;

        _logger.LogInformation("[Integración RabbitMQ] Réplica del contrato {ContratoId} del paciente {PacienteId} borrada (contrato anulado).",
            contratoId, pacienteId);
    }
}
